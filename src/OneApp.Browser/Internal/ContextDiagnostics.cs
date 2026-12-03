namespace OneApp.Browser.Internal;

/// <summary>Where a component context's diagnostics go.</summary>
internal static class ContextDiagnostics
{
    /// <summary>
    /// Writes a context diagnostic to <paramref name="output"/>, except the one for an event whose node has no listener: the bridge
    /// forwards an event after a handler earlier in the same event removed the node's ancestors (a dialog closing on keydown), which is
    /// routine, not a fault.
    /// </summary>
    internal static void Report(string message, TextWriter output)
    {
        if (message.StartsWith("No listener for ", StringComparison.Ordinal))
        {
            return;
        }

        output.WriteLine("OneApp.Browser: " + message);
    }
}
