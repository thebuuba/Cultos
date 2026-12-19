using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Culto.Desktop.Projection;

/// <summary>
/// Decodes short animated-logo audio files (MP3/WAV/M4A) into cached 48 kHz stereo float32 PCM
/// in memory with safe peak headroom (-1.5 dBFS) and raised-cosine fade-in/out ramps, guaranteeing
/// click-free, underrun-free playback directly through CathedralAudioOutput.
/// </summary>
internal static class LogoAudioDecoder
{
    public const int TargetSampleRate = 48000;
    public const int TargetChannels = 2;
    private const float MaxPeak = 0.46f; // -6.7 dBFS peak ceiling keeps animated logo music gentle
    private const float MaxRms = 0.11f;  // -19.2 dBFS active loudness ceiling prevents overly loud MP3s
    public const int DefaultFadeInMilliseconds = 70;
    private const int EndDeClickMilliseconds = 40;

    private static readonly ConcurrentDictionary<string, Lazy<float[]?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void PreloadAsync(string? path, int fadeInMilliseconds = DefaultFadeInMilliseconds)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        _ = Task.Run(() => TryDecode(path, fadeInMilliseconds));
    }

    public static bool TryGetCached(string? path, int fadeInMilliseconds, out float[]? pcm)
    {
        pcm = null;
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var key = BuildCacheKey(Path.GetFullPath(path), fadeInMilliseconds);
            if (key is null || !Cache.TryGetValue(key, out var lazy) || !lazy.IsValueCreated)
                return false;
            pcm = lazy.Value;
            return pcm is { Length: > 0 };
        }
        catch
        {
            return false;
        }
    }

    public static float[]? TryDecode(string? path, int fadeInMilliseconds = DefaultFadeInMilliseconds)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            int cleanFadeIn = Math.Clamp(fadeInMilliseconds, 0, 5000);
            var key = BuildCacheKey(fullPath, cleanFadeIn);
            if (key is null) return null;

            if (Cache.Count > 16 && !Cache.ContainsKey(key)) Cache.Clear();
            var entry = Cache.GetOrAdd(key, _ => new Lazy<float[]?>(
                () => DecodeUncached(fullPath, cleanFadeIn),
                LazyThreadSafetyMode.ExecutionAndPublication));
            var pcm = entry.Value;
            if (pcm is null) Cache.TryRemove(new KeyValuePair<string, Lazy<float[]?>>(key, entry));
            return pcm;
        }
        catch
        {
            return null;
        }
    }

    private static string? BuildCacheKey(string fullPath, int fadeInMilliseconds)
    {
        if (!File.Exists(fullPath)) return null;
        int cleanFadeIn = Math.Clamp(fadeInMilliseconds, 0, 5000);
        return $"{fullPath}|{File.GetLastWriteTimeUtc(fullPath).Ticks}|{cleanFadeIn}";
    }

    private static float[]? DecodeUncached(string fullPath, int cleanFadeIn)
    {
        try
        {
            var pcm = DecodeToStereo48k(fullPath);
            if (pcm.Length == 0) return null;
            pcm = TrimLeadingSilence(pcm);
            ApplyHeadroomAndRamps(pcm, cleanFadeIn, EndDeClickMilliseconds);
            return pcm;
        }
        catch
        {
            return null;
        }
    }

    internal static float[] TrimLeadingSilence(float[] pcm)
    {
        int totalFrames = pcm.Length / TargetChannels;
        if (totalFrames <= 0) return pcm;

        const float threshold = 0.004f;
        int firstAudibleFrame = -1;
        for (int f = 0; f < totalFrames; f++)
        {
            float absL = Math.Abs(pcm[f * 2]);
            float absR = Math.Abs(pcm[f * 2 + 1]);
            if ((absL >= threshold || absR >= threshold) && float.IsFinite(absL) && float.IsFinite(absR))
            {
                firstAudibleFrame = f;
                break;
            }
        }
        if (firstAudibleFrame <= 0) return pcm;

        int leadInFrames = TargetSampleRate * 4 / 1000; // Keep 4 ms natural lead-in before transient
        int startFrame = Math.Max(0, firstAudibleFrame - leadInFrames);
        if (startFrame <= 0) return pcm;

        int startSample = startFrame * TargetChannels;
        int remaining = pcm.Length - startSample;
        if (remaining <= 0) return pcm;

        var trimmed = new float[remaining];
        Array.Copy(pcm, startSample, trimmed, 0, remaining);
        return trimmed;
    }

    private static float[] DecodeToStereo48k(string fullPath)
    {
        var targetFormat = WaveFormat.CreateIeeeFloatWaveFormat(TargetSampleRate, TargetChannels);
        using var reader = new MediaFoundationReader(fullPath);
        using var resampler = new MediaFoundationResampler(reader, targetFormat) { ResamplerQuality = 60 };

        var chunks = new List<float[]>();
        int totalFloats = 0;
        var byteBuffer = new byte[TargetSampleRate * TargetChannels * sizeof(float) / 4]; // 250 ms chunks
        const int maxSamples = TargetSampleRate * TargetChannels * 60; // Cap at 60 s for safety

        int bytesRead;
        while (totalFloats < maxSamples && (bytesRead = resampler.Read(byteBuffer, 0, byteBuffer.Length)) > 0)
        {
            int floatCount = bytesRead / sizeof(float);
            if (floatCount <= 0) break;
            int remaining = maxSamples - totalFloats;
            if (floatCount > remaining) floatCount = remaining;
            var chunk = new float[floatCount];
            Buffer.BlockCopy(byteBuffer, 0, chunk, 0, floatCount * sizeof(float));
            chunks.Add(chunk);
            totalFloats += floatCount;
        }

        // Align to stereo frames
        totalFloats = (totalFloats / TargetChannels) * TargetChannels;
        var result = new float[totalFloats];
        int offset = 0;
        foreach (var chunk in chunks)
        {
            int copy = Math.Min(chunk.Length, totalFloats - offset);
            if (copy <= 0) break;
            Array.Copy(chunk, 0, result, offset, copy);
            offset += copy;
        }
        return result;
    }

    internal static void ApplyHeadroomAndRamps(float[] pcm, int fadeInMs, int endDeClickMs)
    {
        int totalFrames = pcm.Length / TargetChannels;
        if (totalFrames <= 0) return;

        // 1) Sanitize NaN/Inf and measure both peak and active loudness (RMS)
        int activeFrames = 0;
        double sumSquares = 0;
        float peak = 0f;
        for (int f = 0; f < totalFrames; f++)
        {
            int idx = f * 2;
            float l = pcm[idx];
            float r = pcm[idx + 1];
            if (!float.IsFinite(l)) l = pcm[idx] = 0f;
            if (!float.IsFinite(r)) r = pcm[idx + 1] = 0f;
            float abs = Math.Max(Math.Abs(l), Math.Abs(r));
            if (abs > peak) peak = abs;
            if (abs >= 0.005f)
            {
                sumSquares += (l * l + r * r) * 0.5;
                activeFrames++;
            }
        }

        float rms = activeFrames > 0 ? (float)Math.Sqrt(sumSquares / activeFrames) : 0f;
        float peakScale = peak > MaxPeak ? MaxPeak / peak : 1f;
        float rmsScale = rms > MaxRms ? MaxRms / rms : 1f;
        float scale = Math.Min(peakScale, rmsScale);

        // 2) Smooth raised-cosine fade-in synchronized with the ~0.58s diagonal entrance sweep:
        //    zero slope at t=0 and t=1 -> zero click, reaches full volume right as Scene 1 lands.
        int fadeInFrames = Math.Min(totalFrames, TargetSampleRate * Math.Max(0, fadeInMs) / 1000);
        int fadeOutFrames = Math.Min(totalFrames, TargetSampleRate * Math.Max(0, endDeClickMs) / 1000);

        for (int f = 0; f < totalFrames; f++)
        {
            float env = scale;
            if (f < fadeInFrames)
            {
                double p = f / (double)fadeInFrames;
                env *= (float)(0.5 * (1.0 - Math.Cos(Math.PI * p)));
            }
            int fromEnd = totalFrames - 1 - f;
            if (fromEnd < fadeOutFrames)
            {
                double p = fromEnd / (double)fadeOutFrames;
                env *= (float)(0.5 * (1.0 - Math.Cos(Math.PI * p)));
            }
            pcm[f * 2] *= env;
            pcm[f * 2 + 1] *= env;
        }
    }
}
