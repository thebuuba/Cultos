using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private string? GetPreparedMediaKey()
    {
        if (_session.Prepared is not { Kind: CueKind.Video or CueKind.Image, FilePath: { Length: > 0 } } cue) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{cue.Kind}\n{cue.FilePath}"))).ToLowerInvariant();
    }

    private async Task<byte[]?> GetRemoteThumbnailAsync(string id, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!Guid.TryParse(id, out var cueId)) return null;
        var cue = await Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return null;
            var source = (_session.Prepared?.Id == cueId ? _session.Prepared : null)
                ?? _plan.FirstOrDefault(item => item.Id == cueId)
                ?? _remoteCatalog.GetValueOrDefault(cueId);
            return source is { Kind: CueKind.Video or CueKind.Image, FilePath: { Length: > 0 } } ? source.Copy() : null;
        }, DispatcherPriority.Background, cancellation).Task.ConfigureAwait(false);
        if (cue is null) return null;

        try
        {
            var thumbnail = await MediaThumbnailService.GetDetailsAsync(cue.FilePath!, cue.Kind, cancellation).ConfigureAwait(false);
            if (thumbnail?.Image is not { IsFrozen: true } image) return null;
            return await Task.Run(() =>
            {
                cancellation.ThrowIfCancellationRequested();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                cancellation.ThrowIfCancellationRequested();
                return stream.ToArray();
            }, cancellation).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or InvalidOperationException or COMException)
        {
            return null;
        }
    }
}
