using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;

namespace Culto.Core;

/// <summary>Single writer, single reader BGRA mailbox. Readers never wait for the UI writer.</summary>
[SupportedOSPlatform("windows")]
public sealed class SharedVideoFrame : IDisposable
{
    private const int HeaderBytes = 16;
    private const uint Magic = 0x43564c31;
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte[]? _scratch;
    private readonly bool _canWrite;
    private readonly bool _canRead;
    private long _sequence;
    private long _lastReadSequence;
    public string MapName { get; }
    public int ByteCount { get; }
    private SharedVideoFrame(string name, int width, int height, bool create, bool canWrite, bool canRead)
    {
        MapName = name; ByteCount = ObsMoveProtocol.FrameByteCount(width, height);
        _canWrite = canWrite; _canRead = canRead;
        _map = create ? MemoryMappedFile.CreateNew(name, HeaderBytes + (long)ByteCount, MemoryMappedFileAccess.ReadWrite)
            : MemoryMappedFile.OpenExisting(name, canWrite ? MemoryMappedFileRights.ReadWrite : MemoryMappedFileRights.Read);
        try
        {
            _view = _map.CreateViewAccessor(0, HeaderBytes + (long)ByteCount,
                create || canWrite ? MemoryMappedFileAccess.ReadWrite : MemoryMappedFileAccess.Read);
            if (create)
            {
                _view.Write(0, Magic);
                _view.Write(8, 0L);
            }
            else if (_view.ReadUInt32(0) != Magic)
            {
                throw new InvalidDataException("Invalid live frame map.");
            }
            if (canRead) _scratch = new byte[ByteCount];
        }
        catch { _view?.Dispose(); _map.Dispose(); throw; }
    }
    public static SharedVideoFrame Create(int width, int height) =>
        new("Local\\CultoLive-" + Guid.NewGuid().ToString("N"), width, height, create: true, canWrite: true, canRead: false);
    public static SharedVideoFrame Open(string mapName, int width, int height) =>
        new(mapName, width, height, create: false, canWrite: false, canRead: true);
    public static SharedVideoFrame CreateOutputReader(int width, int height) =>
        new("Local\\CultoMoveOut-" + Guid.NewGuid().ToString("N"), width, height, create: true, canWrite: false, canRead: true);
    public static SharedVideoFrame OpenWriter(string mapName, int width, int height) =>
        new(mapName, width, height, create: false, canWrite: true, canRead: false);

    public void Write(byte[] bgra)
    {
        if (!_canWrite) throw new InvalidOperationException("This mailbox is read-only.");
        if (bgra.Length != ByteCount) throw new ArgumentException("Expected one complete BGRA frame.", nameof(bgra));
        WriteCore(bgra);
    }

    public void Write(byte[] bgra, int length)
    {
        if (!_canWrite) throw new InvalidOperationException("This mailbox is read-only.");
        if (length != ByteCount || bgra.Length < ByteCount) throw new ArgumentException("Expected one complete BGRA frame.", nameof(bgra));
        WriteCore(bgra);
    }

    public void WriteFromPointer(nint source, int sourceStride, int width, int height)
    {
        if (!_canWrite) throw new InvalidOperationException("This mailbox is read-only.");
        int rowBytes = checked(width * 4);
        if (source == 0 || sourceStride < rowBytes || checked(rowBytes * height) != ByteCount)
            throw new ArgumentException("Invalid native BGRA frame geometry.", nameof(source));
        var handle = _view.SafeMemoryMappedViewHandle;
        bool retained = false;
        try
        {
            handle.DangerousAddRef(ref retained);
            var address = handle.DangerousGetHandle() + checked((nint)(_view.PointerOffset + HeaderBytes));
            _view.Write(8, ++_sequence); Thread.MemoryBarrier();
            if (sourceStride == rowBytes)
                RtlMoveMemory(address, source, (nuint)ByteCount);
            else
                for (int row = 0; row < height; row++)
                    RtlMoveMemory(nint.Add(address, row * rowBytes), nint.Add(source, row * sourceStride), (nuint)rowBytes);
            Thread.MemoryBarrier(); _view.Write(8, ++_sequence);
        }
        finally { if (retained) handle.DangerousRelease(); }
    }

