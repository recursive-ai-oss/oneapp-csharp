namespace OneApp.HotReload;

/// <summary>How one reload ended.</summary>
internal enum ReloadKind
{
    /// <summary>The running app was updated in place (a stylesheet was replaced); nothing restarted and every component kept its state.</summary>
    Applied,

    /// <summary>The project built, but nothing on screen changed: no stylesheet of a shown component differs from what the app already shows. Not a success; the summary says why.</summary>
    Unchanged,

    /// <summary>The change needed a rebuild of the app, so a new process took over from this one.</summary>
    Restarted,

    /// <summary>The build failed; the running app kept its last good UI. The diagnostics say why.</summary>
    Failed,
}

/// <summary>One compiler or build message from a reload build.</summary>
/// <param name="Severity"><c>error</c> or <c>warning</c>.</param>
/// <param name="Id">The diagnostic id, for example <c>OUI0012</c> or <c>CS0103</c>.</param>
/// <param name="Message">The message, as the compiler wrote it.</param>
/// <param name="File">The file it points at, or null.</param>
/// <param name="Line">The 1-based line, or 0.</param>
/// <param name="Column">The 1-based column, or 0.</param>
internal sealed record ReloadDiagnostic(string Severity, string Id, string Message, string? File, int Line, int Column);

/// <summary>What a finished reload did.</summary>
/// <param name="Generation">1 for the first reload of this app's life, counting up; it survives a restart.</param>
/// <param name="Kind">How it ended.</param>
/// <param name="Summary">One sentence for a person.</param>
/// <param name="Files">The files whose saved content changed.</param>
/// <param name="Diagnostics">Build errors and warnings; empty when none.</param>
/// <param name="Milliseconds">How long the build and the apply took.</param>
/// <param name="Sheets">The stylesheets replaced in place (their scope keys).</param>
internal sealed record ReloadResult(int Generation, ReloadKind Kind, string Summary, IReadOnlyList<string> Files, IReadOnlyList<ReloadDiagnostic> Diagnostics, long Milliseconds, IReadOnlyList<string> Sheets);
