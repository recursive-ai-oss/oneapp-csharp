using System.Runtime.CompilerServices;

namespace OneApp.Tests;

internal static class TestEnvironment
{
    // No test app should watch the test project's own sources and start builds when a file is saved.
    // The media layer asks the Vulkan loader once per codec whether the machine decodes video in hardware, and remembers the answer. Asked
    // for the first time while other tests render on a device, that probe crashed the process on a machine whose first driver is unusable,
    // so the answers are made before the tests run in parallel.
    [ModuleInitializer]
    internal static void Init()
    {
        Environment.SetEnvironmentVariable("ONEAPP_RELOAD", "0");
        foreach (var type in new[] { "video/mp4; codecs=\"avc1.42E01E\"", "video/mp4; codecs=\"hvc1.1.6.L93.B0\"", "video/mp4; codecs=\"av01.0.04M.08\"", "video/webm; codecs=\"vp9\"" })
        {
            _ = OnePlatform.Media.MediaCapabilities.CanPlayType(type);
        }
    }
}
