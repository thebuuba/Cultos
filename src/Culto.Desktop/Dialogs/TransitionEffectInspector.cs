using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Projection;
using Microsoft.Win32;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

/// <summary>
/// Contextual interactive parameter panel for all visual transitions
/// (Luma Wipe 33-mask gallery, Stinger/Logo, Fade to Color, Slide/Swipe, Blur/Whip, Light Leak, 3D, Split).
/// </summary>
internal sealed class TransitionEffectInspector : Border
{
    private readonly StackPanel _content = new();
    private readonly TextBlock _title = Text("Ajustes del efecto", 17, bold: true);
    private readonly TextBlock _subtitle = Text("", 12, Muted);
    private readonly Grid _bodyHost = new() { Margin = new Thickness(0, 14, 0, 0) };

    private TransitionOptions _options = new();
    private string? _logoPath;
    private string _lumaCategory = "Todas";
    private bool _loading;

    public event Action? Changed;

    public TransitionEffectInspector(string? logoPath = null)
    {
        _logoPath = logoPath;
        Background = PanelBg;
        BorderBrush = LineBorder;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(16);
        Padding = new Thickness(18);
        Margin = new Thickness(0, 0, 0, 18);

        _subtitle.Margin = new Thickness(0, 4, 0, 0);
        _content.Children.Add(_title);
        _content.Children.Add(_subtitle);
        _content.Children.Add(_bodyHost);
        Child = _content;
    }

    public void Load(TransitionOptions options)
    {
        _options = options;
        _loading = true;
        try { RebuildForKind(); }
        finally { _loading = false; }
    }

    private void NotifyChanged()
    {
        if (_loading) return;
        Changed?.Invoke();
    }

    private void RebuildForKind()
    {
        _bodyHost.Children.Clear();
        var kind = _options.Kind;
        var info = TransitionCatalog.Effects.FirstOrDefault(e => e.Kind == kind);
        _title.Text = info is null ? "Ajustes del efecto" : $"Ajustes · {info.Name}";
        _subtitle.Text = info?.Description ?? "";

        UIElement? editor = kind switch
        {
            "Slide" => BuildDirectionEditor(includeSwipeMode: false),
            "Swipe" => BuildDirectionEditor(includeSwipeMode: true),
            "FadeToColor" => BuildFadeToColorEditor(),
            "LumaWipe" => BuildLumaWipeEditor(),
            "Stinger" => BuildStingerEditor(),
            "StopMotionLogos" => BuildStopMotionEditor(),
            "Blur" => BuildBlurEditor(),
            "LightLeak" => BuildLightLeakEditor(),
            "Cube3D" => Build3DEditor(),
            "Split" => BuildSplitEditor(),
            _ => null
        };

        if (editor is null)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Visibility = Visibility.Visible;
        _bodyHost.Children.Add(editor);
    }

    private UIElement BuildDirectionEditor(bool includeSwipeMode)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Dirección"));
        panel.Children.Add(BuildDirectionRow(_options.Direction, dir => { _options.Direction = dir; NotifyChanged(); }));

