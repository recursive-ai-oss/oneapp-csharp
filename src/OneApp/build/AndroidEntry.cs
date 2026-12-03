using System.Runtime.InteropServices;

// A template: the build replaces __OneAppMain__ with the app's entry method (OneAppAndroidMain, default Program.Main) and compiles the result into an app built for Android (build/RecursiveAI.OneApp.targets). The system's native activity loads the app's shared library and
// calls this exported function on the main thread; the app's Main then runs on a thread of its own, which owns the window and the loop.
internal static class OneAppAndroidEntry
{
    [UnmanagedCallersOnly(EntryPoint = "ANativeActivity_onCreate")]
    private static void OnCreate(nint activity, nint savedState, nuint savedStateSize) =>
        OnePlatform.AndroidActivityHost.Start(activity, raw =>
        {
            // The tool's settings arrive as one quoted intent value; whether the device shell kept the quotes or not, split them back apart.
            var args = new List<string>();
            foreach (var a in raw)
            {
                if (a.StartsWith("--oneapp-", StringComparison.Ordinal))
                {
                    args.AddRange(a.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                }
                else
                {
                    args.Add(a);
                }
            }

            // A development build is started with `--oneapp-harness tcp:PORT --oneapp-token TOKEN` (an intent extra, since an Android process has no
            // command line or environment of its own). They become the settings the harness reads on every platform, and the app never sees them.
            var rest = new List<string>(args.Count);
            for (var i = 0; i < args.Count; i++)
            {
                if (i + 1 < args.Count && args[i] == "--oneapp-harness")
                {
                    Environment.SetEnvironmentVariable("ONEAPP_HARNESS", args[++i]);
                }
                else if (i + 1 < args.Count && args[i] == "--oneapp-token")
                {
                    Environment.SetEnvironmentVariable("ONEAPP_HARNESS_TOKEN", args[++i]);
                }
                else
                {
                    rest.Add(args[i]);
                }
            }

            return global::__OneAppMain__(rest.ToArray());
        });
}
