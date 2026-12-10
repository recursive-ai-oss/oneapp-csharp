using MediaSample;
using OneApp;
using OnePlatform;

// Plays the video and audio files named on the command line (a video, an audio file, or both, in that order; a file's kind is its extension).
//
//   media-demo clip.mp4 [sound.mp3]   open the window
//   media-demo --elements clip.mp4   the elements demo: picture in picture, details, a popover and a dialog
//   media-demo --capture <png> [--click id,id] clip.mp4   headless: show the first picture, save the page as a PNG, exit
var files = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
var clickArg = args.SkipWhile(a => a != "--click").Skip(1).FirstOrDefault();
if (clickArg is not null)
{
    files.Remove(clickArg);
}

var capture = args.Length >= 2 && args[0] == "--capture" ? args[1] : null;
if (capture is not null)
{
    files.Remove(capture);
}

static bool IsAudio(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp3" or ".m4a" or ".ogg" or ".opus" or ".wav" or ".flac" or ".aac";
static string Address(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

// --elements: the video beside a details element, a popover and a dialog (see ElementsDemo).
var elements = args.Contains("--elements");
files.Remove("--elements");
var video = files.FirstOrDefault(f => !IsAudio(f));
var audio = files.FirstOrDefault(IsAudio);
OneUI.Components.Component demo = elements
    ? new ElementsDemo(video is null ? "" : Address(video))
    : new MediaDemo(video is null ? "" : Address(video), audio is null ? "" : Address(audio));
if (capture is not null)
{
    using var headless = AppHost.Create(new AppOptions(demo) { Title = "Media", Width = 380, Height = 420, Backend = PlatformBackendKind.Headless, UseGpu = false });
    for (var i = 0; i < 100; i++)
    {
        headless.Step(30);
    }

    // --click <id>[,<id>...] presses those elements first, as a person would, so the capture shows what they opened.
    foreach (var id in clickArg?.Split(',') ?? [])
    {
        var b = headless.BoundsOf(id) ?? throw new InvalidOperationException("No element with id " + id);
        var inj = headless.Platform.Injector;
        inj.PointerMove(headless.Window.Id, b.X + (b.W / 2), b.Y + (b.H / 2));
        inj.PointerButton(headless.Window.Id, MouseButton.Left, true);
        inj.PointerButton(headless.Window.Id, MouseButton.Left, false);
        headless.Step(0);
        headless.Step(30);
    }

    headless.CaptureRasterized().SavePng(capture);
    return 0;
}

using var host = AppHost.Create(new AppOptions(demo) { Title = "Media Demo", Width = 380, Height = 420, AppId = "org.recursiveai.MediaDemo" });
host.Run();
return 0;