    private void WriteCore(byte[] bgra)
    {
        _view.Write(8, ++_sequence); Thread.MemoryBarrier();
        CopyPixels(bgra, write: true);
        Thread.MemoryBarrier(); _view.Write(8, ++_sequence);
    }

    /// <summary>Returns false when no completed frame exists or the producer is updating. Destination stays unchanged.</summary>
    public bool TryRead(byte[] destination) => TryReadCore(destination, onlyIfNewer: false);

    /// <summary>Returns false when the frame sequence has not changed since the last read, avoiding redundant uploads for static layers.</summary>
    public bool TryReadIfNewer(byte[] destination) => TryReadCore(destination, onlyIfNewer: true);

    private bool TryReadCore(byte[] destination, bool onlyIfNewer)
    {
        if (!_canRead) throw new InvalidOperationException("Open a reader for this mailbox.");
        if (destination.Length != ByteCount) throw new ArgumentException("Expected one complete BGRA frame.", nameof(destination));
        for (int attempt = 0; attempt < 3; attempt++)
        {
            long before = _view.ReadInt64(8); Thread.MemoryBarrier();
            if (before == 0 || (before & 1) != 0) continue;
            if (onlyIfNewer && before == _lastReadSequence) return false;
            CopyPixels(_scratch!, write: false); Thread.MemoryBarrier();
            if (before != _view.ReadInt64(8)) continue;
            _lastReadSequence = before;
            Buffer.BlockCopy(_scratch!, 0, destination, 0, ByteCount);
            return true;
        }
        return false;
    }

    /// <summary>Copies a consistent BGRA frame directly into a native destination buffer (e.g. a WriteableBitmap back buffer).</summary>
    public bool TryReadToPointer(nint destination, int destinationStride, int width, int height)
    {
        if (!_canRead) throw new InvalidOperationException("Open a reader for this mailbox.");
        int rowBytes = checked(width * 4);
        if (destination == 0 || destinationStride < rowBytes || checked(rowBytes * height) != ByteCount)
            throw new ArgumentException("Invalid destination BGRA buffer.", nameof(destination));
        var handle = _view.SafeMemoryMappedViewHandle;
        bool retained = false;
        try
        {
            handle.DangerousAddRef(ref retained);
            var address = handle.DangerousGetHandle() + checked((nint)(_view.PointerOffset + HeaderBytes));
            for (int attempt = 0; attempt < 3; attempt++)
            {
                long before = _view.ReadInt64(8); Thread.MemoryBarrier();
                if (before == 0 || (before & 1) != 0) continue;
                if (destinationStride == rowBytes)
                    RtlMoveMemory(destination, address, (nuint)ByteCount);
                else
                    for (int row = 0; row < height; row++)
                        RtlMoveMemory(nint.Add(destination, row * destinationStride), nint.Add(address, row * rowBytes), (nuint)rowBytes);
                Thread.MemoryBarrier();
                if (before != _view.ReadInt64(8)) continue;
                _lastReadSequence = before;
                return true;
            }
            return false;
        }
        finally { if (retained) handle.DangerousRelease(); }
    }

    private void CopyPixels(byte[] pixels, bool write)
    {
        // SafeBuffer's generic array access copies one element at a time. BGRA
        // needs a bulk byte copy; retain the view handle throughout native access.
        var handle = _view.SafeMemoryMappedViewHandle;
        bool retained = false;
        try
        {
            handle.DangerousAddRef(ref retained);
            var address = handle.DangerousGetHandle() + checked((nint)(_view.PointerOffset + HeaderBytes));
            if (write) Marshal.Copy(pixels, 0, address, ByteCount);
            else Marshal.Copy(address, pixels, 0, ByteCount);
        }
        finally { if (retained) handle.DangerousRelease(); }
    }

    public void Dispose() { _view.Dispose(); _map.Dispose(); }

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    private static extern void RtlMoveMemory(nint destination, nint source, nuint length);
}
