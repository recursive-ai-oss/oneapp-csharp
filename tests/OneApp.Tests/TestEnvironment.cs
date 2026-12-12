using System.Runtime.CompilerServices;
using OnePlatform;

namespace OneApp.Tests;

internal static class TestEnvironment
{
    // No test app should watch the test project's own sources and start builds when a file is saved.
    // The first app also makes the Vulkan loader's driver choice, which rewrites the process environment; doing that before the tests run
    // in parallel keeps it from overlapping the other threads' reads of the environment.
    [ModuleInitializer]
    internal static void Init()
    {
        Environment.SetEnvironmentVariable("ONEAPP_RELOAD", "0");
        try
        {
            using var host = AppHost.Create(new AppOptions("<body></body>") { Backend = PlatformBackendKind.Headless, Width = 64, Height = 64 });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine("the GPU probe before the tests failed: " + ex.Message);
        }
    }
}