        if (includeSwipeMode)
        {
            panel.Children.Add(SectionLabel("Modo de cortinilla", 14));
            panel.Children.Add(BuildSegmentRow(
                [("In", "Entrar revelando"), ("Out", "Salir descubriendo")],
                _options.SwipeMode,
                mode => { _options.SwipeMode = mode; NotifyChanged(); }));
        }
        return panel;
    }

    private UIElement BuildFadeToColorEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Color intermedio"));
        panel.Children.Add(BuildColorPicker(
            [("#000000", "Negro"), ("#FFFFFF", "Destello blanco"), ("#F5C469", "Dorado suave"), ("#0D73E8", "Azul Luxon"), ("#171B22", "Pizarra")],
            _options.ColorFade.Color,
            "FadeColorHex",
            hex => { _options.ColorFade = _options.ColorFade with { Color = hex }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Punto pico del color", "FadeColorPeak", 15, 85,
            Math.Round(_options.ColorFade.PeakPoint * 100), "%", Jade,
            v => { _options.ColorFade = _options.ColorFade with { PeakPoint = v / 100.0 }; NotifyChanged(); }));
        return panel;
    }

    private UIElement BuildLumaWipeEditor()
    {
        var panel = new StackPanel();
        var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

        var browse = Button("Cargar máscara propia…", "BrowseLumaMask", () =>
        {
            var dlg = new OpenFileDialog
            {
                Title = "Elegir máscara Luma Wipe (escala de grises)",
                Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true) return;
            _options.Luma = _options.Luma with { CustomMaskPath = dlg.FileName };
            RebuildForKind();
            NotifyChanged();
        });
        DockPanel.SetDock(browse, Dock.Right);
        topBar.Children.Add(browse);

        if (!string.IsNullOrWhiteSpace(_options.Luma.CustomMaskPath))
        {
            var clearCustom = Button("Usar catálogo", "ClearCustomLumaMask", () =>
            {
                _options.Luma = _options.Luma with { CustomMaskPath = null };
                RebuildForKind();
                NotifyChanged();
            });
            clearCustom.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(clearCustom, Dock.Right);
            topBar.Children.Add(clearCustom);
        }

        var categories = BuildSegmentRow(
            [("Todas", "Todas (33)"), ("Orgánicos", "Orgánicos"), ("Cortinas", "Cortinas"), ("Radiales", "Radiales"), ("Geométricos", "Geométricos")],
            _lumaCategory,
            cat => { _lumaCategory = cat; RebuildForKind(); });
        topBar.Children.Add(categories);
        panel.Children.Add(topBar);

        if (!string.IsNullOrWhiteSpace(_options.Luma.CustomMaskPath))
        {
            var customBanner = Text("Máscara personalizada activa: " + Path.GetFileName(_options.Luma.CustomMaskPath), 12, PrimaryText, bold: true);
            customBanner.Margin = new Thickness(0, 0, 0, 10);
            panel.Children.Add(customBanner);
        }

        var gallery = new WrapPanel();
        var filtered = _lumaCategory == "Todas"
            ? LumaMaskCatalog.Bundled
            : LumaMaskCatalog.Bundled.Where(m => m.Category == _lumaCategory).ToArray();

        foreach (var mask in filtered)
        {
            bool selected = string.IsNullOrWhiteSpace(_options.Luma.CustomMaskPath)
                && string.Equals(_options.Luma.MaskId, mask.Id, StringComparison.OrdinalIgnoreCase);

            var tileContent = new StackPanel { Width = 86 };
            var thumbFrame = new Border
            {
                Width = 78, Height = 44, CornerRadius = new CornerRadius(6), ClipToBounds = true,
                Background = Brushes.Black, BorderBrush = selected ? Primary : LineBorder, BorderThickness = new Thickness(1),
                Child = new Image { Source = LumaMaskCatalog.GetThumbnail(mask.Id), Stretch = Stretch.UniformToFill }
            };
            var label = Text(mask.Name, 11, selected ? Brushes.White : Muted, bold: selected);
            label.TextAlignment = TextAlignment.Center;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.TextWrapping = TextWrapping.NoWrap;
            label.Margin = new Thickness(0, 4, 0, 0);
            tileContent.Children.Add(thumbFrame);
            tileContent.Children.Add(label);

            var btn = new Button
            {
                Name = "LumaMask_" + Path.GetFileNameWithoutExtension(mask.Id).Replace('-', '_'),
                Content = tileContent,
                Padding = new Thickness(5, 6, 5, 5),
                Margin = new Thickness(0, 0, 8, 8),
                Background = selected ? Brush("#142F4D") : InputBg,
                BorderBrush = selected ? Primary : LineBorder,
                BorderThickness = new Thickness(selected ? 1.5 : 1),
                ToolTip = $"{mask.Name} ({mask.Category})"
            };
            btn.SetResourceReference(StyleProperty, "EditorButton");
            btn.Background = selected ? Brush("#142F4D") : InputBg;
            btn.BorderBrush = selected ? Primary : LineBorder;
            btn.BorderThickness = new Thickness(selected ? 1.5 : 1);
            AutomationProperties.SetName(btn, $"{mask.Name} ({mask.Category})");
            btn.Click += (_, _) =>
            {
                _options.Luma = _options.Luma with { MaskId = mask.Id, CustomMaskPath = null };
                RebuildForKind();
                NotifyChanged();
            };
            gallery.Children.Add(btn);
        }

        var galleryScroll = new ScrollViewer
        {
            Content = gallery,
            MaxHeight = 205,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 4, 0)
        };
        panel.Children.Add(galleryScroll);

        var controls = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var softness = BuildSliderRow("Suavidad del borde", "LumaSoftness", 0, 100,
            Math.Round(_options.Luma.Softness * 100), "%", Cyan,
            v => { _options.Luma = _options.Luma with { Softness = v / 100.0 }; NotifyChanged(); });
        controls.Children.Add(softness);

        var invert = new CheckBox
        {
            Name = "LumaInvert",
            Content = "Invertir dirección",
            IsChecked = _options.Luma.Invert,
            Foreground = TextInk,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 6)
        };
        invert.Checked += (_, _) => { _options.Luma = _options.Luma with { Invert = true }; NotifyChanged(); };
        invert.Unchecked += (_, _) => { _options.Luma = _options.Luma with { Invert = false }; NotifyChanged(); };
        Grid.SetColumn(invert, 2);
        controls.Children.Add(invert);
        panel.Children.Add(controls);

        return panel;
    }

    private UIElement BuildStingerEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Origen del Stinger"));
        panel.Children.Add(BuildSegmentRow(
            [("BuiltInLogo", "Logo de iglesia integrado"), ("VideoFile", "Video personalizado (.webm / .mov / .mp4)")],
            _options.Stinger.Mode,
            mode => { _options.Stinger = _options.Stinger with { Mode = mode }; RebuildForKind(); NotifyChanged(); }));

        if (_options.Stinger.Mode == "BuiltInLogo")
        {
            panel.Children.Add(SectionLabel("Estilo animado con tu logo", 14));
            panel.Children.Add(BuildSegmentRow(
                [("Ribbon", "Cinta de luz"), ("LogoBurst", "Destello de logo"), ("LightSweep", "Onda expansiva")],
                _options.Stinger.BuiltInStyle,
                style => { _options.Stinger = _options.Stinger with { BuiltInStyle = style }; RebuildForKind(); NotifyChanged(); }));

            panel.Children.Add(SectionLabel("Color de acento", 14));
            panel.Children.Add(BuildColorPicker(
                [("#0D73E8", "Azul Luxon"), ("#24B27E", "Esmeralda"), ("#F59E0B", "Dorado"), ("#8B5CF6", "Violeta"), ("#EF4444", "Carmesí"), ("#FFFFFF", "Blanco")],
                _options.Stinger.AccentColor,
                "StingerAccentHex",
                hex => { _options.Stinger = _options.Stinger with { AccentColor = hex }; NotifyChanged(); }));

            var logoHint = !string.IsNullOrWhiteSpace(_logoPath) && File.Exists(_logoPath)
                ? "Usando automáticamente el logo configurado en Luxon: " + Path.GetFileName(_logoPath)
                : "Usando el emblema Luxon (si configuras un Logo de iglesia en Configuración, aparecerá aquí automáticamente).";
            var hintBlock = Text(logoHint, 11.5, Muted);
            hintBlock.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(hintBlock);
        }
        else
        {
            panel.Children.Add(SectionLabel("Archivo de video Stinger", 14));
            var fileRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var fileButtons = new StackPanel { Orientation = Orientation.Horizontal };
            var choose = Button("Elegir video…", "ChooseStingerVideo", () =>
            {
                var dlg = new OpenFileDialog
                {
                    Title = "Elegir video Stinger",
                    Filter = "Videos Stinger|*.webm;*.mov;*.mp4;*.mkv|Todos los archivos|*.*",
                    CheckFileExists = true
                };
                if (dlg.ShowDialog() != true) return;
                _options.Stinger = _options.Stinger with { VideoPath = dlg.FileName };
                RebuildForKind();
                NotifyChanged();
            });
            fileButtons.Children.Add(choose);
            if (!string.IsNullOrWhiteSpace(_options.Stinger.VideoPath))
            {
                var clearVideo = Button("Quitar video", "ClearStingerVideo", () =>
                {
                    _options.Stinger = _options.Stinger with { VideoPath = null };
                    RebuildForKind();
                    NotifyChanged();
                });
                clearVideo.Margin = new Thickness(6, 0, 0, 0);
                fileButtons.Children.Add(clearVideo);
            }
            DockPanel.SetDock(fileButtons, Dock.Right);
            fileRow.Children.Add(fileButtons);

            var pathText = Text(string.IsNullOrWhiteSpace(_options.Stinger.VideoPath)
                ? "Ningún video seleccionado (se usará el Logo integrado como respaldo)."
                : Path.GetFileName(_options.Stinger.VideoPath), 12.5,
                string.IsNullOrWhiteSpace(_options.Stinger.VideoPath) ? Muted : TextInk);
            pathText.Margin = new Thickness(0, 0, 12, 0);
            fileRow.Children.Add(pathText);
            panel.Children.Add(fileRow);

            panel.Children.Add(SectionLabel("Transparencia del video", 6));
            panel.Children.Add(BuildSegmentRow(
                [("Auto", "Automático"), ("LumaBlack", "Fondo negro (MP4)"), ("Alpha", "Canal Alfa (WebM/MOV)")],
                _options.Stinger.MatteMode,
                matte => { _options.Stinger = _options.Stinger with { MatteMode = matte }; RebuildForKind(); NotifyChanged(); }));

            var audioCheck = new CheckBox
            {
                Name = "StingerAudioEnabled",
                Content = "Reproducir sonido del video Stinger",
                IsChecked = _options.Stinger.AudioEnabled,
                Foreground = TextInk,
                Margin = new Thickness(0, 12, 0, 4)
            };
            audioCheck.Checked += (_, _) => { _options.Stinger = _options.Stinger with { AudioEnabled = true }; NotifyChanged(); };
            audioCheck.Unchecked += (_, _) => { _options.Stinger = _options.Stinger with { AudioEnabled = false }; NotifyChanged(); };
            panel.Children.Add(audioCheck);
        }

        panel.Children.Add(BuildSliderRow("Punto de corte entre escenas", "StingerCutPoint", 15, 85,
            _options.Stinger.CutPointPercent, "%", Violet,
            v => { _options.Stinger = _options.Stinger with { CutPointPercent = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private UIElement BuildBlurEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Estilo de desenfoque"));
        panel.Children.Add(BuildSegmentRow(
            [("RackFocus", "Enfoque de cine (Rack Focus)"), ("Whip", "Barrido rápido (Whip Pan)")],
            _options.Blur.Style,
            style => { _options.Blur = _options.Blur with { Style = style }; RebuildForKind(); NotifyChanged(); }));

        if (_options.Blur.Style == "Whip")
        {
            panel.Children.Add(SectionLabel("Dirección del barrido", 14));
            panel.Children.Add(BuildDirectionRow(_options.Direction, dir => { _options.Direction = dir; NotifyChanged(); }));
        }

        panel.Children.Add(BuildSliderRow("Intensidad del desenfoque", "BlurIntensity", 10, 100,
            _options.Blur.Intensity, "%", Cyan,
            v => { _options.Blur = _options.Blur with { Intensity = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private UIElement BuildLightLeakEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Tono de luz"));
        panel.Children.Add(BuildColorPicker(
            [("#FFB84D", "Dorado cálido"), ("#FFF4DC", "Blanco celestial"), ("#4DA6FF", "Azul Luxon"), ("#FF7A3D", "Ámbar"), ("#C084FC", "Violeta")],
            _options.LightLeak.Color,
            "LightLeakColorHex",
            hex => { _options.LightLeak = _options.LightLeak with { Color = hex }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Ángulo del haz de luz", "LightLeakAngle", 0, 360,
            _options.LightLeak.Angle, "°", Cyan,
            v => { _options.LightLeak = _options.LightLeak with { Angle = (int)Math.Round(v) }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Intensidad del destello", "LightLeakIntensity", 20, 100,
            _options.LightLeak.Intensity, "%", Violet,
            v => { _options.LightLeak = _options.LightLeak with { Intensity = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private UIElement Build3DEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Geometría 3D"));
        panel.Children.Add(BuildSegmentRow(
            [("Cube", "Cubo 3D"), ("Flip", "Volteo de tarjeta"), ("Door", "Puerta 3D")],
            _options.ThreeD.Style,
            style => { _options.ThreeD = _options.ThreeD with { Style = style }; RebuildForKind(); NotifyChanged(); }));

        panel.Children.Add(SectionLabel("Dirección del giro", 14));
        panel.Children.Add(BuildDirectionRow(_options.Direction, dir => { _options.Direction = dir; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Profundidad de perspectiva", "ThreeDPerspective", 25, 85,
            _options.ThreeD.Perspective, "%", Primary,
            v => { _options.ThreeD = _options.ThreeD with { Perspective = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private UIElement BuildSplitEditor()
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionLabel("Orientación del telón"));
        panel.Children.Add(BuildSegmentRow(
            [("Horizontal", "Horizontal (Izq / Der)"), ("Vertical", "Vertical (Arriba / Abajo)")],
            _options.Split.Orientation,
            orient => { _options.Split = _options.Split with { Orientation = orient }; RebuildForKind(); NotifyChanged(); }));

        panel.Children.Add(SectionLabel("Movimiento", 14));
        panel.Children.Add(BuildSegmentRow(
            [("Open", "Abrir telón"), ("Close", "Cerrar telón")],
            _options.Split.Reverse ? "Close" : "Open",
            mode => { _options.Split = _options.Split with { Reverse = mode == "Close" }; RebuildForKind(); NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Zoom de profundidad detrás", "SplitDepthZoom", 0, 15,
            _options.Split.DepthZoom, "%", Jade,
            v => { _options.Split = _options.Split with { DepthZoom = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private UIElement BuildStopMotionEditor()
    {
        var panel = new StackPanel();

        panel.Children.Add(SectionLabel("Logos a mostrar"));
        panel.Children.Add(BuildSegmentRow(
            [("Both", "Ambos alternados"), ("Light", "Solo blanco"), ("Dark", "Solo negro"), ("Custom", "Logo propio")],
            _options.StopMotion.LogoStyle,
            style => { _options.StopMotion = _options.StopMotion with { LogoStyle = style }; RebuildForKind(); NotifyChanged(); }));

        if (_options.StopMotion.LogoStyle == "Custom")
        {
            var fileRow = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
            var fileButtons = new StackPanel { Orientation = Orientation.Horizontal };
            var pick = Button("Elegir PNG…", "ChooseStopMotionLogo", () =>
            {
                var dlg = new OpenFileDialog { Title = "Elegir logo PNG transparente", Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.webp", CheckFileExists = true };
                if (dlg.ShowDialog() != true) return;
                _options.StopMotion = _options.StopMotion with { CustomLogoPath = dlg.FileName };
                RebuildForKind();
                NotifyChanged();
            });
            fileButtons.Children.Add(pick);
            if (!string.IsNullOrWhiteSpace(_options.StopMotion.CustomLogoPath))
            {
                var clearLogo = Button("Quitar PNG", "ClearStopMotionLogo", () =>
                {
                    _options.StopMotion = _options.StopMotion with { CustomLogoPath = null };
                    RebuildForKind();
                    NotifyChanged();
                });
                clearLogo.Margin = new Thickness(6, 0, 0, 0);
                fileButtons.Children.Add(clearLogo);
            }
            DockPanel.SetDock(fileButtons, Dock.Right);
            fileRow.Children.Add(fileButtons);
            fileRow.Children.Add(Text(string.IsNullOrWhiteSpace(_options.StopMotion.CustomLogoPath)
                ? "Usando el Logo configurado en Luxon (o elige un PNG propio)."
                : Path.GetFileName(_options.StopMotion.CustomLogoPath), 12, Muted));
            panel.Children.Add(fileRow);
        }

        panel.Children.Add(SectionLabel("Forma de llenado y vaciado", 12));
        panel.Children.Add(BuildSegmentRow(
            [("Collage", "Lluvia / Collage"), ("Wave", "Ola lateral →"), ("Spiral", "Espiral"), ("Explosion", "Desde el centro")],
            _options.StopMotion.Pattern,
            pat => { _options.StopMotion = _options.StopMotion with { Pattern = pat }; RebuildForKind(); NotifyChanged(); }));

        panel.Children.Add(SectionLabel("Color del fondo en movimiento", 12));
        panel.Children.Add(BuildColorPicker(
            [("#0D73E8", "Azul Luxon"), ("#D9942A", "Dorado cálido"), ("#E6DCCB", "Papel crema"), ("#1C2533", "Pizarra oscuro"), ("#24B27E", "Esmeralda"), ("#6D28D9", "Violeta")],
            _options.StopMotion.BackgroundColor,
            "StopMotionBgHex",
            hex => { _options.StopMotion = _options.StopMotion with { BackgroundColor = hex }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Cadencia stop-motion (pocos FPS)", "StopMotionFps", 6, 18,
            _options.StopMotion.Fps, " fps", Cyan,
            v => { _options.StopMotion = _options.StopMotion with { Fps = (int)Math.Round(v) }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Cantidad de logos al llenar", "StopMotionCount", 16, 48,
            _options.StopMotion.LogoCount, " logos", Jade,
            v => { _options.StopMotion = _options.StopMotion with { LogoCount = (int)Math.Round(v) }; NotifyChanged(); }));

        panel.Children.Add(BuildSliderRow("Punto de cambio de escena (en el llenado)", "StopMotionCut", 35, 65,
            _options.StopMotion.CutPointPercent, "%", Violet,
            v => { _options.StopMotion = _options.StopMotion with { CutPointPercent = (int)Math.Round(v) }; NotifyChanged(); }));

        return panel;
    }

    private static TextBlock SectionLabel(string title, double topMargin = 0)
    {
        var label = Text(title, 12, Muted, bold: true);
        label.Margin = new Thickness(0, topMargin, 0, 8);
        return label;
    }

    private UIElement BuildDirectionRow(string current, Action<string> onPick) =>
        BuildSegmentRow(
            [("Left", "← Izquierda"), ("Right", "→ Derecha"), ("Up", "↑ Arriba"), ("Down", "↓ Abajo")],
            current,
            dir => { onPick(dir); RebuildForKind(); });

    private static WrapPanel BuildSegmentRow((string Id, string Label)[] items, string active, Action<string> onPick)
    {
        var row = new WrapPanel();
        foreach (var (id, label) in items)
        {
            bool selected = id == active;
            var btn = Button(label, "Seg_" + id, () => onPick(id), primary: selected);
            btn.Margin = new Thickness(0, 0, 8, 6);
            btn.Padding = new Thickness(12, 6, 12, 6);
            btn.MinHeight = 32;
            row.Children.Add(btn);
        }
        return row;
    }

    private UIElement BuildColorPicker((string Hex, string Label)[] swatches, string currentHex, string boxName, Action<string> onChanged)
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var box = new TextBox
        {
            Name = boxName,
            Text = currentHex,
            Width = 98,
            Height = 34,
            MinHeight = 34,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(4, 0, 0, 6),
            Background = InputBg,
            Foreground = TextInk,
            BorderBrush = LineBorder,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(box, "Código de color hexadecimal");

        foreach (var (hex, name) in swatches)
        {
            bool selected = string.Equals(hex, currentHex, StringComparison.OrdinalIgnoreCase);
            var swatch = new Button
            {
                Width = 34, Height = 34, MinHeight = 34, Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 8, 6),
                Background = Brush(hex),
                BorderBrush = selected ? Primary : LineBorder,
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                ToolTip = $"{name} ({hex})"
            };
            AutomationProperties.SetName(swatch, $"Color {name} ({hex})");
            swatch.SetResourceReference(StyleProperty, "EditorButton");
            swatch.Background = Brush(hex);
            swatch.BorderBrush = selected ? Primary : LineBorder;
            swatch.BorderThickness = new Thickness(selected ? 2.5 : 1);
            swatch.Click += (_, _) =>
            {
                box.Text = hex;
                onChanged(hex);
                RebuildForKind();
            };
            row.Children.Add(swatch);
        }

        box.TextChanged += (_, _) =>
        {
            var normalized = TransitionCatalog.NormalizeHexColor(box.Text, "");
            if (normalized.Length == 7) onChanged(normalized);
        };
        row.Children.Add(box);
        return row;
    }

    private static StackPanel BuildSliderRow(string label, string name, double min, double max, double value, string suffix, Brush accent, Action<double> onChanged)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var readout = Text($"{Math.Round(value)}{suffix}", 12, accent, bold: true);
        DockPanel.SetDock(readout, Dock.Right);
        header.Children.Add(readout);
        header.Children.Add(Text(label, 12, Muted, bold: true));
        stack.Children.Add(header);

        var slider = new Slider
        {
            Name = name,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Foreground = accent,
            IsSnapToTickEnabled = true,
            TickFrequency = 1
        };
        slider.SetResourceReference(StyleProperty, "EditorSlider");
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) =>
        {
            readout.Text = $"{Math.Round(e.NewValue)}{suffix}";
            onChanged(e.NewValue);
        };
        stack.Children.Add(slider);
        return stack;
    }
}
