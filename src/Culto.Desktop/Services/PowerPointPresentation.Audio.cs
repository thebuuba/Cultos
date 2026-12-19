using System.IO.Compression;
using Culto.Core;

namespace Culto.Desktop.Services;

public sealed partial class PowerPointPresentation
{
    private static readonly HashSet<string> MediaFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg", ".asf",
        ".mp3", ".wav", ".wma", ".m4a", ".aac", ".ogg", ".flac", ".mid", ".midi", ".aiff", ".opus"
    };

    private readonly List<(object Format, double OriginalVolume)> _mediaVolumes = [];
    private PresentationAudioEnvelope? _audioEnvelope;
    private double _audioMasterVolume = 1;
    public double AudioGain => _audioEnvelope?.CurrentGain ?? 1;

    private bool _hasCrossSlideAudio;

    // Inspect OpenXML ZIP entries in <2 ms so silent decks skip hundreds of cross-process COM shape calls.
    private static bool PackageMightContainMedia(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return true;
        var ext = Path.GetExtension(fullPath);
        if (!ext.Equals(".pptx", StringComparison.OrdinalIgnoreCase)
            && !ext.Equals(".ppsx", StringComparison.OrdinalIgnoreCase))
            return true; // Legacy binary .ppt/.pps: fall back to COM scan.
        try
        {
            using var zip = ZipFile.OpenRead(fullPath);
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.StartsWith("ppt/media/", StringComparison.OrdinalIgnoreCase)
                    && MediaFileExtensions.Contains(Path.GetExtension(entry.Name)))
                    return true;
            }
            // Also check slide relationships for linked external video/audio.
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith("ppt/slides/_rels/", StringComparison.OrdinalIgnoreCase)
                    || !entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    continue;
                using var reader = new StreamReader(entry.Open());
                var xml = reader.ReadToEnd();
                if (xml.Contains("/audio", StringComparison.OrdinalIgnoreCase)
                    || xml.Contains("/video", StringComparison.OrdinalIgnoreCase)
                    || xml.Contains("/media", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
        catch
        {
            return true;
        }
    }

    // MediaFormat belongs to our untitled read-only copy. PowerPoint's Player has
    // no Volume property, and a process-wide audio session would affect user decks.
    private void CaptureAudioChannels(string? fullPath = null)
    {
        if (_presentation is null) return;
        _hasCrossSlideAudio = false;
        if (!PackageMightContainMedia(fullPath))
        {
            _audioEnvelope = new PresentationAudioEnvelope([]);
            return;
        }
        dynamic slides = _presentation.Slides;
        try
        {
            for (var slideIndex = 1; slideIndex <= (int)slides.Count; slideIndex++)
            {
                dynamic slide = slides[slideIndex];
                dynamic shapes = slide.Shapes;
                try
                {
                    for (var index = 1; index <= (int)shapes.Count; index++)
                    {
                        dynamic shape = shapes[index];
                        try
                        {
                            if ((int)shape.Type != 16) continue;
                            dynamic format = shape.MediaFormat;
                            try
                            {
                                var volume = (double)format.Volume;
                                _mediaVolumes.Add(((object)format, volume));
                                if (volume > 0 && !_hasCrossSlideAudio)
                                {
                                    dynamic? anim = null, play = null;
                                    try
                                    {
                                        anim = shape.AnimationSettings;
                                        play = anim.PlaySettings;
                                        if ((int)play.StopAfterSlides > 1) _hasCrossSlideAudio = true;
                                    }
                                    catch (System.Runtime.InteropServices.COMException) { }
                                    finally { Release(play); Release(anim); }
                                }
                            }
                            catch { Release(format); throw; }
                        }
                        finally { Release(shape); }
                    }
                }
                finally { Release(shapes); Release(slide); }
            }
        }
        finally { Release(slides); }
        _audioEnvelope = new PresentationAudioEnvelope(_mediaVolumes.Select(media =>
            new PresentationAudioChannel(media.OriginalVolume, volume =>
                ((dynamic)media.Format).Volume = (float)(volume * _audioMasterVolume))));
    }

    // Only wait for an audio fade-out when audio/video is actually playing (or spans slides);
    // otherwise silent slides advance immediately without a phantom fade delay.
    public bool HasAudioToFade
    {
        get
        {
            if (_show is null || !IsRunning || _isPaused || _audioMasterVolume <= 0 || AudioGain <= 0
                || !_mediaVolumes.Any(media => media.OriginalVolume > 0)) return false;
            if (_hasCrossSlideAudio) return true;
            dynamic? view = null, slide = null, shapes = null;
            try
            {
                view = _show.View;
                slide = view.Slide;
                shapes = slide.Shapes;
                for (int index = 1; index <= (int)shapes.Count; index++)
                {
                    dynamic shape = shapes[index];
                    dynamic? player = null;
                    try
                    {
                        if ((int)shape.Type != 16) continue;
                        player = view.Player((int)shape.Id);
                        if ((int)player.State == 0) return true; // ppPlaying
                    }
                    finally { Release(player); Release(shape); }
                }
                return false;
            }
            catch (System.Runtime.InteropServices.COMException) { return false; }
            finally { Release(shapes); Release(slide); Release(view); }
        }
    }
    public void SetAudioMasterVolume(int volume)
    {
        _audioMasterVolume = Math.Clamp(volume, 0, 100) / 100d;
        foreach (var media in _mediaVolumes)
            ((dynamic)media.Format).Volume = (float)(media.OriginalVolume * AudioGain * _audioMasterVolume);
    }
    public void SetAudioGain(double gain) => _audioEnvelope?.SetGain(gain);
    public long BeginAudioFade(double target, int milliseconds) => _audioEnvelope?.BeginFade(target, milliseconds) ?? 0;
    public bool AdvanceAudioFade(long token, int milliseconds) => _audioEnvelope?.Advance(token, milliseconds) ?? true;
    public void CancelAudioFade() => _audioEnvelope?.Cancel();

    private void DisposeAudioChannels()
    {
        // Called after View.Exit and before closing the owned presentation.
        _audioMasterVolume = 1;
        try { _audioEnvelope?.Dispose(); }
        finally
        {
            _audioEnvelope = null;
            foreach (var media in _mediaVolumes) Release(media.Format);
            _mediaVolumes.Clear();
        }
    }
}
