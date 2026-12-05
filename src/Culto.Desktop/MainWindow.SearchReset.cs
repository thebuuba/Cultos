using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private readonly Dictionary<TextBox, DispatcherTimer> _searchResetTimers = [];
    private bool _mediaSearchResetDeferred;

    private void CancelSearchReset(TextBox search)
    {
        if (_searchResetTimers.Remove(search, out var timer)) timer.Stop();
        if (ReferenceEquals(search, MediaSearch)) _mediaSearchResetDeferred = false;
    }

    private void KeepMediaSearchChanged(object sender, RoutedEventArgs e)
    {
        if (KeepMediaSearchCheck.IsChecked == true)
        {
            if (_searchResetTimers.Remove(MediaSearch, out var timer))
            {
                timer.Stop();
                _mediaSearchResetDeferred = true;
            }
            return;
        }
        if (_mediaSearchResetDeferred)
        {
            _mediaSearchResetDeferred = false;
            if (IsLoaded && !string.IsNullOrEmpty(MediaSearch.Text)) MediaSearch.Clear();
        }
    }

    private void SchedulePlayedSearchReset(Cue cue)
    {
        TextBox? search = ReferenceEquals(LibraryList.SelectedItem, cue) ? LibrarySearch
            : ReferenceEquals(MediaList.SelectedItem, cue) ? MediaSearch : null;
        if (search is null || string.IsNullOrWhiteSpace(search.Text)) return;
        if (ReferenceEquals(search, MediaSearch) && KeepMediaSearchCheck.IsChecked == true)
        {
            CancelSearchReset(search);
            _mediaSearchResetDeferred = true;
            return;
        }
        CancelSearchReset(search);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) =>
        {
            CancelSearchReset(search);
            if (IsLoaded) search.Clear();
        };
        _searchResetTimers.Add(search, timer);
        timer.Start();
    }
}
