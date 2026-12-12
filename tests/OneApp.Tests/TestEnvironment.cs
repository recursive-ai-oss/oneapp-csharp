using System.Runtime.CompilerServices;

namespace OneApp.Tests;

internal static class TestEnvironment
{
    // No test app should watch the test project's own sources and start builds when a file is saved.
    [ModuleInitializer]
    internal static void Init()
    {
        Environment.SetEnvironmentVariable("ONEAPP_RELOAD", "0");
    }
}
