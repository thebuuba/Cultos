using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunRemoteThumbnailTests(MainWindow window)
    {
        var plan = Field<ObservableCollection<Cue>>(window, "_plan");
        var catalog = Field<Dictionary<Guid, Cue>>(window, "_remoteCatalog");
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var session = Field<PresentationSession>(window, "_session");
        var oldPrepared = session.Prepared;
        var path = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "remote-thumbnail.png");
        var alternatePath = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "remote-thumbnail-prepared.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(640, 360, 96, 96, PixelFormats.Bgr32, null, new byte[640 * 360 * 4], 640 * 4)));
        using (var stream = File.Create(path)) encoder.Save(stream);
        var alternateEncoder = new PngBitmapEncoder();
        alternateEncoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(300, 600, 96, 96, PixelFormats.Bgr32, null, new byte[300 * 600 * 4], 300 * 4)));
        using (var stream = File.Create(alternatePath)) alternateEncoder.Save(stream);
        var image = new Cue { Kind = CueKind.Image, FilePath = path, Title = "Miniatura remota" };
        var video = new Cue { Kind = CueKind.Video, FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv"), Title = "Video remoto" };
        var privateNote = new Cue { Kind = CueKind.Note, FilePath = path, Title = "Privado" };
        var libraryOnly = new Cue { Kind = CueKind.Image, FilePath = path, Title = "No publicado" };
        var missing = new Cue { Kind = CueKind.Video, FilePath = path + ".missing" };

        Task<byte[]?> Request(string id, CancellationToken cancellation = default) => Task.Run(async () =>
            await (Task<byte[]?>)Call(window, "GetRemoteThumbnailAsync", id, cancellation)!);
        byte[]? Get(string id)
        {
            var task = Request(id); Wait(task); return task.GetAwaiter().GetResult();
        }
        void CheckPng(byte[]? bytes)
        {
            Check(bytes is { Length: > 8 } && bytes.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "Thumbnail is not a PNG");
            using var stream = new MemoryStream(bytes!);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Check(frame.PixelWidth is > 0 and <= 256 && frame.PixelHeight is > 0 and <= 256, "Thumbnail exposes a full-size image");
        }

        try
        {
            plan.Add(image); plan.Add(privateNote); plan.Add(missing);
            workspace.Library.Add(libraryOnly);
            catalog[video.Id] = video;
            Test("Remote thumbnails return bounded PNGs for plan images and catalog videos from a worker request", () =>
            {
                CheckPng(Get(image.Id.ToString()));
                CheckPng(Get(video.Id.ToString()));
            });
            Test("Remote thumbnails permit prepared images but reject arbitrary paths, unpublished IDs and private notes", () =>
            {
                plan.Remove(image); session.Prepare(image);
                CheckPng(Get(image.Id.ToString()));
                Check(Get(path) is null && Get(Guid.NewGuid().ToString()) is null, "Thumbnail accepts arbitrary file input or unknown IDs");
                Check(Get(libraryOnly.Id.ToString()) is null, "Thumbnail exposes an unpublished library file");
                Check(Get(privateNote.Id.ToString()) is null, "Thumbnail exposes a private note attachment");
                Check(Get(missing.Id.ToString()) is null, "Missing video did not use the fallback");
            });
            Test("Prepared media overrides an older file with the same ID and publishes a stable opaque media key", () =>
            {
                plan.Add(image); catalog[image.Id] = image;
                try
                {
                    session.Prepare(image);
                    var originalKey = (string?)Call(window, "GetPreparedMediaKey");
                    var prepared = image.Copy(); prepared.FilePath = alternatePath;
                    session.Prepare(prepared);
                    var changedKey = (string?)Call(window, "GetPreparedMediaKey");
                    Check(!string.IsNullOrEmpty(originalKey) && !string.IsNullOrEmpty(changedKey) && originalKey != changedKey,
                        "Changing the prepared file under the same ID retained its media key");
                    Check(!changedKey!.Contains(alternatePath, StringComparison.OrdinalIgnoreCase), "Media key exposes a local path");
                    var bytes = Get(image.Id.ToString()); CheckPng(bytes);
                    using var stream = new MemoryStream(bytes!);
                    var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    Check(frame.PixelWidth == 128 && frame.PixelHeight == 256, "Prepared thumbnail came from the older plan or catalog file");
                    session.Prepare(prepared.Copy());
                    Check((string?)Call(window, "GetPreparedMediaKey") == changedKey, "The same prepared file produces an unstable media key");
                    session.Prepare(privateNote);
                    Check(Call(window, "GetPreparedMediaKey") is null, "Private note received a media key");
                }
                finally { catalog.Remove(image.Id); plan.Remove(image); session.Prepare(image); }
            });
            Test("Remote thumbnails honor cancellation and invalidate deleted cached files", () =>
            {
                var canceled = Request(image.Id.ToString(), new CancellationToken(true));
                try { Wait(canceled); Check(false, "Canceled thumbnail request completed"); }
                catch (OperationCanceledException) { }
                File.Delete(path);
                Check(Get(image.Id.ToString()) is null, "Deleted image retained its cached thumbnail");
            });
        }
        finally
        {
            plan.Remove(image); plan.Remove(privateNote); plan.Remove(missing);
            workspace.Library.Remove(libraryOnly); catalog.Remove(video.Id); catalog.Remove(image.Id);
            typeof(PresentationSession).GetProperty(nameof(PresentationSession.Prepared))!.SetValue(session, oldPrepared);
            File.Delete(path); File.Delete(alternatePath);
        }
    }
}
