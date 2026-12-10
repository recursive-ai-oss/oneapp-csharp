namespace OneApp;

// Which parts of the working a development trace reports; see AppOptions.Trace.
[Flags]
internal enum AppTraceAreas
{
    None = 0,

    Input = 1,

    Autofill = 2,

    All = Input | Autofill,
}

// The development trace: a line per event on standard error, which Android shows in logcat under the tag the platform gives the app's console.
internal static class AppTrace
{
    internal const string EnvironmentVariable = "ONEAPP_TRACE";

    private static AppTraceAreas s_areas;

    internal static bool Input => (s_areas & AppTraceAreas.Input) != 0;

    internal static bool Autofill => (s_areas & AppTraceAreas.Autofill) != 0;

    internal static void Configure(string? setting)
    {
        setting ??= Environment.GetEnvironmentVariable(EnvironmentVariable);
        s_areas = Parse(setting);
    }

    // A comma-separated list of "input", "autofill" or "all"; anything else is ignored.
    internal static AppTraceAreas Parse(string? setting)
    {
        var areas = AppTraceAreas.None;
        foreach (var part in (setting ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                areas |= AppTraceAreas.All;
            }
            else if (part.Equals("input", StringComparison.OrdinalIgnoreCase))
            {
                areas |= AppTraceAreas.Input;
            }
            else if (part.Equals("autofill", StringComparison.OrdinalIgnoreCase))
            {
                areas |= AppTraceAreas.Autofill;
            }
        }

        return areas;
    }

    internal static void Write(string area, string line) => Console.Error.WriteLine("oneapp " + area + ": " + line);
}
