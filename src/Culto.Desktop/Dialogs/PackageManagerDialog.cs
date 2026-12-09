using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;
using Microsoft.Win32;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

/// <summary>
/// Manages user-installed packages (.cultopack: HTML animated logos, Video Stingers, Luma masks,
/// transition presets, and native WPF extensions) plus one-click .cultobackup export/restore.
/// </summary>
public sealed class PackageManagerDialog : Window
{
    private readonly ListBox _list = new()
    {
        Name = "InstalledPackagesList",
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0)
    };
    private readonly TextBlock _statusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _removeButton;
    private readonly Button _restoreHiddenButton;
    private readonly Action<TransitionPreset>? _onTransitionPresetImported;
    private readonly Action<string>? _onPackageRemoved;

    public bool Changed { get; private set; }

    public PackageManagerDialog(
        Action<TransitionPreset>? onTransitionPresetImported = null,
        Action<string>? onPackageRemoved = null)
    {
        _onTransitionPresetImported = onTransitionPresetImported;
        _onPackageRemoved = onPackageRemoved;

        Style = (Style)Application.Current.FindResource(typeof(Window));
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/CultoStudio;component/Dialogs/TransitionEditorTheme.xaml", UriKind.Relative)
        });
        Title = "Paquetes de logos y transiciones";
        Width = Math.Min(760, SystemParameters.WorkArea.Width - 48);
        Height = Math.Min(580, SystemParameters.WorkArea.Height - 48);
        MinWidth = 600;
        MinHeight = 440;
        Background = CanvasBg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        // Studio Header
        var header = new StackPanel { Margin = new Thickness(22, 14, 22, 14) };
        header.Children.Add(new TextBlock
        {
            Text = "Paquetes personalizados (.cultopack)",
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextInk
        });
        header.Children.Add(new TextBlock
        {
            Text = "Se guardan en tu PC (no se borran al actualizar CultoPro). Importa o elimina logos animados HTML, videos Stinger, máscaras Luma o extensiones, y crea respaldos.",
            FontSize = 12,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        var headerFrame = new Border
        {
            Background = PanelBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = header
        };
        root.Children.Add(headerFrame);

        // Body
        var body = new Grid { Margin = new Thickness(22, 16, 22, 12) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var importBtn = MakeButton("+ Importar paquete…", "ImportPackageButton", ImportPackageClick, primary: true);
        var starterBtn = MakeButton("Plantilla HTML de ejemplo", "CreateStarterWebPackButton", CreateStarterPackClick);
        _removeButton = MakeButton("Eliminar", "RemovePackageButton", RemoveSelectedClick);
        _removeButton.Background = Brush("#4A2028");
        _removeButton.Foreground = Brush("#FCA5A5");
        var reloadBtn = MakeButton("Recargar", "ReloadPackagesButton", () =>
        {
            CultoPackageManager.Instance.ReloadAll();
            RefreshList();
            Changed = true;
            SetStatus("Paquetes recargados.");
        });
        var openFolderBtn = MakeButton("Abrir carpeta", "OpenPackagesFolderButton", OpenFolderClick);
        _restoreHiddenButton = MakeButton("Restaurar ocultos", "RestoreAllHiddenButton", RestoreHiddenClick);
        _restoreHiddenButton.Visibility = Visibility.Collapsed;

        actions.Children.Add(importBtn);
        actions.Children.Add(starterBtn);
        actions.Children.Add(_removeButton);
        actions.Children.Add(reloadBtn);
        actions.Children.Add(openFolderBtn);
        actions.Children.Add(_restoreHiddenButton);
        body.Children.Add(actions);

        _list.SelectionChanged += (_, _) => UpdateSelectionButtons();
        var listCard = new Border
        {
            Background = PanelBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Child = _list
        };
        Grid.SetRow(listCard, 1);
        body.Children.Add(listCard);

        _statusText.Foreground = Muted;
        _statusText.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(_statusText, 2);
        body.Children.Add(_statusText);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Footer
        var footer = new DockPanel { Margin = new Thickness(22, 12, 22, 12) };
        var backupGroup = new StackPanel { Orientation = Orientation.Horizontal };
        backupGroup.Children.Add(MakeButton("Exportar respaldo (.cultobackup)…", "ExportPackagesBackupButton", ExportBackupClick));
        backupGroup.Children.Add(MakeButton("Restaurar respaldo…", "RestorePackagesBackupButton", RestoreBackupClick));
        DockPanel.SetDock(backupGroup, Dock.Left);
        footer.Children.Add(backupGroup);

        var closeBtn = MakeButton("Cerrar", "ClosePackageManagerButton", () => DialogResult = true, primary: true);
        closeBtn.Margin = new Thickness(0);
        DockPanel.SetDock(closeBtn, Dock.Right);
        footer.Children.Add(closeBtn);

        var footerFrame = new Border
        {
            Background = PanelBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = footer
        };
        Grid.SetRow(footerFrame, 2);
        root.Children.Add(footerFrame);

        Content = root;
        RefreshList();
    }

    private static Button MakeButton(string text, string name, Action onClick, bool primary = false)
    {
        var btn = new Button
        {
            Name = name,
            Content = text,
            Margin = new Thickness(0, 0, 8, 6),
            Padding = new Thickness(12, 6, 12, 6)
        };
        btn.SetResourceReference(StyleProperty, "EditorButton");
        if (primary)
        {
            btn.Background = Primary;
            btn.Foreground = Brushes.White;
            btn.FontWeight = FontWeights.SemiBold;
        }
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void RefreshList()
    {
        var items = CultoPackageManager.Instance.InstalledPackages;
        _list.Items.Clear();

        int hiddenTotal = CultoPackageManager.Instance.HiddenLogoStyleCount + CultoPackageManager.Instance.HiddenTransitionKindCount;
        _restoreHiddenButton.Visibility = hiddenTotal > 0 ? Visibility.Visible : Visibility.Collapsed;
        _restoreHiddenButton.Content = $"Restaurar estilos/efectos ocultos ({hiddenTotal})";

        if (items.Count == 0)
        {
            _list.Items.Add(new TextBlock
            {
                Text = "Todavía no hay paquetes instalados en esta PC. Pulsa «+ Importar paquete…» o «Plantilla HTML de ejemplo».",
                Foreground = Muted,
                Margin = new Thickness(12),
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var pkg in items)
            {
                var currentPkg = pkg;
                var row = new Border
                {
                    Background = InputBg,
                    BorderBrush = LineBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 6),
                    Tag = currentPkg
                };

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var stack = new StackPanel();
                var titleRow = new DockPanel();
                var badge = new Border
                {
                    Background = RaisedBg,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = $"{CultoPackageKind.DisplayLabel(currentPkg.Kind)} · v{currentPkg.Version}",
                        FontSize = 11,
                        Foreground = PrimaryText
                    }
                };
                DockPanel.SetDock(badge, Dock.Right);
                titleRow.Children.Add(badge);
                titleRow.Children.Add(new TextBlock
                {
                    Text = currentPkg.Name,
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = TextInk
                });
                stack.Children.Add(titleRow);

                var meta = string.IsNullOrWhiteSpace(currentPkg.Author)
                    ? currentPkg.Description
                    : string.IsNullOrWhiteSpace(currentPkg.Description)
                        ? $"Autor: {currentPkg.Author}"
                        : $"{currentPkg.Description} · Autor: {currentPkg.Author}";
                if (!string.IsNullOrWhiteSpace(meta))
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = meta,
                        FontSize = 11.5,
                        Foreground = Muted,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                }
                rowGrid.Children.Add(stack);

                if (!currentPkg.IsBuiltInOrAppBundled)
                {
                    var inlineDelete = new Button
                    {
                        Name = "DeletePackage_" + SanitizeName(currentPkg.Id),
                        Content = "Eliminar",
                        Height = 30,
                        MinHeight = 30,
                        Padding = new Thickness(10, 0, 10, 0),
                        Margin = new Thickness(12, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = Brush("#4A2028"),
                        BorderBrush = Brush("#5E2D36"),
                        BorderThickness = new Thickness(1),
                        Foreground = Brush("#FCA5A5"),
                        ToolTip = $"Eliminar paquete «{currentPkg.Name}»"
                    };
                    inlineDelete.SetResourceReference(StyleProperty, "EditorButton");
                    inlineDelete.Background = Brush("#4A2028");
                    inlineDelete.BorderBrush = Brush("#5E2D36");
                    inlineDelete.BorderThickness = new Thickness(1);
                    inlineDelete.Foreground = Brush("#FCA5A5");
                    inlineDelete.Click += (_, _) => RemovePackage(currentPkg);
                    Grid.SetColumn(inlineDelete, 1);
                    rowGrid.Children.Add(inlineDelete);
                }

                row.Child = rowGrid;
                _list.Items.Add(row);
            }
        }
        UpdateSelectionButtons();
        var warnings = CultoPackageManager.Instance.LoadWarnings;
        if (warnings.Count > 0)
            SetStatus("Avisos al cargar: " + string.Join(" | ", warnings));
        else
            SetStatus($"Carpeta local: {CultoPackageManager.Instance.PackagesRootDirectory}");
    }

    private static string SanitizeName(string raw)
    {
        var chars = raw.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
        return new string(chars);
    }

    private InstalledPackageInfo? SelectedPackage => (_list.SelectedItem as Border)?.Tag as InstalledPackageInfo;

    private void UpdateSelectionButtons()
    {
        var sel = SelectedPackage;
        bool canRemove = sel is not null && !sel.IsBuiltInOrAppBundled;
        _removeButton.IsEnabled = canRemove;
        _removeButton.Background = canRemove ? Brush("#4A2028") : RaisedBg;
        _removeButton.Foreground = canRemove ? Brush("#FCA5A5") : Muted;
    }

    private void ImportPackageClick()
    {
        var picker = new OpenFileDialog
        {
            Title = "Importar paquete de CultoPro",
            Filter = "Paquetes CultoPro (*.cultopack;*.zip;*.dll)|*.cultopack;*.zip;*.dll|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var result = CultoPackageManager.Instance.ImportPackage(picker.FileName);
            if (result.GeneratedTransitionPreset is { } preset)
                _onTransitionPresetImported?.Invoke(preset);
            Changed = true;
            RefreshList();
            SetStatus($"Paquete instalado: «{result.Package.Name}».");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo importar el paquete:\n" + ex.Message, "Paquetes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CreateStarterPackClick()
    {
        try
        {
            var dir = CreateStarterHtmlLogoPackage(CultoPackageManager.Instance.LogosDirectory);
            CultoPackageManager.Instance.ReloadAll();
            Changed = true;
            RefreshList();
            SetStatus($"Plantilla HTML creada en: {dir}. Ya puedes probarla en Logo → Logo animado.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo crear la plantilla:\n" + ex.Message, "Paquetes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemoveSelectedClick()
    {
        var sel = SelectedPackage;
        if (sel is null || sel.IsBuiltInOrAppBundled) return;
        RemovePackage(sel);
    }

    private void RemovePackage(InstalledPackageInfo sel)
    {
        if (sel.IsBuiltInOrAppBundled) return;
        if (MessageBox.Show(this, $"¿Eliminar el paquete «{sel.Name}» de esta PC?", "Eliminar paquete",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            CultoPackageManager.Instance.RemovePackage(sel.Id);
            _onPackageRemoved?.Invoke(sel.Id);
            Changed = true;
            RefreshList();
            SetStatus($"Paquete «{sel.Name}» eliminado.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo eliminar el paquete:\n" + ex.Message, "Paquetes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RestoreHiddenClick()
    {
        int logoCount = CultoPackageManager.Instance.UnhideAllLogoStyles();
        int transitionCount = CultoPackageManager.Instance.UnhideAllTransitionKinds();
        Changed = true;
        RefreshList();
        SetStatus($"Se restauraron {logoCount + transitionCount} elemento(s) oculto(s).");
    }

    private void ExportBackupClick()
    {
        var picker = new SaveFileDialog
        {
            Title = "Exportar respaldo completo de paquetes",
            Filter = "Respaldo CultoPro (*.cultobackup)|*.cultobackup|ZIP (*.zip)|*.zip",
            FileName = $"CultoPro-Paquetes-{DateTime.Now:yyyy-MM-dd}.cultobackup"
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            CultoPackageManager.Instance.ExportBackup(picker.FileName);
            SetStatus($"Respaldo guardado en: {picker.FileName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo crear el respaldo:\n" + ex.Message, "Respaldo", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RestoreBackupClick()
    {
        var picker = new OpenFileDialog
        {
            Title = "Restaurar respaldo de paquetes",
            Filter = "Respaldo CultoPro (*.cultobackup;*.zip)|*.cultobackup;*.zip",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            int files = CultoPackageManager.Instance.RestoreBackup(picker.FileName);
            Changed = true;
            RefreshList();
            SetStatus($"Respaldo restaurado ({files} archivo(s) recuperados).");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo restaurar el respaldo:\n" + ex.Message, "Respaldo", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenFolderClick()
    {
        try
        {
            CultoPackageManager.Instance.EnsureDirectories();
            Process.Start(new ProcessStartInfo
            {
                FileName = CultoPackageManager.Instance.PackagesRootDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            SetStatus("No se pudo abrir la carpeta: " + ex.Message);
        }
    }

    private void SetStatus(string text) => _statusText.Text = text;

    public static string CreateStarterHtmlLogoPackage(string logosDirectory)
    {
        var dir = Path.Combine(logosDirectory, "mi-logo-html");
        Directory.CreateDirectory(dir);
        var manifest = new CultoPackageManifest
        {
            Id = "mi-logo-html",
            Name = "Mi Logo HTML (Plantilla)",
            Kind = CultoPackageKind.LogoWeb,
            Version = "1.0.0",
            Author = "Plantilla CultoPro",
            Description = "Ejemplo editable en HTML/CSS/JS con fondo transparente, entrada sobre la escena viva y salida suave.",
            Catalog = "Primary",
            Entry = "index.html",
            TransitionLabel = "Mi Logo HTML",
            SupportsChurchText = true,
            SupportsCustomSymbol = true,
            DefaultEntranceMilliseconds = 2400,
            DefaultExitMilliseconds = 1100,
            OutgoingFadeStart = 0.28,
            OutgoingFadeEnd = 0.56,
            IncomingRevealStart = 0.16,
            IncomingRevealEnd = 0.58,
            Themes =
            [
                new() { Id = "royal", Label = "Azul Real" },
                new() { Id = "gold", Label = "Ámbar Dorado" },
                new() { Id = "emerald", Label = "Esmeralda" }
            ]
        };
        File.WriteAllText(
            Path.Combine(dir, CultoPackageArchive.ManifestFileName),
            System.Text.Json.JsonSerializer.Serialize(manifest, CultoPackageArchive.JsonOptions));

        const string html = """
<!doctype html>
<html lang="es">
<head>
<meta charset="utf-8" />
<title>Mi Logo HTML - CultoPro</title>
<style>
  html, body {
    margin: 0; width: 100%; height: 100%; overflow: hidden;
    background: transparent; font-family: 'Segoe UI', system-ui, sans-serif;
  }
  #bg {
    position: fixed; inset: 0; opacity: 0;
    background: radial-gradient(circle at 50% 42%, #1d4e89 0%, #091326 68%, #040812 100%);
    transition: background 0.3s ease;
  }
  #stage {
    position: fixed; inset: 0; display: flex; flex-direction: column;
    align-items: center; justify-content: center; gap: 28px;
  }
  #emblem {
    width: 240px; height: 240px; object-fit: contain;
    filter: drop-shadow(0 18px 42px rgba(0,0,0,0.45));
  }
  #fallbackMark {
    width: 170px; height: 170px; border-radius: 36px;
    border: 4px solid rgba(255,255,255,0.88);
    display: flex; align-items: center; justify-content: center;
    font-size: 64px; font-weight: 700; color: #fff;
    box-shadow: 0 20px 60px rgba(0,0,0,0.45), inset 0 0 34px rgba(255,255,255,0.18);
  }
  #church {
    color: #fff; font-size: 68px; font-weight: 600; letter-spacing: 0.02em;
    text-shadow: 0 6px 24px rgba(0,0,0,0.48); text-align: center; max-width: 82vw;
  }
</style>
</head>
<body>
  <div id="bg"></div>
  <div id="stage">
    <img id="emblem" style="display:none" alt="" />
    <div id="fallbackMark">✦</div>
    <div id="church"></div>
  </div>
<script>
  const bg = document.getElementById('bg');
  const stage = document.getElementById('stage');
  const emblem = document.getElementById('emblem');
  const fallback = document.getElementById('fallbackMark');
  const church = document.getElementById('church');

  const themes = {
    royal:   'radial-gradient(circle at 50% 42%, #1d4e89 0%, #091326 68%, #040812 100%)',
    gold:    'radial-gradient(circle at 50% 42%, #7a541d 0%, #24180b 68%, #0f0904 100%)',
    emerald: 'radial-gradient(circle at 50% 42%, #155e4c 0%, #07221d 68%, #03100d 100%)'
  };

  function smooth(a, b, x) {
    const t = Math.max(0, Math.min(1, (x - a) / Math.max(1e-5, b - a)));
    return t * t * (3 - 2 * t);
  }

  window.CultoLogo = {
    configure(cfg) {
      bg.style.background = themes[cfg.theme] || themes.royal;
      if (cfg.customLogoUrl) {
        emblem.src = cfg.customLogoUrl;
        emblem.style.display = 'block';
        fallback.style.display = 'none';
      } else {
        emblem.style.display = 'none';
        fallback.style.display = 'flex';
      }
      church.textContent = cfg.showText ? (cfg.churchName || '') : '';
      church.style.display = (cfg.showText && cfg.churchName) ? 'block' : 'none';
    },
    onEnter(p) {
      const fg = smooth(0.05, 0.55, p);
      bg.style.opacity = smooth(0.28, 0.58, p);
      stage.style.opacity = fg;
      stage.style.transform = `translateY(${(1 - fg) * 34}px) scale(${0.92 + fg * 0.08})`;
    },
    onTick(sec) {
      bg.style.opacity = 1;
      stage.style.opacity = 1;
      stage.style.transform = `translateY(${Math.sin(sec * 1.2) * 5}px) scale(1)`;
    },
    onExit(e) {
      bg.style.opacity = 1 - smooth(0.14, 0.56, e);
      const fgOut = 1 - smooth(0.38, 0.94, e);
      stage.style.opacity = fgOut;
      stage.style.transform = `translateY(${-(1 - fgOut) * 28}px) scale(${0.94 + fgOut * 0.06})`;
    }
  };
</script>
</body>
</html>
""";
        File.WriteAllText(Path.Combine(dir, "index.html"), html);
        return dir;
    }
}
