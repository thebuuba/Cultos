using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;
using NAudio.Wave;

namespace Culto.Desktop.Projection;

// Per-decoder PCM output. Gain ramps run at sample rate without changing
// device/session volume. Reverb is enabled only for Cathedral transitions.
internal sealed class CathedralAudioOutput : IDisposable, IWaveProvider
{
    private const int Rate = 48000, Channels = 2;
    private readonly object _gate = new();
    private readonly float[] _queue = new float[Rate * Channels];
    private readonly float[] _history = new float[Rate * Channels / 5];
    private int _head, _length, _epoch;
    private int _historyHead, _historyLength;
    private float[] _dry = new float[Rate * Channels / 10], _wet = new float[Rate * Channels / 10];
    private DefaultAudioWaveOutput? _output;
    private CathedralReverbProcessor? _reverb;
    private bool _closed, _paused, _ended, _hasTail, _tailComplete;
    private bool _resetEffect, _requirePrime, _autoDryFade;
    private float[]? _memoryPcm;
    private int _memoryPos;
    private long _fadeFrames, _fadePosition, _tailFrames, _tailPosition;
    private long _completeAfter;
    private int _tailMilliseconds;
    private double _gain, _master = 1, _sendGain, _intensity;
    private const int DeClickFrames = Rate / 200; // 5 ms, independent of scene transitions.
    private double _renderGain, _renderTarget = -1, _renderStep;
    private int _renderRampFrames;
    private double _renderMaster = 1, _masterTarget = 1, _masterStep;
    private int _masterRampFrames;
    private bool _starved = true;
    private int _gapFrames;
    private float _gapLeft, _gapRight;
    private float _lastLeft, _lastRight, _lastDryLeft, _lastDryRight;
    private double _lastAudibleSend = 1;
    private string? _lastError;
    private Func<long>? _clock;
    private double _queuePresentationTime;
    public float InputPeak { get; private set; }
    internal int UnderrunCount { get; private set; }
    internal uint LargestCallbackFrames { get; private set; }

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, Channels);
    public bool TailComplete { get { lock (_gate) return _closed || _lastError is not null || _tailComplete && Environment.TickCount64 >= _completeAfter; } }
    public bool HasTail { get { lock (_gate) return _hasTail; } }
    public bool HasError { get { lock (_gate) return _lastError is not null; } }
    public string? LastError { get { lock (_gate) return _lastError; } }

    public void Attach(MediaPlayer player, Func<long>? clock = null)
    {
        _clock = clock;
        StartOutput();
        player.SetAudioFormat("S16N", Rate, Channels);
        player.SetAudioCallbacks(Play, Pause, Resume, Flush, Drain);
        // Keep VLC from additionally applying its software volume to the PCM.
        // The enclosing surface supplies the complete envelope through SetGain.
        player.SetVolumeCallback((_, _, _) => { });
    }

    internal void StartDirect()
    {
        lock (_gate) { _requirePrime = true; }
        StartOutput(latencyMilliseconds: 25);
    }

    internal void StartMemoryBuffer(float[] interleavedStereo48k)
    {
        lock (_gate)
        {
            _memoryPcm = interleavedStereo48k;
            _memoryPos = 0;
            _ended = false;
            _paused = false;
            _hasTail = false;
            _tailComplete = false;
            _autoDryFade = false;
            _requirePrime = false;
            _starved = false;
            _head = _length = _historyHead = _historyLength = 0;
            _resetEffect = true;
            _renderGain = _gain;
            _renderTarget = _gain;
            _renderRampFrames = 0;
            _renderMaster = _master;
            _masterTarget = _master;
            _masterRampFrames = 0;
        }
        StartOutput(latencyMilliseconds: 25);
    }

    internal bool HasMemoryAudioRemaining
    {
        get { lock (_gate) return !_closed && _memoryPcm is not null && _memoryPos < _memoryPcm.Length; }
    }

    internal void PushPcm(float[] interleavedStereo48k, int sampleCount)
    {
        if (sampleCount <= 0) return;
        lock (_gate)
        {
            if (_closed || _ended) return;
            Enqueue(interleavedStereo48k, sampleCount);
        }
    }

    internal void BeginAutoFadeOut(int fadeMilliseconds, int tailMilliseconds, int intensityPercent)
    {
        lock (_gate)
        {
            if (_closed || _hasTail) return;
            _autoDryFade = true;
            _hasTail = true; _tailComplete = false;
            _fadeFrames = Math.Clamp(fadeMilliseconds, 60, 60000) * (long)Rate / 1000;
            _tailMilliseconds = intensityPercent > 0 ? Math.Clamp(tailMilliseconds, 100, 20000) : 120;
            _tailFrames = _tailMilliseconds * (long)Rate / 1000;
            _fadePosition = _tailPosition = 0;
            _sendGain = _master > 0 ? _gain > 0 ? Math.Clamp(_gain / _master, 0, 1) : _lastAudibleSend : 0;
            _intensity = Math.Clamp(intensityPercent, 0, 100) / 100d;
            _resetEffect = true;
        }
    }

    private void StartOutput(int latencyMilliseconds = 60)
    {
        lock (_gate) { ObjectDisposedException.ThrowIf(_closed, this); if (_output is not null) return; }
        var output = new DefaultAudioWaveOutput(this, latencyMilliseconds);
        bool keep = false;
        bool closed;
        lock (_gate)
        {
            closed = _closed;
            if (!closed && _output is null) { _output = output; keep = true; }
        }
        if (!keep)
        {
            output.Dispose();
            if (closed) throw new ObjectDisposedException(nameof(CathedralAudioOutput));
        }
    }

    public void SetGain(double amplitudeGain)
    {
        lock (_gate) { _gain = SafeGain(amplitudeGain); if (_gain > 0 && _master > 0) _lastAudibleSend = Math.Clamp(_gain / _master, 0, 1); }
    }
    public void SetMasterGain(double amplitudeGain) { lock (_gate) _master = SafeGain(amplitudeGain); }
    private static double SafeGain(double gain) => double.IsFinite(gain) ? Math.Clamp(gain, 0, 1) : 0;

    public void BeginFadeOut(int fadeMilliseconds, int tailMilliseconds, int intensityPercent)
    {
        lock (_gate)
        {
            if (_closed || _hasTail) return;
            _hasTail = true; _tailComplete = false;
            _fadeFrames = Math.Clamp(fadeMilliseconds, 0, 60000) * (long)Rate / 1000;
            _tailMilliseconds = Math.Clamp(tailMilliseconds, 100, 20000);
            _tailFrames = _tailMilliseconds * (long)Rate / 1000;
            _fadePosition = _tailPosition = 0;
            _sendGain = _master > 0 ? _gain > 0 ? Math.Clamp(_gain / _master, 0, 1) : _lastAudibleSend : 0;
            _intensity = Math.Clamp(intensityPercent, 0, 100) / 100d;
            _resetEffect = true;
        }
    }

    public void EndInput() { lock (_gate) { _ended = true; _paused = false; } }
    public void ResetPlayback() => Resume(IntPtr.Zero, 0);
    public void CancelTail()
    {
        lock (_gate) { _hasTail = _tailComplete = false; _resetEffect = true; }
    }

    private void Play(IntPtr data, IntPtr samples, uint count, long pts)
    {
        try
        {
            if (count is 0 or > 192000) return;
            LargestCallbackFrames = Math.Max(LargestCallbackFrames, count);
            int epoch; lock (_gate) { if (_closed || _ended) return; epoch = _epoch; }
            // A codec packet can exceed one device pull (FLAC ~85 ms, WMA
            // variable). Leave one packet plus two device periods of headroom;
            // a 60 ms clock gate alone repeatedly starved 60 ms WASAPI reads.
            var leadMicroseconds = Math.Max(180_000L, count * 1_000_000L / Rate + 120_000L);
            var waitUntil = Environment.TickCount64 + 1000;
            while (_clock is not null && pts > _clock() + leadMicroseconds)
            {
                lock (_gate) { if (_closed || _ended || epoch != _epoch) return; }
                if (Environment.TickCount64 >= waitUntil) throw new InvalidOperationException("El reloj de audio no avanzó a tiempo.");
                Thread.Sleep((int)Math.Clamp((pts - _clock() - leadMicroseconds) / 1000, 1, 5));
            }
            var sampleCount = checked((int)count * Channels);
            if (_pcmScratch.Length < sampleCount) _pcmScratch = new float[sampleCount];
            if (_shortScratch.Length < sampleCount) _shortScratch = new short[sampleCount];
            var pcm = _pcmScratch;
            var source = _shortScratch;
            Marshal.Copy(samples, source, 0, sampleCount);
            float peak = InputPeak;
            for (var i = 0; i < sampleCount; i++)
            {
                var v = source[i] * (1f / 32768f);
                pcm[i] = v;
                var abs = Math.Abs(v);
                if (abs > peak) peak = abs;
            }
            InputPeak = peak;
            lock (_gate)
            {
                if (_closed || _ended || epoch != _epoch) return;
                if (_length == 0) _queuePresentationTime = pts;
                Enqueue(pcm, sampleCount);
            }
        }
        catch (Exception error) { Error(error); }
    }

    private float[] _pcmScratch = [];
    private short[] _shortScratch = [];

    private void Enqueue(float[] samples) => Enqueue(samples, samples.Length);

    private void Enqueue(float[] samples, int count)
    {
        // Keep a bounded mailbox even if a damaged timestamp floods callbacks.
        var start = Math.Max(0, count - _queue.Length);
        for (var i = start; i < count; i++)
        {
            if (_length == _queue.Length) { _head = (_head + 1) % _queue.Length; _length--; }
            _queue[(_head + _length) % _queue.Length] = float.IsFinite(samples[i]) ? samples[i] : 0;
            _length++;
        }
    }
    private void Pause(IntPtr data, long pts)
    {
        try
        {
            lock (_gate)
            {
                if (_ended) return;
                if (!_paused) BeginGapRelease();
                _paused = true; _epoch++; _head = _length = 0;
                // Retained logo/blackout decoders pause their dry stream while
                // the independently controlled room continues its finite decay.
                if (!_hasTail) { _historyHead = _historyLength = 0; _resetEffect = true; }
            }
        }
        catch (Exception error) { Error(error); }
    }
    private void Resume(IntPtr data, long pts)
    {
        try
        {
            lock (_gate)
            {
                if (_hasTail) BeginGapRelease(includeWet: true);
                _epoch++; _paused = _ended = _hasTail = _tailComplete = false;
                _head = _length = _historyHead = _historyLength = 0; _resetEffect = true;
            }
        }
        catch (Exception error) { Error(error); }
    }
    private void Drain(IntPtr data) { try { EndInput(); } catch (Exception error) { Error(error); } }
    private void Flush(IntPtr data, long pts)
    {
        try
        {
            lock (_gate)
            {
                if (_ended) return; // Detached tails own their remaining PCM/DSP.
                if (!_paused || _hasTail) BeginGapRelease(includeWet: _hasTail);
                _epoch++; _head = _length = 0;
                _historyHead = _historyLength = 0;
                _resetEffect = true;
                _hasTail = _tailComplete = false;
            }
        }
        catch (Exception error) { Error(error); }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        Array.Clear(buffer, offset, count);
        try
        {
            lock (_gate)
            {
                if (_closed || _lastError is not null) return 0;
                var samples = count / (Channels * sizeof(float)) * Channels;
                if (_dry.Length < samples) { _dry = new float[samples]; _wet = new float[samples]; }
                Array.Clear(_dry, 0, samples); Array.Clear(_wet, 0, samples);
                var feeding = !_paused && (!_hasTail || _fadePosition < _fadeFrames);
                int read;
                if (_memoryPcm is not null)
                {
                    if (feeding && _memoryPos < _memoryPcm.Length)
                    {
                        read = Math.Min(samples, _memoryPcm.Length - _memoryPos);
                        Array.Copy(_memoryPcm, _memoryPos, _dry, 0, read);
                        _memoryPos += read;
                        if (_memoryPos >= _memoryPcm.Length) _ended = true;
                    }
                    else
                    {
                        read = 0;
                        if (_memoryPos >= _memoryPcm.Length) _ended = true;
                    }
                }
                else
                {
                    // Prime a complete device request plus 40 ms jitter margin.
                    // A fixed 50 ms threshold cannot satisfy a 60 ms device pull.
                    var primeSamples = Math.Min(_queue.Length, samples + Rate * Channels / 25);
                    // Decoding ahead must not play ahead of video. The first queued
                    // PTS is due at the device after its 60 ms sink latency.
                    var due = _clock is null || _queuePresentationTime <= _clock() + 60_000;
                    var primed = !_starved || (!_requirePrime && _clock is null) || (_ended || _length >= primeSamples) && due;
                    read = feeding && primed ? Math.Min(samples, _length) : 0;
                    for (var i = 0; i < read; i++) { _dry[i] = _queue[_head]; _head = (_head + 1) % _queue.Length; }
                    _length -= read;
                    _queuePresentationTime += read * 1_000_000d / (Rate * Channels);
                }
                if (_resetEffect) { _reverb?.Dispose(); _reverb = null; _resetEffect = false; }
                var tail = _hasTail && !_tailComplete;
                var tailNow = tail && (!feeding || _ended && (_memoryPcm is not null ? _memoryPos >= _memoryPcm.Length : _length == 0));
                var hasWet = tail && _intensity > 0.001;
                if (hasWet)
                {
                    if (_reverb is null)
                    {
                        _reverb = new CathedralReverbProcessor(Rate, Channels, _tailMilliseconds);
                        if (_historyLength > 0)
                        {
                            var seed = new float[_historyLength];
                            for (var i = 0; i < seed.Length; i++) seed[i] = (float)(_history[(_historyHead + i) % _history.Length] * _sendGain);
                            _reverb.Process(seed, 0, seed.Length);
                        }
                    }
                    for (var i = 0; i < samples; i++)
                    {
                        var autoMul = _autoDryFade && _fadeFrames > 0
                            ? Math.Clamp(1.0 - (_fadePosition + i / Channels) / (double)_fadeFrames, 0, 1)
                            : 1.0;
                        _wet[i] = (float)(_dry[i] * autoMul * _sendGain);
                    }
                    _reverb.Process(_wet, 0, samples);
                }
                else if (!tail)
                {
                    for (var i = 0; i < read; i++)
                    {
                        if (_historyLength == _history.Length) { _historyHead = (_historyHead + 1) % _history.Length; _historyLength--; }
                        _history[(_historyHead + _historyLength++) % _history.Length] = _dry[i];
                    }
                }
                // Every dry signal uses the same release/attack, including a
                // paused source or an underrun while Cathedral is still ringing.
                for (var i = 0; i < samples; i += Channels)
                {
                    var available = i < read;
                    var rawLeft = _dry[i]; var rawRight = _dry[i + 1];
                    if (!available && !_starved) { UnderrunCount++; BeginGapRelease(); }
                    if (available) _starved = false;
                    AdvanceRenderGains(available);
                    var autoDry = tail && _autoDryFade && _fadeFrames > 0
                        ? Math.Clamp(1.0 - (_fadePosition + i / Channels) / (double)_fadeFrames, 0, 1)
                        : 1.0;
                    var left = available ? (float)(rawLeft * _renderGain * autoDry) : 0;
                    var right = available ? (float)(rawRight * _renderGain * autoDry) : 0;
                    if (_gapFrames > 0)
                    {
                        var release = --_gapFrames / (float)DeClickFrames;
                        left += _gapLeft * release; right += _gapRight * release;
                    }
                    _lastDryLeft = left; _lastDryRight = right;
                    if (hasWet)
                    {
                        var tailFraction = tailNow ? (_tailPosition + i / Channels) / (double)_tailFrames : 0;
                        var wetGain = _renderMaster * _intensity * Math.Clamp((1 - tailFraction) * 10, 0, 1);
                        // The reverb processor returns direct plus reflected audio.
                        left += (float)((_wet[i] - rawLeft * autoDry * _sendGain) * wetGain);
                        right += (float)((_wet[i + 1] - rawRight * autoDry * _sendGain) * wetGain);
                    }
                    _dry[i] = _lastLeft = Math.Clamp(left, -1, 1);
                    _dry[i + 1] = _lastRight = Math.Clamp(right, -1, 1);
                }
                if (tail)
                {
                    if (tailNow) _tailPosition += samples / Channels;
                    else _fadePosition += samples / Channels;
                    if (_tailPosition >= _tailFrames)
                    { _tailComplete = true; _completeAfter = Environment.TickCount64 + 120; _reverb?.Dispose(); _reverb = null; _head = _length = 0; }
                }
                Buffer.BlockCopy(_dry, 0, buffer, offset, samples * sizeof(float));
                if (_ended && !_hasTail && !_tailComplete && _length == 0)
                { _tailComplete = true; _completeAfter = Environment.TickCount64 + 120; }
                return count;
            }
        }
        catch (Exception error) { Error(error); return 0; }
    }

    private void AdvanceRenderGains(bool available)
    {
        // Dry playback and Cathedral tails use the same sample-rate ramps.
        if (available || _gain < _renderGain)
        {
            if (_renderTarget != _gain)
            {
                // Clocked decoders also need a short attack after priming: a
                // compressed seek can begin with the codec/filter warm-up.
                _renderRampFrames = _renderTarget < 0 && _clock is not null ? Rate / 10 : DeClickFrames;
                _renderTarget = _gain;
                _renderStep = (_gain - _renderGain) / _renderRampFrames;
            }
            if (_renderRampFrames > 0)
            {
                _renderGain += _renderStep;
                if (--_renderRampFrames == 0) _renderGain = _renderTarget;
            }
        }
        if (_masterTarget != _master)
        {
            _masterTarget = _master; _masterRampFrames = DeClickFrames;
            _masterStep = (_master - _renderMaster) / DeClickFrames;
        }
        if (_masterRampFrames > 0)
        {
            _renderMaster += _masterStep;
            if (--_masterRampFrames == 0) _renderMaster = _masterTarget;
        }
    }

    private void BeginGapRelease(bool includeWet = false)
    {
        _gapLeft = includeWet ? _lastLeft : _lastDryLeft;
        _gapRight = includeWet ? _lastRight : _lastDryRight;
        _gapFrames = DeClickFrames;
        _starved = true;
        _renderGain = 0; _renderTarget = -1; _renderRampFrames = 0;
    }

    private void Error(Exception error) { lock (_gate) { _lastError = error.Message; _tailComplete = true; _epoch++; } }

    public static async Task<CathedralAudioOutput> PlayPreviewAsync(int tailMilliseconds, int intensityPercent, CancellationToken token)
    {
        var output = new CathedralAudioOutput();
        try
        {
            output.SetGain(1); output.SetMasterGain(1); output.StartOutput();
            var block = new float[Rate / 100 * Channels];
            for (var tick = 0; tick < 70; tick++)
            {
                token.ThrowIfCancellationRequested();
                if (tick == 40) output.BeginFadeOut(300, tailMilliseconds, intensityPercent);
                var envelope = Math.Min(1, tick / 5d) * (tick < 40 ? 1 : (70 - tick) / 30d);
                for (var frame = 0; frame < block.Length / Channels; frame++)
                {
                    var t = (tick * (Rate / 100) + frame) / (double)Rate;
                    var value = (float)(envelope * .12 * (Math.Sin(2 * Math.PI * 261.63 * t) + Math.Sin(2 * Math.PI * 329.63 * t) + Math.Sin(2 * Math.PI * 392 * t)));
                    block[frame * Channels] = block[frame * Channels + 1] = value;
                }
                lock (output._gate) output.Enqueue(block);
                await Task.Delay(10, token).ConfigureAwait(false);
            }
            output.EndInput();
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    public void Dispose()
    {
        DefaultAudioWaveOutput? output;
        lock (_gate) { if (_closed) return; _closed = true; _epoch++; output = _output; _output = null; }
        try { output?.Dispose(); }
        finally
        {
            lock (_gate) { _reverb?.Dispose(); _reverb = null; }
        }
    }
}
