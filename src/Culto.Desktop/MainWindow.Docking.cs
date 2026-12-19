using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Data;
using System.Xml;
using System.Xml.Linq;
using System.Windows.Media;
using System.Runtime.CompilerServices;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonDock.Serializer.Xml;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private readonly Dictionary<string, object> _dockContents = new();
    private readonly HashSet<object> _dockContentSet = new(ReferenceEqualityComparer.Instance);
    private string _defaultDockLayout = "";
    private readonly ConditionalWeakTable<LayoutAnchorablePaneControl, object> _roundedDockPanes = new();
    private readonly ConditionalWeakTable<LayoutPanelControl, object> _joinedMonitorCards = new();
    private readonly ConditionalWeakTable<AnchorablePaneTitle, object> _styledDockTitles = new();
    private readonly ConditionalWeakTable<LayoutAnchorableTabItem, object> _styledDockTabItems = new();
    private readonly ConditionalWeakTable<TabItem, object> _styledSourceTabs = new();
    private bool _stylingWorkspace;
    private bool _adaptPrincipalWorkspace;
    private bool _changingWorkspacePreset;
    private bool _workspaceResizeQueued;
    private string? _appliedWorkspacePreset;
    private string? _presetArrangement;
    private Brush _dockPanelBrush = Brushes.Transparent, _dockTextBrush = Brushes.White;
    private Brush _youtubePanelBrush = Brushes.Transparent, _hymnPanelBrush = Brushes.Transparent;
    private Brush _panelBorderBrush = Brushes.Transparent, _selectedBrush = Brushes.Transparent;
    private FontFamily? _consoleFont;
    private ControlTemplate? _sourceIconTemplate, _sourceTabTemplate;
    private Brush DockCardBrush(string? id) => id switch
    { "youtube" => _youtubePanelBrush, "sources" => _hymnPanelBrush, _ => _dockPanelBrush };
    private double _dockPanelRadius = 8;
    private string DockLayoutPath => Path.Combine(_store.DirectoryPath, "paneles-v3.xml");

    private void InitializeDocking()
    {
        _dockPanelBrush = (Brush)FindResource("PanelBrush");
        _youtubePanelBrush = (Brush)FindResource("YouTubePanelBrush");
        _hymnPanelBrush = (Brush)FindResource("HymnPanelBrush");
        _dockTextBrush = (Brush)FindResource("TextBrush");
        _panelBorderBrush = (Brush)FindResource("PanelBorderBrush");
        _selectedBrush = (Brush)FindResource("SelectedBrush");
        _consoleFont = (FontFamily)FindResource("ConsoleFont");
        _sourceIconTemplate = (ControlTemplate)FindResource("WorkspaceSourceIconTemplate");
        _sourceTabTemplate = (ControlTemplate)FindResource("WorkspaceSourceTabTemplate");
        _dockPanelRadius = ((CornerRadius)FindResource("WorkspacePanelRadius")).TopLeft;
        var resources = WorkspaceDock.Resources;
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.ControlAccentBrushKey] = FindResource("AccentBrush");
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.ToolWindowCaptionActiveBackground] = _dockPanelBrush;
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.ToolWindowCaptionInactiveBackground] = _dockPanelBrush;
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.ToolWindowCaptionActiveText] = _dockTextBrush;
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.ToolWindowCaptionInactiveText] = _dockTextBrush;
        resources[AvalonDock.Themes.Arc.Themes.ResourceKeys.PanelBorderBrush] = Brushes.Transparent;
        foreach (var pane in WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>())
        {
            if (pane.Content is { } content)
            {
                _dockContents[pane.ContentId] = content;
                _dockContentSet.Add(content);
            }
            if (pane.Content is Border body)
            {
                if (pane.ContentId != "preview") body.CornerRadius = new CornerRadius(0, 0, _dockPanelRadius, _dockPanelRadius);
                // These cards paint an opaque background after the outer clip/effect.
                RenderOptions.SetClearTypeHint(body, ClearTypeHint.Enabled);
                TextOptions.SetTextFormattingMode(body, TextFormattingMode.Display);
                body.SnapsToDevicePixels = true;
            }
        }
        InitializePanelSizing();
        ApplyPaneMinimums();
        WorkspaceDock.LayoutUpdated += WorkspaceDockLayoutUpdated;
        Closed += (_, _) => WorkspaceDock.LayoutUpdated -= WorkspaceDockLayoutUpdated;
        _defaultDockLayout = WorkspaceLayouts.Create("principal").ToString();
        if (File.Exists(DockLayoutPath))
        {
            try { RestoreDockLayout(File.ReadAllText(DockLayoutPath)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException or ArgumentException)
            { ApplyPrincipalWorkspace(); SetStatus("Se restableció la distribución de paneles."); }
        }
        else ApplyPrincipalWorkspace();
        // The old paneles.xml remains untouched. Only an unmodified Principal
        // preset adapts to a smaller window; a saved custom workspace stays put.
        SizeChanged += WorkspaceWindowSizeChanged;
        UpdatePrincipalWorkspaceForWidth();
    }

    private void InitializeWorkspacePaneStyle()
    {
        // Resolve the Arc theme before the first measure. Keep its headers and
        // content templates while supplying the final host for every new pane.
        WorkspaceDock.ApplyTemplate();
        var style = new Style(typeof(LayoutAnchorablePaneControl), WorkspaceDock.AnchorablePaneControlStyle);
        style.Setters.Add(new Setter(Control.TemplateProperty, FindResource("WorkspaceAnchorablePaneTemplate")));
        WorkspaceDock.AnchorablePaneControlStyle = style;
    }

    private void WorkspaceDockLayoutUpdated(object? sender, EventArgs e)
    {
        if (_closing || _stylingWorkspace || !WorkspaceDock.IsLoaded || Dispatcher.HasShutdownStarted) return;
        _stylingWorkspace = true;
        try
        {
            ApplyPaneMinimums();
            RoundDockPanes(WorkspaceDock);
            foreach (var floating in WorkspaceDock.FloatingWindows) RoundDockPanes(floating);
        }
        finally { _stylingWorkspace = false; }
    }

    private void RoundDockPanes(DependencyObject root)
    {
        if (root is LayoutPanelControl group && IsMonitorPair(group.Model))
        {
            if (!_joinedMonitorCards.TryGetValue(group, out _))
            {
                _joinedMonitorCards.Add(group, new object());
                group.Margin = new Thickness(0); group.Background = _dockPanelBrush;
                group.SizeChanged += DockPaneOutlineChanged;
                DockPaneOutlineChanged(group, new RoutedEventArgs());
            }
        }
        else if (root is LayoutPanelControl former && _joinedMonitorCards.TryGetValue(former, out _))
        {
            _joinedMonitorCards.Remove(former); former.Margin = new Thickness(0);
            former.Background = Brushes.Transparent; former.Effect = null; former.Clip = null;
            former.SizeChanged -= DockPaneOutlineChanged;
        }
        if (root is LayoutAnchorablePaneControl pane)
        {
            if (!_roundedDockPanes.TryGetValue(pane, out _))
            {
                _roundedDockPanes.Add(pane, new object());
                // DockingManager supplies the final template before the first measure.
                // Replacing it here detaches a native items host during layout.
                pane.Margin = new Thickness(0);
                pane.Background = _dockPanelBrush;
                pane.BorderThickness = new Thickness(0);
                pane.SizeChanged += DockPaneOutlineChanged;
                DockPaneOutlineChanged(pane, new RoutedEventArgs());
            }
            var cardBrush = DockCardBrush((pane.Model as LayoutAnchorablePane)?.SelectedContent?.ContentId);
            if (pane.Model is LayoutAnchorablePane fixedPane && fixedPane.Children.Any(p => p.ContentId == "preview"))
            {
                if (!ReferenceEquals(pane.Background, Brushes.Transparent)) pane.Background = Brushes.Transparent;
                if (pane.Effect is not null) pane.Effect = null;
                if (pane.Clip is not null) pane.Clip = null;
                StyleWorkspaceTabs(pane); StyleDockCaption(pane); return;
            }
            if (!ReferenceEquals(pane.Background, cardBrush)) pane.Background = cardBrush;
            var joined = IsMonitorPair(pane.Model.Parent);
            if (pane.Effect is not null) pane.Effect = null;
            var shouldClip = !joined;
            if (shouldClip != (pane.Clip is not null)) DockPaneOutlineChanged(pane, new RoutedEventArgs());
            StyleWorkspaceTabs(pane);
            StyleDockCaption(pane);
            return;
        }
        // Stop at each pane: media lists and their recycled rows are not scanned.
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            RoundDockPanes(VisualTreeHelper.GetChild(root, index));
    }

    private void StyleDockCaption(DependencyObject root)
    {
        if (root is AnchorablePaneTitle title)
        {
            if (title.Model?.ContentId == "preview")
            {
                if (title.Visibility != Visibility.Collapsed) title.Visibility = Visibility.Collapsed;
                return;
            }
            if (!_styledDockTitles.TryGetValue(title, out _))
            {
                _styledDockTitles.Add(title, new object());
                title.FontSize = 14;
                if (_consoleFont is not null) title.FontFamily = _consoleFont;
                title.SnapsToDevicePixels = true;
                TextOptions.SetTextFormattingMode(title, TextFormattingMode.Display);
                title.FontWeight = FontWeights.SemiBold;
                title.Padding = new Thickness(14, 6, 14, 6);
                RenderOptions.SetClearTypeHint(title, ClearTypeHint.Enabled);
                title.Foreground = _dockTextBrush;
                title.BorderThickness = new Thickness(0);
                InitializePanelPlacementMenu(title);
            }
            var bg = DockCardBrush(title.Model?.ContentId);
            if (!ReferenceEquals(title.Background, bg)) title.Background = bg;
            var grouped = title.Model?.Parent is LayoutAnchorablePane { Children.Count: > 1 };
            var expectedTag = grouped ? "Grouped" : null;
            if (!Equals(title.Tag, expectedTag)) title.Tag = expectedTag;
            var expectedVis = grouped ? Visibility.Collapsed : Visibility.Visible;
            if (title.Visibility != expectedVis) title.Visibility = expectedVis;
            // Arc 5.0.1 hardcodes this margin rather than binding Padding.
            // Adjust the existing visual; retain its template and drag handlers.
            if (VisualTreeHelper.GetChildrenCount(title) > 0
                && VisualTreeHelper.GetChild(title, 0) is Border { Child: Grid header } captionFrame)
            {
                var expectedRadius = grouped
                    ? new CornerRadius(0) : new CornerRadius(_dockPanelRadius, _dockPanelRadius, 0, 0);
                if (captionFrame.CornerRadius != expectedRadius) captionFrame.CornerRadius = expectedRadius;
                if (header.Margin != title.Padding) header.Margin = title.Padding;
            }
            return;
        }
        if (root is LayoutAnchorableTabItem tab)
        {
            if (tab.Model?.ContentId is { } id)
            {
                for (var parent = VisualTreeHelper.GetParent(tab); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                    if (parent is TabItem container)
                    {
                        var color = GetPanelTabColor(id);
                        if (!ReferenceEquals(container.Resources["PanelTabSelectionBrush"], color))
                            container.Resources["PanelTabSelectionBrush"] = color;
                        if (tab.Tag is null)
                            tab.Tag = TryFindResource("SourceIcon_" + id) ?? FindResource("SourceIcon_default");
                        if (!Equals(container.ToolTip, tab.Model.Title))
                        {
                            container.ToolTip = tab.Model.Title;
                            AutomationProperties.SetName(container, tab.Model.Title);
                        }
                        break;
                    }
            }
            if (!_styledDockTabItems.TryGetValue(tab, out _))
            {
                _styledDockTabItems.Add(tab, new object());
                if (_sourceIconTemplate is not null && !ReferenceEquals(tab.Template, _sourceIconTemplate))
                    tab.Template = _sourceIconTemplate;
                // This is the label inside the native TabItem, not a card surface.
                tab.FontSize = 13;
                if (_consoleFont is not null) tab.FontFamily = _consoleFont;
                if (!BindingOperations.IsDataBound(tab, ForegroundProperty))
                    tab.SetBinding(ForegroundProperty, new Binding(nameof(Foreground))
                    { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), 1) });
                tab.Clip = null;
                tab.UseLayoutRounding = true;
                tab.SnapsToDevicePixels = true;
                TextOptions.SetTextFormattingMode(tab, TextFormattingMode.Display);
                RenderOptions.SetClearTypeHint(tab, ClearTypeHint.Enabled);
            }
            return;
        }
        if (_dockContentSet.Contains(root)) return;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            StyleDockCaption(VisualTreeHelper.GetChild(root, index));
    }

    private void DockPaneOutlineChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement pane || pane.ActualWidth <= 0 || pane.ActualHeight <= 0) return;
        if (pane is LayoutAnchorablePaneControl native && IsMonitorPair(native.Model.Parent))
        { pane.Clip = null; return; }
        var radius = _dockPanelRadius;
        pane.Clip = new RectangleGeometry(new Rect(0, 0, pane.ActualWidth, pane.ActualHeight), radius, radius);
    }

    private static bool IsMonitorPair(ILayoutElement? element) => element is LayoutPanel group
        && group.Children.Count is 2 or 3 && group.Children.All(child => child is LayoutAnchorablePane)
        && group.Descendents().OfType<LayoutAnchorable>().Select(p => p.ContentId).Where(id => id != "scenes").Order().SequenceEqual(new[] { "output", "preview" });

    private void StyleWorkspaceTabs(LayoutAnchorablePaneControl pane)
    {
        if (VisualTreeHelper.GetChildrenCount(pane) == 0 || VisualTreeHelper.GetChild(pane, 0) is not Grid grid) return;
        var tabHost = grid.Children.OfType<Border>().FirstOrDefault(b => b.Name == "TabStripHost");
        var tabs = (tabHost?.Child as AnchorablePaneTabPanel)
            ?? grid.Children.OfType<AnchorablePaneTabPanel>().FirstOrDefault();
        if (tabs is null || grid.RowDefinitions.Count != 2) return;
        var grouped = pane.Model is LayoutAnchorablePane { Children.Count: > 1 };
        if (tabHost is not null)
        {
            var hostBg = DockCardBrush((pane.Model as LayoutAnchorablePane)?.SelectedContent?.ContentId);
            if (!ReferenceEquals(tabHost.Background, hostBg)) tabHost.Background = hostBg;
            if (!ReferenceEquals(tabHost.BorderBrush, _panelBorderBrush)) tabHost.BorderBrush = _panelBorderBrush;
            var expectedBorder = grouped ? new Thickness(0, 0, 0, 1) : new Thickness(0);
            if (tabHost.BorderThickness != expectedBorder) tabHost.BorderThickness = expectedBorder;
            var expectedPadding = grouped ? new Thickness(8, 5, 36, 5) : new Thickness(0);
            if (tabHost.Padding != expectedPadding) tabHost.Padding = expectedPadding;
            var expectedHostVis = grouped ? Visibility.Visible : Visibility.Collapsed;
            if (tabHost.Visibility != expectedHostVis) tabHost.Visibility = expectedHostVis;
        }
        var menuButton = grid.Children.OfType<Button>().FirstOrDefault(button => button.Name == "WorkspacePanelMenu");
        if (menuButton is null)
        {
            var menuIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 1,3 L 13,3 M 1,7.5 L 13,7.5 M 1,12 L 13,12"),
                Width = 11, Height = 9, Stretch = Stretch.Uniform,
                Stroke = _dockTextBrush, StrokeThickness = 1.2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            menuButton = new Button
            {
                Name = "WorkspacePanelMenu", Content = menuIcon,
                Width = 24, Height = 24, MinWidth = 24, MinHeight = 24, Padding = new Thickness(5),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 9, 8, 0), Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Foreground = _dockTextBrush, Opacity = 0.38,
                ToolTip = "Opciones del panel", Tag = pane
            };
            menuButton.MouseEnter += (_, _) => menuButton.Opacity = 0.92;
            menuButton.MouseLeave += (_, _) => menuButton.Opacity = 0.38;
            AutomationProperties.SetName(menuButton, "Opciones del panel");
            menuButton.Click += PanelMenuClick;
            grid.Children.Add(menuButton);
        }
        Grid.SetRow(menuButton, 0);
        Panel.SetZIndex(menuButton, 2);
        var expectedBtnVis = grouped ? Visibility.Visible : Visibility.Collapsed;
        if (menuButton.Visibility != expectedBtnVis) menuButton.Visibility = expectedBtnVis;
        foreach (var tab in tabs.Children.OfType<TabItem>())
        {
            if (_styledSourceTabs.TryGetValue(tab, out _)) continue;
            _styledSourceTabs.Add(tab, new object());
            tab.FontSize = 13; tab.MinHeight = 34; tab.Padding = new Thickness(7, 5, 7, 5);
            if (_sourceTabTemplate is not null && !ReferenceEquals(tab.Template, _sourceTabTemplate))
                tab.Template = _sourceTabTemplate;
            tab.ClearValue(ForegroundProperty);
            tab.Background = Brushes.Transparent;
            tab.Clip = null;
            tab.UseLayoutRounding = true;
            tab.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(tab, TextFormattingMode.Display);
            RenderOptions.SetClearTypeHint(tab, ClearTypeHint.Enabled);
            if (!tab.Resources.Contains(SystemColors.HighlightBrushKey))
            {
                tab.Resources[SystemColors.HighlightBrushKey] = _selectedBrush;
                tab.Resources[SystemColors.HighlightTextBrushKey] = _dockTextBrush;
            }
        }
    }

    private string SerializeDockLayout()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        new XmlLayoutSerializer(WorkspaceDock).Serialize(writer);
        var xml = writer.ToString();
        if (!_adaptPrincipalWorkspace) return xml;
        var document = XDocument.Parse(xml);
        if (_presetArrangement == WorkspaceLayouts.Arrangement(document))
            document.Root!.SetAttributeValue("WorkspacePreset", _appliedWorkspacePreset == "compacta" ? "principal-compacta" : "principal");
        return document.ToString();
    }

    private void RestoreDockLayout(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 1000000 });
        var document = XDocument.Load(reader);
        if (_dockContents.ContainsKey("media")) DockLayoutMigration.AddMediaTab(document);
        if (new[] { "bible", "text", "youtube" }.All(_dockContents.ContainsKey)) WorkspaceLayouts.ExpandLegacySources(document);
        WorkspaceLayouts.RemoveRetiredSequence(document);
        WorkspaceLayouts.AddScenesPanel(document);
        WorkspaceLayouts.MergeMonitors(document);
        WorkspaceLayouts.AddVideoLists(document);
        WorkspaceLayouts.AddPowerPoint(document);
        WorkspaceLayouts.AddOfrenda30(document);
        var ids = document.Descendants().Attributes("ContentId").Select(a => a.Value).ToArray();
        if (document.Root?.Name != "LayoutRoot" || ids.Length != _dockContents.Count || !ids.Order().SequenceEqual(_dockContents.Keys.Order())
            || document.Descendants().Any(e => e.Attribute("ContentId") is not null && e.Name != "LayoutAnchorable"))
            throw new InvalidOperationException("La distribución no contiene todos los paneles.");
        var preferredPreset = (string?)document.Root.Attribute("WorkspacePreset");
        document.Root.Attribute("WorkspacePreset")?.Remove();
        // AvalonDock builds its grid minimums when panes are created. Normalize
        // saved widths and heights before deserialization, including old groups.
        foreach (var group in document.Descendants().Where(e => e.Name.LocalName is "RootPanel" or "LayoutPanel" or "LayoutAnchorablePaneGroup"))
        {
            group.Attribute("DockMinWidth")?.Remove();
            group.Attribute("DockMinHeight")?.Remove();
        }
        foreach (var pane in document.Descendants("LayoutAnchorablePane"))
        {
            pane.SetAttributeValue("DockMinWidth", pane.Elements("LayoutAnchorable")
                .Select(content => WorkspaceLayouts.MinimumWidth((string?)content.Attribute("ContentId")))
                .DefaultIfEmpty(180d).Max());
            pane.SetAttributeValue("DockMinHeight", pane.Elements("LayoutAnchorable")
                .Select(content => PaneMinimumHeight((string?)content.Attribute("ContentId")))
                .DefaultIfEmpty(160d).Max());
        }
        // Correct saved geometry before the serializer creates any floating HWNDs.
        foreach (var element in document.Descendants().Where(e => e.Attribute("FloatingLeft") is not null))
        {
            double Number(string key, double fallback) => double.TryParse(element.Attribute(key)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : fallback;
            void Put(string key, double value) => element.SetAttributeValue(key, value.ToString(CultureInfo.InvariantCulture));
            Put("FloatingWidth", Math.Clamp(Number("FloatingWidth", 600), 240, 4000));
            Put("FloatingHeight", Math.Clamp(Number("FloatingHeight", 450), 180, 2400));
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var title = new Rect(Number("FloatingLeft", -100000), Number("FloatingTop", -100000), Number("FloatingWidth", 600), 30);
            if (!screen.IntersectsWith(title)) { Put("FloatingLeft", Left + 40); Put("FloatingTop", Top + 40); }
        }
        var serializer = new XmlLayoutSerializer(WorkspaceDock);
        serializer.LayoutSerializationCallback += (_, args) =>
        {
            if (_dockContents.TryGetValue(args.Model.ContentId, out var content)) args.Content = content;
            else args.Cancel = true;
        };
        LiveMonitor.SetNativeSource(IntPtr.Zero);
        serializer.Deserialize(new StringReader(document.ToString()));
        RoutePowerPointOutput();
        _adaptPrincipalWorkspace = false;
        _appliedWorkspacePreset = null;
        _presetArrangement = null;
        ApplyPaneMinimums();
        foreach (var pane in WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>())
        {
            pane.Title = WorkspaceLayouts.Title(pane.ContentId);
            pane.CanFloat = pane.ContentId != "preview";
            pane.CanClose = false; pane.CanHide = pane.ContentId != "preview"; pane.CanAutoHide = false; pane.CanDockAsTabbedDocument = false;
            if (pane.IsAutoHidden) pane.ToggleAutoHide();
        }
        WorkspaceDock.UpdateLayout(); LiveMonitor.Refresh();
        if (preferredPreset is "principal" or "principal-compacta")
            RememberPrincipalWorkspace(preferredPreset == "principal-compacta" ? "compacta" : "principal");
    }

    private bool SaveDockLayout()
    {
        try
        {
            var path = DockLayoutPath;
            File.WriteAllText(path + ".tmp", SerializeDockLayout());
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        { SetStatus("No se pudo guardar la distribución de paneles. " + error.Message, true); return false; }
    }
    private void ApplyPaneMinimums()
    {
        // Pane containers can inherit the library's old minimum when tabs are moved.
        // Derive it from their current contents, including restored user layouts.
        foreach (var pane in WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorablePane>())
        {
            if (pane.Children.Count == 0) continue;
            var width = pane.Children.Max(p => WorkspaceLayouts.MinimumWidth(p.ContentId));
            // At the supported compact height, keep both dock rows in the window.
            // Secondary output controls scroll while its picture keeps its own row.
            var height = pane.Children.Max(p => PaneMinimumHeight(p.ContentId));
            if (pane.DockMinWidth != width) pane.DockMinWidth = width;
            if (pane.DockMinHeight != height) pane.DockMinHeight = height;
        }
    }
    private static double PaneMinimumHeight(string? id) => WorkspaceLayouts.MinimumHeight(id);
    private void SaveDockLayoutClick(object sender, RoutedEventArgs e)
    { if (SaveDockLayout()) SetStatus("Distribución guardada."); }
    private void RestoreLegacyWorkspaceClick(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(_store.DirectoryPath, "paneles-v2.xml");
        if (!File.Exists(path)) path = Path.Combine(_store.DirectoryPath, "paneles.xml");
        if (!File.Exists(path)) { SetStatus("No hay una distribución anterior guardada."); return; }
        try
        {
            RestoreDockLayout(File.ReadAllText(path));
            if (SaveDockLayout()) SetStatus("Distribución anterior recuperada.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException or ArgumentException)
        { SetStatus("No se pudo recuperar la distribución anterior. " + error.Message, true); }
    }
    private void ResetDockLayoutClick(object sender, RoutedEventArgs e)
    { ApplyPrincipalWorkspace(); if (SaveDockLayout()) SetStatus("Distribución principal restablecida."); }
    private void WorkspacePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string preset } || preset is not ("principal" or "compacta" or "proyeccion")) return;
        if (preset == "principal") ApplyPrincipalWorkspace(); else ApplyWorkspacePreset(preset);
        if (SaveDockLayout()) SetStatus("Distribución " + preset + " aplicada.");
    }

    private double WorkspaceWindowWidth => ActualWidth > 0 ? ActualWidth : Width;

    private void ApplyPrincipalWorkspace() => ApplyWorkspacePreset(
        WorkspaceWindowWidth >= WorkspaceLayouts.PrincipalWindowWidth ? "principal" : "compacta", adaptPrincipal: true);

    private void ApplyWorkspacePreset(string preset, bool adaptPrincipal = false)
    {
        _changingWorkspacePreset = true;
        try
        {
            RestoreDockLayout(preset == "principal" ? _defaultDockLayout : WorkspaceLayouts.Create(preset).ToString());
            _appliedWorkspacePreset = preset;
            if (adaptPrincipal) RememberPrincipalWorkspace(preset);
        }
        finally { _changingWorkspacePreset = false; }
    }

    private void RememberPrincipalWorkspace(string preset)
    {
        _appliedWorkspacePreset = preset;
        _adaptPrincipalWorkspace = true;
        _presetArrangement = WorkspaceLayouts.Arrangement(XDocument.Parse(SerializeDockLayout()));
    }

    private void WorkspaceWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || !_adaptPrincipalWorkspace || _changingWorkspacePreset || _workspaceResizeQueued) return;
        _workspaceResizeQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            _workspaceResizeQueued = false;
            if (!_closing) UpdatePrincipalWorkspaceForWidth();
        });
    }

    private void UpdatePrincipalWorkspaceForWidth()
    {
        if (!_adaptPrincipalWorkspace || _changingWorkspacePreset) return;
        if (_presetArrangement != WorkspaceLayouts.Arrangement(XDocument.Parse(SerializeDockLayout())))
        {
            _adaptPrincipalWorkspace = false;
            return;
        }
        var preset = WorkspaceWindowWidth >= WorkspaceLayouts.PrincipalWindowWidth ? "principal" : "compacta";
        if (preset != _appliedWorkspacePreset)
        {
            var activeId = _dockContents.FirstOrDefault(item => ReferenceEquals(item.Value, WorkspaceDock.ActiveContent)).Key;
            ApplyWorkspacePreset(preset, adaptPrincipal: true);
            if (activeId is not null && WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().FirstOrDefault(p => p.ContentId == activeId) is { } active)
            { active.IsSelected = true; active.IsActive = true; }
        }
    }
    private void ShowWorkspacePanelClick(object sender, RoutedEventArgs e)
    { if (sender is MenuItem { Tag: string id } item) SetWorkspacePanelVisible(id, item.IsChecked); }

    private void WorkspacePanelsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        var items = menu.Items.OfType<MenuItem>()
            .SelectMany(item => item.HasItems ? item.Items.OfType<MenuItem>() : [item])
            .Where(item => item.Tag is string id && _dockContents.ContainsKey(id));
        foreach (var item in items)
        {
            var pane = WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().FirstOrDefault(p => p.ContentId == (string)item.Tag);
            item.IsChecked = pane is not null && !pane.IsHidden;
        }
    }

    private bool SetWorkspacePanelVisible(string id, bool visible)
    {
        if (id is "preview" or "output") return false;
        var pane = WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().FirstOrDefault(p => p.ContentId == id);
        if (pane is null) return false;
        _adaptPrincipalWorkspace = false;
        if (visible) { pane.Show(); pane.IsSelected = true; pane.IsActive = true; }
        else if (!pane.IsHidden) pane.Hide();
        WorkspaceDock.UpdateLayout(); LiveMonitor.Refresh();
        return SaveDockLayout();
    }

    private void ShowAllWorkspacePanelsClick(object sender, RoutedEventArgs e)
    {
        _adaptPrincipalWorkspace = false;
        foreach (var pane in WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().Where(p => p.IsHidden).ToArray()) pane.Show();
        WorkspaceDock.UpdateLayout(); LiveMonitor.Refresh(); SaveDockLayout();
    }
    private void ActivateWorkspacePanel(string id)
    {
        var pane = WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().FirstOrDefault(p => p.ContentId == id);
        if (pane is null) return;
        var hidden = pane.IsHidden;
        pane.Show(); pane.IsActive = true; pane.IsSelected = true;
        if (hidden) { _adaptPrincipalWorkspace = false; SaveDockLayout(); }
        var floating = WorkspaceDock.FloatingWindows.FirstOrDefault(w => w.Model.Descendents().Contains(pane));
        if (floating is not null) floating.Activate(); else Activate();
    }
}
