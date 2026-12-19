using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private sealed record Ofrenda30SlideItem(int Index, string Badge, string Title);

    private static readonly HttpClient OfrendaHttp = new() { Timeout = TimeSpan.FromSeconds(2) };
    private const string OfrendaBaseUrl = "http://127.0.0.1:8765";
    private static readonly string OfrendaBaseDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        "Cosas", "ofrenda-30-anos");
    private static readonly string OfrendaServerScript = Path.Combine(OfrendaBaseDirectory, "server.py");
    private static readonly string OfrendaSongsJson = Path.Combine(OfrendaBaseDirectory, "data", "songs.json");
    private static readonly Guid OfrendaCueId = Guid.Parse("30303030-1996-2026-8765-000000000030");

    private readonly List<Ofrenda30SlideItem> _ofrendaSlides = [];
    private DispatcherTimer? _ofrendaPollTimer;
    private bool _ofrendaInitialized;
    private bool _ofrendaUpdatingSelection;
    private int _ofrendaPreparedSlideIndex;
    private int _ofrendaLaunchSeq;

    private static bool IsOfrenda30Cue(Cue? cue) =>
        cue?.Kind == CueKind.BrowserSource
        && (cue.Id == OfrendaCueId
            || cue.Browser?.Location?.StartsWith(OfrendaBaseUrl, StringComparison.OrdinalIgnoreCase) == true);

    private bool IsOfrenda30LiveOnAir =>
        _session.Live is not null && IsOfrenda30Cue(_session.Live)
        && !_session.IsBlackout && !_session.IsTextHidden;

    private bool IsPreviewingOfrenda30 =>
        !PreviewFollowsOutput
        && _session.Prepared is not null && IsOfrenda30Cue(_session.Prepared)
        && _preview.DisplayedCue is not null && IsOfrenda30Cue(_preview.DisplayedCue);

    private void InitializeOfrenda30()
    {
        if (_ofrendaInitialized) return;
        _ofrendaInitialized = true;
        LoadOfrenda30Slides();
        _ofrendaPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _ofrendaPollTimer.Tick += async (_, _) => await PollOfrenda30StateAsync();
        _ofrendaPollTimer.Start();
        if (Ofrenda30Panel is not null)
            Ofrenda30Panel.IsVisibleChanged += (_, _) =>
            {
                if (!Ofrenda30Panel.IsVisible) return;
                _ = EnsureOfrendaServerRunningAsync();
                if (!IsOfrenda30LiveOnAir) UpdateOfrenda30PreviewUi();
            };
        if (File.Exists(OfrendaServerScript))
            _ = EnsureOfrendaServerRunningAsync();
    }

    private void DisposeOfrenda30()
    {
        _ofrendaPollTimer?.Stop();
        _ofrendaPollTimer = null;
    }

    private void LoadOfrenda30Slides()
    {
        _ofrendaSlides.Clear();
        _ofrendaSlides.Add(new Ofrenda30SlideItem(0, "INICIO", "30 Años · Portada"));
        _ofrendaSlides.Add(new Ofrenda30SlideItem(1, "1996–2002", "Los Inicios (7 años)"));

        try
        {
            if (File.Exists(OfrendaSongsJson))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(OfrendaSongsJson, Encoding.UTF8));
                var idx = 2;
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    var yr = item.TryGetProperty("year", out var yEl) ? yEl.GetInt32().ToString() : "";
                    var title = item.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "" : "";
                    _ofrendaSlides.Add(new Ofrenda30SlideItem(idx++, yr, title));
                }
            }
        }
        catch { }

        if (Ofrenda30SlidesList is not null)
        {
            _ofrendaUpdatingSelection = true;
            Ofrenda30SlidesList.ItemsSource = _ofrendaSlides.ToList();
            if (_ofrendaSlides.Count > 0)
                Ofrenda30SlidesList.SelectedIndex = Math.Clamp(_ofrendaPreparedSlideIndex, 0, _ofrendaSlides.Count - 1);
            _ofrendaUpdatingSelection = false;
        }
        UpdateOfrenda30PreviewUi();
    }

    private Ofrenda30SlideItem? GetOfrendaSlide(int index) =>
        _ofrendaSlides.FirstOrDefault(x => x.Index == index);

    private string FormatOfrendaPreviewTitle(int slideIndex)
    {
        var slide = GetOfrendaSlide(slideIndex);
        return slide is null ? "30 Años · Ofrenda de Gratitud" : $"30 Años · {slide.Badge} · {slide.Title}";
    }

    private Cue CreateOfrenda30Cue() => CreateOfrenda30PreviewCue();

    private Cue CreateOfrenda30PreviewCue(Guid? preserveId = null) => new()
    {
        Id = preserveId ?? OfrendaCueId,
        Title = FormatOfrendaPreviewTitle(_ofrendaPreparedSlideIndex),
        Kind = CueKind.BrowserSource,
        Browser = new BrowserSourceOptions
        {
            Location = $"{OfrendaBaseUrl}/?modo=previa",
            IsLocalFile = false,
            Width = 1920,
            Height = 1080,
            FramesPerSecond = 60,
            CustomCss = "",
            AudioEnabled = false,
        }
    };

    private Cue CreateOfrenda30LiveCue(int slideIndex, Guid? preserveId = null)
    {
        var clamped = Math.Clamp(slideIndex, 0, Math.Max(0, _ofrendaSlides.Count - 1));
        var seq = ++_ofrendaLaunchSeq;
        return new Cue
        {
            Id = preserveId ?? OfrendaCueId,
            Title = "30 Años · Ofrenda de Gratitud",
            Kind = CueKind.BrowserSource,
            Browser = new BrowserSourceOptions
            {
                Location = $"{OfrendaBaseUrl}/?modo=proyeccion&slide={clamped}&autoplay=1&launch={seq}",
                IsLocalFile = false,
                Width = 1920,
                Height = 1080,
                FramesPerSecond = 60,
                CustomCss = "",
                AudioEnabled = true,
            }
        };
    }

    private void UpdateOfrenda30PreviewUi()
    {
        var slide = GetOfrendaSlide(_ofrendaPreparedSlideIndex);
        if (Ofrenda30LiveTitle is not null && slide is not null)
            Ofrenda30LiveTitle.Text = $"{slide.Badge} · {slide.Title}";
        if (Ofrenda30TimeText is not null)
            Ofrenda30TimeText.Text = "Vista previa";
        if (Ofrenda30StatusText is not null)
            Ofrenda30StatusText.Text = slide is { Index: >= 2 }
                ? $"Vista previa (sin audio) · Al proyectar comenzará a sonar {slide.Badge}"
                : "Vista previa · Haz clic en Proyectar para enviar a pantalla";
        if (Ofrenda30ProjectButton is not null)
            Ofrenda30ProjectButton.Content = slide is { Index: >= 2 }
                ? $"▶ Proyectar desde {slide.Badge} (con audio)"
                : slide is not null
                    ? $"▶ Proyectar 30 Años ({slide.Badge})"
                    : "▶ Proyectar 30 Años (Pantalla limpia)";
        if (Ofrenda30PlayButton is not null) Ofrenda30PlayButton.Content = "▶ Play";
        if (Ofrenda30VideoButton is not null) Ofrenda30VideoButton.Content = "🎬 Video";
    }

    private async Task SendOfrendaPreviewSlideAsync(int slideIndex)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { slideIndex });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            await OfrendaHttp.PostAsync($"{OfrendaBaseUrl}/api/preview", content);
        }
        catch { }
    }

    private async Task PreviewOfrenda30SlideAsync(int slideIndex)
    {
        if (!_ready) return;
        var clamped = Math.Clamp(slideIndex, 0, Math.Max(0, _ofrendaSlides.Count - 1));
        _ofrendaPreparedSlideIndex = clamped;
        if (Ofrenda30SlidesList is not null && Ofrenda30SlidesList.SelectedIndex != clamped)
        {
            _ofrendaUpdatingSelection = true;
            Ofrenda30SlidesList.SelectedIndex = clamped;
            Ofrenda30SlidesList.ScrollIntoView(Ofrenda30SlidesList.SelectedItem);
            _ofrendaUpdatingSelection = false;
        }
        UpdateOfrenda30PreviewUi();

        var ok = await EnsureOfrendaServerRunningAsync();
        if (!ok)
        {
            if (Ofrenda30StatusText is not null)
                Ofrenda30StatusText.Text = "No se pudo iniciar el servidor local de 30 Años.";
            return;
        }

        await SendOfrendaPreviewSlideAsync(clamped);
        if (IsOfrenda30LiveOnAir) return;

        var previewTitle = FormatOfrendaPreviewTitle(clamped);
        if (IsPreviewingOfrenda30 && _session.Prepared is not null)
        {
            _session.Prepared.Title = previewTitle;
            PreparedTitleText.Text = previewTitle;
            SetStatus($"Vista previa (sin audio): {previewTitle}");
        }
        else
        {
            PrepareCue(CreateOfrenda30PreviewCue());
        }
    }

    private async Task<bool> EnsureOfrendaServerRunningAsync()
    {
        try
        {
            using var res = await OfrendaHttp.GetAsync($"{OfrendaBaseUrl}/api/state");
            if (res.IsSuccessStatusCode) return true;
        }
        catch { }

        if (!File.Exists(OfrendaServerScript)) return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{OfrendaServerScript}\" 8765 --no-open",
                WorkingDirectory = Path.GetDirectoryName(OfrendaServerScript) ?? "",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            Process.Start(psi);
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(250);
                try
                {
                    using var res = await OfrendaHttp.GetAsync($"{OfrendaBaseUrl}/api/state");
                    if (res.IsSuccessStatusCode) return true;
                }
                catch { }
            }
        }
        catch { }

        return false;
    }

    private async Task SendOfrendaCommandAsync(string action, object? value = null)
    {
        try
        {
            var payload = value is null
                ? JsonSerializer.Serialize(new { action })
                : JsonSerializer.Serialize(new { action, value });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            await OfrendaHttp.PostAsync($"{OfrendaBaseUrl}/api/cmd", content);
        }
        catch { }
    }

    private async Task PollOfrenda30StateAsync()
    {
        if (!_ready || Ofrenda30Panel is null || !Ofrenda30Panel.IsVisible) return;
        if (!IsOfrenda30LiveOnAir)
        {
            UpdateOfrenda30PreviewUi();
            return;
        }
        try
        {
            using var res = await OfrendaHttp.GetAsync($"{OfrendaBaseUrl}/api/state");
            if (!res.IsSuccessStatusCode) return;
            var json = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var slideIdx = root.TryGetProperty("slideIndex", out var sEl) ? sEl.GetInt32() : 0;
            var isPlaying = root.TryGetProperty("isPlaying", out var pEl) && pEl.GetBoolean();
            var videoOpen = root.TryGetProperty("videoOpen", out var vEl) && vEl.GetBoolean();
            var muted = root.TryGetProperty("muted", out var mEl) && mEl.GetBoolean();
            var cur = root.TryGetProperty("currentTime", out var cEl) ? cEl.GetDouble() : 0;
            var dur = root.TryGetProperty("duration", out var dEl) ? dEl.GetDouble() : 0;
            var rem = root.TryGetProperty("autoVideoRemaining", out var rEl) ? rEl.GetInt32() : 0;
            var connected = root.TryGetProperty("connected", out var cnEl) && cnEl.GetBoolean();

            _ofrendaPreparedSlideIndex = Math.Clamp(slideIdx, 0, Math.Max(0, _ofrendaSlides.Count - 1));
            var slide = GetOfrendaSlide(slideIdx);
            if (Ofrenda30LiveTitle is not null && slide is not null)
                Ofrenda30LiveTitle.Text = $"{slide.Badge} · {slide.Title}";

            if (Ofrenda30TimeText is not null)
                Ofrenda30TimeText.Text = $"{FormatOfrendaTime(cur)} / {FormatOfrendaTime(dur)}";

            if (Ofrenda30StatusText is not null)
                Ofrenda30StatusText.Text = connected
                    ? (isPlaying ? "● En vivo · Reproduciendo con fundido de catedral" : "● En pantalla · En pausa")
                    : "● Conectando con proyección…";

            if (Ofrenda30ProjectButton is not null)
                Ofrenda30ProjectButton.Content = "● En pantalla · 30 Años";

            if (Ofrenda30PlayButton is not null)
                Ofrenda30PlayButton.Content = isPlaying ? "⏸ Pausa" : "▶ Play";

            if (Ofrenda30VideoButton is not null)
                Ofrenda30VideoButton.Content = videoOpen
                    ? "🖼 Portada"
                    : (rem > 0 ? $"🎬 Video ({rem}s)" : "🎬 Video");

            if (Ofrenda30MuteButton is not null)
                Ofrenda30MuteButton.Content = muted ? "🔇" : "🔊";

            if (Ofrenda30SlidesList is not null && Ofrenda30SlidesList.SelectedIndex != slideIdx && slideIdx >= 0 && slideIdx < _ofrendaSlides.Count)
            {
                _ofrendaUpdatingSelection = true;
                Ofrenda30SlidesList.SelectedIndex = slideIdx;
                Ofrenda30SlidesList.ScrollIntoView(Ofrenda30SlidesList.SelectedItem);
                _ofrendaUpdatingSelection = false;
            }
        }
        catch
        {
            if (Ofrenda30StatusText is not null)
                Ofrenda30StatusText.Text = "Servidor detenido · Haz clic en Proyectar para iniciar";
        }
    }

    private static string FormatOfrendaTime(double sec)
    {
        if (double.IsNaN(sec) || double.IsInfinity(sec) || sec < 0) return "0:00";
        var total = (int)Math.Floor(sec);
        return $"{total / 60}:{total % 60:D2}";
    }

    private async void Ofrenda30ProjectClick(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (IsOfrenda30LiveOnAir)
        {
            SetStatus("30 Años · Ofrenda de Gratitud ya está en pantalla.");
            return;
        }
        if (Ofrenda30StatusText is not null) Ofrenda30StatusText.Text = "Preparando 30 Años…";
        var ok = await EnsureOfrendaServerRunningAsync();
        if (!ok)
        {
            SetStatus("No se pudo iniciar el servidor local de 30 Años.", true);
            return;
        }
        var targetSlide = _ofrendaPreparedSlideIndex;
        var slide = GetOfrendaSlide(targetSlide);
        var cue = CopyCue(CreateOfrenda30LiveCue(targetSlide));
        // Prepare session state directly without spawning a throwaway preview Chromium instance
        // milliseconds before ProjectPrepared() creates the real output BrowserSourceView.
        _preparedScene = null;
        _independentScenePreview = false;
        _previewAnimatedLogo = false;
        _preparedReading = null;
        _session.Prepare(cue);
        ProjectPrepared();
        SetStatus(slide is { Index: >= 2 }
            ? $"Proyectando 30 Años desde {slide.Badge} ({slide.Title}) con audio."
            : "Proyectando 30 Años · Ofrenda de Gratitud.");
    }

    private async void Ofrenda30AddToOrderClick(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        await EnsureOfrendaServerRunningAsync();
        AddToPlan(CreateOfrenda30Cue());
        SetStatus("«30 Años · Ofrenda de Gratitud» agregado al orden del culto.");
    }

    private async void Ofrenda30SlideSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _ofrendaUpdatingSelection) return;
        if (Ofrenda30SlidesList.SelectedItem is not Ofrenda30SlideItem item) return;
        if (IsOfrenda30LiveOnAir)
        {
            _ofrendaPreparedSlideIndex = item.Index;
            await SendOfrendaCommandAsync("goto", item.Index);
        }
        else
        {
            await PreviewOfrenda30SlideAsync(item.Index);
        }
    }

    private async void Ofrenda30SlideMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || IsOfrenda30LiveOnAir) return;
        if (e.OriginalSource is not DependencyObject source) return;
        DependencyObject? current = source;
        while (current is not null && current is not ListBoxItem)
            current = VisualTreeHelper.GetParent(current);
        if (current is ListBoxItem { DataContext: Ofrenda30SlideItem item }
            && (!IsPreviewingOfrenda30 || _ofrendaPreparedSlideIndex != item.Index))
        {
            await PreviewOfrenda30SlideAsync(item.Index);
        }
    }

    private async void Ofrenda30PrevClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("prev");
        else await PreviewOfrenda30SlideAsync(_ofrendaPreparedSlideIndex - 1);
    }

    private async void Ofrenda30NextClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("next");
        else await PreviewOfrenda30SlideAsync(_ofrendaPreparedSlideIndex + 1);
    }

    private async void Ofrenda30PlayClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("togglePlay");
        else SetStatus("En vista previa el audio está apagado. Pulsa Proyectar para empezar a sonar.");
    }

    private async void Ofrenda30VideoClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("toggleVideo");
        else SetStatus("Pulsa Proyectar para abrir el video en pantalla.");
    }

    private async void Ofrenda30BestClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("jumpBest");
    }

    private async void Ofrenda30ZeroClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("restartZero");
    }

    private async void Ofrenda30MuteClick(object sender, RoutedEventArgs e)
    {
        if (IsOfrenda30LiveOnAir) await SendOfrendaCommandAsync("toggleMute");
    }

    private async void Ofrenda30Finale2026Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (IsOfrenda30LiveOnAir)
        {
            await SendOfrendaCommandAsync("fullscreen2026");
            SetStatus("2026 · Jehová es mi Luz en pantalla completa hasta el final.");
        }
        else
        {
            var slide2026 = _ofrendaSlides.FirstOrDefault(s => s.Badge == "2026");
            if (slide2026 is not null) await PreviewOfrenda30SlideAsync(slide2026.Index);
        }
    }
}
