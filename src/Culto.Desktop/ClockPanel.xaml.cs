using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop;

public partial class ClockPanel : UserControl, IDisposable
{
    private Cue _cue = NewCue(new ProjectionClockOptions());
    private bool _loading = true, _validDuration = true;
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(250) };
    public Cue SelectedCue => _cue;
    public event Action<Cue>? PrepareRequested, ProjectRequested, AddToOrderRequested;
    public event Action? HideOverlayRequested, OptionsChanged;

    public ClockPanel()
    {
        InitializeComponent(); _loading = false;
        SelectCue(_cue);
        _refresh.Tick += (_, _) => RefreshState();
        Loaded += (_, _) => _refresh.Start();
        Unloaded += (_, _) => _refresh.Stop();
    }

    private static Cue NewCue(ProjectionClockOptions options) => new() { Kind = CueKind.Text, Clock = options, Title = "Hora actual" };

    public void SelectCue(Cue cue)
    {
        if (cue.Clock is not { } options) return;
        options.Validate(); _cue = cue; _loading = true;
        ClockMode.SelectedIndex = options.Mode == ProjectionClockMode.CurrentTime ? 0 : 1;
        ClockMinutes.Text = (options.DurationSeconds / 60).ToString(CultureInfo.InvariantCulture);
        ClockSeconds.Text = (options.DurationSeconds % 60).ToString(CultureInfo.InvariantCulture);
        Clock24Hour.IsChecked = options.Use24Hour;
        ClockShowSeconds.IsChecked = options.ShowSeconds;
        ClockShowDate.IsChecked = options.ShowDate;
        ClockDesignPicker.SelectedIndex = (int)options.Design;
        ClockPalettePicker.SelectedIndex = (int)options.Palette;
        ClockTransitionPicker.SelectedIndex = (int)options.Transition;
        ClockProjectionMode.SelectedIndex = options.Overlay ? 1 : 0;
        ClockPositionPicker.SelectedIndex = (int)options.Position;
        _validDuration = true; _loading = false; ClockPanelPreview.Configure(options, options.Overlay); RefreshState();
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var options = _cue.Clock!.Copy();
        options.Mode = ClockMode.SelectedIndex == 1 ? ProjectionClockMode.Countdown : ProjectionClockMode.CurrentTime;
        SelectCue(NewCue(options)); Changed();
    }

    private void NewClick(object sender, RoutedEventArgs e) { SelectCue(NewCue(_cue.Clock!.Copy())); Changed(); }
    private void TestTransitionClick(object sender, RoutedEventArgs e) => ClockPanelPreview.PlayEnterTransition();

    private void FormatChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _cue.Clock!.Use24Hour = Clock24Hour.IsChecked == true;
        _cue.Clock.ShowSeconds = ClockShowSeconds.IsChecked == true;
        _cue.Clock.ShowDate = ClockShowDate.IsChecked == true;
        Changed();
    }

    private void StyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (ClockDesignPicker.SelectedIndex >= 0) _cue.Clock!.Design = (ClockDesign)ClockDesignPicker.SelectedIndex;
        if (ClockPalettePicker.SelectedIndex >= 0) _cue.Clock!.Palette = (ClockPalette)ClockPalettePicker.SelectedIndex;
        if (ClockTransitionPicker.SelectedIndex >= 0) _cue.Clock!.Transition = (ClockTransition)ClockTransitionPicker.SelectedIndex;
        Changed();
        if (IsLoaded) ClockPanelPreview.PlayEnterTransition();
    }

    private void DurationChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        _validDuration = int.TryParse(ClockMinutes.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            && int.TryParse(ClockSeconds.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && minutes is >= 0 and <= 1440 && seconds is >= 0 and <= 59 && (long)minutes * 60 + seconds is >= 1 and <= 86400;
        if (_validDuration) _cue.Clock!.DurationSeconds = int.Parse(ClockMinutes.Text, CultureInfo.InvariantCulture) * 60 + int.Parse(ClockSeconds.Text, CultureInfo.InvariantCulture);
        Changed();
    }
    private void ProjectionChanged(object sender, SelectionChangedEventArgs e)
    { if (!_loading) { _cue.Clock!.Overlay = ClockProjectionMode.SelectedIndex == 1; Changed(); } }
    private void PositionChanged(object sender, SelectionChangedEventArgs e)
    { if (!_loading) { _cue.Clock!.Position = (ClockPosition)ClockPositionPicker.SelectedIndex; Changed(); } }

    private void Changed()
    {
        var seconds = _cue.Clock!.DurationSeconds;
        var duration = (seconds >= 3600 ? (seconds / 3600).ToString("00", CultureInfo.InvariantCulture) + ":" : "")
            + (seconds / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        _cue.Title = _cue.Clock!.Mode == ProjectionClockMode.CurrentTime ? "Hora actual"
            : "Temporizador " + duration;
        ClockPanelPreview.Configure(_cue.Clock, _cue.Clock.Overlay); RefreshState(); OptionsChanged?.Invoke();
    }

    private void RefreshState()
    {
        var options = _cue.Clock!;
        var countdown = options.Mode == ProjectionClockMode.Countdown;
        var valid = !countdown || _validDuration;
        ClockDurationFields.Visibility = countdown ? Visibility.Visible : Visibility.Collapsed;
        ClockFormatFields.Visibility = countdown ? Visibility.Collapsed : Visibility.Visible;
        ClockPositionFields.Visibility = options.Overlay ? Visibility.Visible : Visibility.Collapsed;
        ClockInputError.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        ClockInputError.Text = "Indica una duración entre 1 segundo y 24 horas; segundos de 0 a 59.";
        var timer = options.Timer;
        ClockMinutes.IsEnabled = ClockSeconds.IsEnabled = !timer.IsRunning;
        ClockStart.IsEnabled = valid && !timer.IsRunning && timer.Remaining > TimeSpan.Zero;
        ClockPause.IsEnabled = timer.IsRunning;
        ClockStart.Content = timer.IsRunning ? "En marcha" : timer.Remaining < TimeSpan.FromSeconds(options.DurationSeconds) ? "Continuar" : "Iniciar";
        ClockStateText.Text = timer.IsRunning ? "En marcha" : timer.Remaining == TimeSpan.Zero ? "Tiempo terminado"
            : timer.Remaining < TimeSpan.FromSeconds(options.DurationSeconds) ? "En pausa" : "Detenido";
        ClockPrepare.IsEnabled = ClockProject.IsEnabled = ClockAddToOrder.IsEnabled = valid;
        ClockPanelPreview.Refresh();
    }

    private void StartClick(object sender, RoutedEventArgs e) { if (_validDuration) _cue.Clock!.Timer.Start(); RefreshState(); }
    private void PauseClick(object sender, RoutedEventArgs e) { _cue.Clock!.Timer.Pause(); RefreshState(); }
    private void ResetClick(object sender, RoutedEventArgs e) { _cue.Clock!.Timer.Reset(_cue.Clock.DurationSeconds); SelectCue(_cue); }
    private void PrepareClick(object sender, RoutedEventArgs e) { if (_validDuration || _cue.Clock!.Mode == ProjectionClockMode.CurrentTime) PrepareRequested?.Invoke(_cue); }
    public void ProjectSelected() { if (_validDuration || _cue.Clock!.Mode == ProjectionClockMode.CurrentTime) ProjectRequested?.Invoke(_cue); }
    private void ProjectClick(object sender, RoutedEventArgs e) => ProjectSelected();
    private void AddClick(object sender, RoutedEventArgs e) { if (_validDuration || _cue.Clock!.Mode == ProjectionClockMode.CurrentTime) AddToOrderRequested?.Invoke(_cue); }
    private void HideOverlayClick(object sender, RoutedEventArgs e) => HideOverlayRequested?.Invoke();
    public void Dispose() { _refresh.Stop(); ClockPanelPreview.Dispose(); }
}
