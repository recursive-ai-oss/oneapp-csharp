using OneApp;
using WalkthroughApp;

// A page for checking, with real input, what a person meets in an installed app: media controls, element fullscreen, zoom, the clipboard,
// spelling and a modal dialog. The media is read from ~/walkthrough/clip.mp4 and ~/walkthrough/sound.mp3 when they exist.
//
//   walkthrough    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        static string Address(string name)
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "walkthrough", name);
            return File.Exists(path) ? new Uri(path).AbsoluteUri : "";
        }

        using var host = AppHost.Create(new AppOptions(new WalkthroughPage(Address("clip.mp4"), Address("sound.mp3")))
        {
            Title = "Walkthrough",
            AppId = "dev.oneapp.walkthrough",
            Width = 640,
            Height = 900,
        });
        host.Run();
    }
}
