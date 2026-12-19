using System.Windows;
using System.Windows.Controls;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using Culto.Desktop;

internal static partial class Program
{
    private static void RunPaneStartupTests(MainWindow window)
    {
        var dock = (DockingManager)window.FindName("WorkspaceDock");
        Test("New panes have their final tab template before the first layout", () =>
        {
            var model = new LayoutAnchorablePane();
            model.Children.Add(new LayoutAnchorable { Title = "Prueba", Content = new Border() });
            var pane = (LayoutAnchorablePaneControl)Call(dock, "CreateUIElementForModel", model)!;
            Check(ReferenceEquals(pane.Template, window.FindResource("WorkspaceAnchorablePaneTemplate")),
                "Pane starts with the native template and replaces its item host during layout");
            pane.ApplyTemplate();
            pane.Measure(new Size(600, 200));
            var tabs = Descendants(pane).OfType<WrappingAnchorableTabPanel>().Single();
            Check(ItemsControl.GetItemsOwner(tabs) == pane && tabs.Children.Count == 1,
                "Initial tab template lost its items owner or source tab");
        });
        Test("Saved panels survive repeated layout restoration", () =>
        {
            var saved = (string)Call(window, "SerializeDockLayout")!;
            for (var pass = 0; pass < 4; pass++)
            {
                Call(window, "RestoreDockLayout", saved);
                window.UpdateLayout();
                PumpFor(100);
                foreach (var pane in Descendants(dock).OfType<LayoutAnchorablePaneControl>())
                    Check(ReferenceEquals(pane.Template, window.FindResource("WorkspaceAnchorablePaneTemplate")),
                        "Restored pane did not retain its workspace template");
            }
        });
    }
}
