using Culto.Core;
using Culto.Remote;
using Culto.Desktop.Services;
using System.Globalization;

namespace Culto.Desktop;

public partial class MainWindow
{
    private readonly Dictionary<Guid, Cue> _remoteCatalog = [];
    private string[] _remoteVideoPaths = [];
    private Task<Cue[]>? _remoteVideoScan;
    private DateTime _remoteVideoExpiresAt;

    private Task<Cue[]> GetRemoteVideoFiles(string[] paths)
    {
        if (_remoteVideoScan is not null && !_remoteVideoScan.IsFaulted && !_remoteVideoScan.IsCanceled
            && paths.SequenceEqual(_remoteVideoPaths, StringComparer.OrdinalIgnoreCase)
            && (!_remoteVideoScan.IsCompleted || DateTime.UtcNow < _remoteVideoExpiresAt)) return _remoteVideoScan;
        _remoteVideoPaths = paths;
        return _remoteVideoScan = ScanAsync();

        async Task<Cue[]> ScanAsync()
        {
            var files = await Task.Run(() => paths.SelectMany(path => LocalMediaFolders.Scan(path, CueKind.Video).Items).ToArray());
            // ponytail: cache for five seconds between searches; add watchers if folder updates must be immediate.
            if (ReferenceEquals(_remoteVideoPaths, paths)) _remoteVideoExpiresAt = DateTime.UtcNow.AddSeconds(5);
            return files;
        }
    }

    private async Task<IReadOnlyList<RemoteCue>> SearchRemoteCatalog(string source, string query)
    {
        // Folder enumeration stays off the dispatcher, just like the PC browser.
        Cue[] files = [];
        if (source == "videos")
        {
            var scan = await Dispatcher.InvokeAsync(() => GetRemoteVideoFiles(new[]
                { LocalMediaFolders.GetPath(2), LocalMediaFolders.GetPath(6), _workspace.MediaCustomFolderPath }
                .Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => path!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
            files = await scan;
        }
        return await Dispatcher.InvokeAsync<IReadOnlyList<RemoteCue>>(() =>
        {
            if (_closing) return [];
            IEnumerable<Cue> cues;
            if (source == "bible")
            {
                if (_bible is null || string.IsNullOrWhiteSpace(query)) return [];
                IReadOnlyList<BibleVerse> verses;
                try { verses = _bible.Lookup(query, out _); }
                catch (ArgumentException) { return []; }
                cues = verses.Select(verse => _bibleCuesByReference[(verse.Book, verse.Chapter, verse.Verse)]);
            }
            else
            {
                cues = source == "hymns" ? _workspace.Library.Where(cue => cue.HymnNumber is not null)
                    : _workspace.Library.Concat(files).Concat(_folderItems).Where(cue => cue.Kind == CueKind.Video && cue.HymnNumber is null);
                if (source == "hymns" && query.Length > 0 && query.All(char.IsAsciiDigit))
                {
                    var number = query.TrimStart('0');
                    if (number.Length == 0) number = "0";
                    cues = cues.Where(cue => cue.HymnNumber!.Value.ToString(CultureInfo.InvariantCulture).StartsWith(number, StringComparison.Ordinal))
                        .OrderBy(cue => cue.HymnNumber!.Value.ToString(CultureInfo.InvariantCulture) != number).ThenBy(cue => cue.HymnNumber);
                }
                else if (query.Length > 0)
                    cues = cues.Where(cue => CultureInfo.CurrentCulture.CompareInfo.IndexOf(cue.Title, query,
                        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
            }
            var selected = cues.DistinctBy(cue => cue.Id).Take(100).ToArray();
            if (_remoteCatalog.Count > 4096) _remoteCatalog.Clear();
            foreach (var cue in selected) _remoteCatalog[cue.Id] = cue;
            return selected.Select(cue => new RemoteCue(cue.Id.ToString(), cue.Title, cue.Kind.ToString(), cue.Kind == CueKind.Bible ? cue.Body : null)).ToArray();
        });
    }
}
