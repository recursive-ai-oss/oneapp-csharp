using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using OneUI.HotReload;
using System.Text;

namespace OneApp.HotReload;

/// <summary>Where the app's sources are and how a reload is built and applied.</summary>
internal sealed class ReloadConfig
{
    /// <summary>The app's project file.</summary>
    public required string Project { get; init; }

    /// <summary>The build configuration the app runs in.</summary>
    public string Configuration { get; init; } = "Debug";

    /// <summary>The app's assembly name, which names its executable.</summary>
    public required string AssemblyName { get; init; }

    /// <summary>A folder that is the app's to write in: the reload builds' output and generated sources go under it.</summary>
    public required string WorkRoot { get; init; }

    /// <summary>The build folder this process was started from (0 or 1), or -1 for the project's own output.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>How long after the last save the build starts, so an editor's several writes make one build.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>The reload number this process starts at (the previous process's, after a restart).</summary>
    public int Generation { get; init; }

    /// <summary>The folder the sources are watched in.</summary>
    public string SourceDirectory => Path.GetDirectoryName(Project) ?? ".";
}

/// <summary>
/// Hot reload of an app's markup and styles while it runs: watches the project's <c>.html</c>, <c>.css</c> and <c>.cs</c> files, and on a
/// save builds the project into a folder of its own (so the running app's files are never touched; Windows locks a running executable). A
/// build that fails leaves the app as it is and reports the compiler's diagnostics. A build that works is applied in the smallest way:
/// when only stylesheets changed, the compiler's new scoped stylesheet text replaces the old in the running page and every component keeps
/// its state; any other change needs new code, so the new build starts as a new process that takes over once this one has quit.
/// </summary>
/// <remarks>
/// All work happens on a background thread except applying a stylesheet and quitting, which are posted to the UI thread
/// (<see cref="AppHost.Post"/>). Debug builds only: see <see cref="HotReloadSwitch"/>.
/// </remarks>
internal sealed class HotReloader : IDisposable
{
    private static readonly string[] Extensions = [".html", ".css", ".cs", ".csproj", ".props", ".targets"];
    private static readonly string[] SkippedFolders = ["bin", "obj", ".git", "node_modules"];

    private readonly AppHost _host;
    private readonly ReloadConfig _config;
    private readonly IReloadBuild _build;
    private readonly Func<string, ReloadResult, bool> _restart;
    private readonly object _lock = new();
    private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _known = new(StringComparer.Ordinal);
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _timer;
    private bool _running;
    private bool _codeChanged;
    private readonly HashSet<string> _created = new(StringComparer.Ordinal);
    private bool _disposed;
    private int _generation;
    private ReloadResult? _last;
    private int _slot;

    /// <summary>Creates the reloader and starts watching.</summary>
    /// <param name="host">The app to apply reloads to.</param>
    /// <param name="config">Where things are.</param>
    /// <param name="build">Builds the project; <see cref="DotnetBuild"/> for a real one.</param>
    /// <param name="restart">Starts the build's output as the new process and returns true when it started; null for the real one.</param>
    /// <param name="watch">False to skip the file watcher (tests call <see cref="Changed"/> themselves).</param>
    public HotReloader(AppHost host, ReloadConfig config, IReloadBuild build, Func<string, ReloadResult, bool>? restart = null, bool watch = true)
    {
        _host = host;
        _config = config;
        _build = build;
        _restart = restart ?? Spawn;
        _slot = config.Slot;
        _generation = config.Generation;
        _timer = new Timer(_ => ThreadPool.QueueUserWorkItem(_ => RunPending()), null, Timeout.Infinite, Timeout.Infinite);
        Directory.CreateDirectory(config.WorkRoot);
        Baseline();
        if (watch)
        {
            _watcher = new FileSystemWatcher(config.SourceDirectory)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
            };
            _watcher.Changed += (_, e) => Changed(e.FullPath);
            _watcher.Created += (_, e) => Changed(e.FullPath);
            _watcher.Deleted += (_, e) => Changed(e.FullPath);
            _watcher.Renamed += (_, e) =>
            {
                Changed(e.OldFullPath);
                Changed(e.FullPath);
            };
            _watcher.EnableRaisingEvents = true;
        }
    }

    /// <summary>The number of finished reloads, counting those of earlier processes of this app's run; 0 before the first.</summary>
    public int Generation
    {
        get
        {
            lock (_lock)
            {
                return _generation;
            }
        }
    }

    /// <summary>The latest finished reload, or null.</summary>
    public ReloadResult? Last
    {
        get
        {
            lock (_lock)
            {
                return _last;
            }
        }
    }

    /// <summary>True from a save being noticed until its reload has finished.</summary>
    public bool Pending
    {
        get
        {
            lock (_lock)
            {
                return _running || _dirty.Count > 0;
            }
        }
    }

    /// <summary>Records the result a previous process left (after a restart) as this process's last reload.</summary>
    public void Inherit(ReloadResult previous)
    {
        lock (_lock)
        {
            _last = previous;
            _generation = Math.Max(_generation, previous.Generation);
        }
    }

    /// <summary>Notes that a file may have changed; a build starts shortly after the last note.</summary>
    /// <param name="path">The file's full path. Files that are not sources, or sit in build output, are ignored.</param>
    public void Changed(string path)
    {
        if (!IsSource(path))
        {
            return;
        }

        Trace("saw " + path);

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _dirty.Add(path);
            _timer.Change(_config.Debounce, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Builds now for what was noted, without waiting for the debounce. Tests use it; the watcher's timer does the same.</summary>
    public void RunPending()
    {
        lock (_lock)
        {
            if (_running || _disposed)
            {
                return;
            }

            _running = true;
        }

        try
        {
            while (true)
            {
                string[] files;
                lock (_lock)
                {
                    files = [.. _dirty];
                    _dirty.Clear();
                    if (files.Length == 0)
                    {
                        return;
                    }
                }

                var changed = Diff(files);
                Trace(changed.Count == 0 ? "content unchanged: " + string.Join(", ", files) : "changed: " + string.Join(", ", changed));
                if (changed.Count > 0)
                {
                    Reload(changed);
                }
            }
        }
        catch (Exception ex)
        {
            Finish(new ReloadResult(NextGeneration(), ReloadKind.Failed, "The reload itself failed: " + ex.Message, [], [new ReloadDiagnostic("error", "ONEAPP", ex.Message, null, 0, 0)], 0, []));
        }
        finally
        {
            lock (_lock)
            {
                _running = false;
            }
        }
    }

    private bool IsSource(string path)
    {
        if (Array.IndexOf(Extensions, Path.GetExtension(path).ToLowerInvariant()) < 0)
        {
            return false;
        }

        var relative = Path.GetRelativePath(_config.SourceDirectory, path);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return false;
        }

        foreach (var part in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (Array.IndexOf(SkippedFolders, part) >= 0 || part.StartsWith('.') && part.Length > 1 && part != "..")
            {
                return false;
            }
        }

        return true;
    }

    // What each source file held when the app started, so the first save of a file is compared with something.
    private void Baseline()
    {
        var stack = new Stack<string>();
        stack.Push(_config.SourceDirectory);
        var visited = 0;
        while (stack.Count > 0 && visited < 20_000)
        {
            var dir = stack.Pop();
            try
            {
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    if (Array.IndexOf(SkippedFolders, Path.GetFileName(d)) < 0 && !Path.GetFileName(d).StartsWith('.'))
                    {
                        stack.Push(d);
                    }
                }

                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    if (IsSource(f))
                    {
                        _known[f] = HashOf(f);
                        visited++;
                    }
                }
            }
            catch (IOException)
            {
                // A folder that vanished while scanning has nothing to compare.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string HashOf(string path)
    {
        // An editor may still hold the file for a moment while it saves.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : "deleted";
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        }

        return "unreadable";
    }

    private List<string> Diff(string[] files)
    {
        var changed = new List<string>();
        lock (_lock)
        {
            foreach (var f in files)
            {
                var now = HashOf(f);
                if (!_known.TryGetValue(f, out var before) || before != now)
                {
                    _known[f] = now;
                    if (before is null && now == "deleted")
                    {
                        continue;
                    }

                    if (before is null)
                    {
                        _created.Add(f);
                    }

                    changed.Add(f);
                }
            }
        }

        changed.Sort(StringComparer.Ordinal);
        return changed;
    }

    // One reload runs at a time, and the generation moves only when its result is recorded, so a reader that sees the new number sees the result.
    private int NextGeneration()
    {
        lock (_lock)
        {
            return _generation + 1;
        }
    }

    private void Record(ReloadResult result)
    {
        lock (_lock)
        {
            _last = result;
            _generation = result.Generation;
        }
    }

    private void Reload(List<string> changed)
    {
        var clock = Stopwatch.StartNew();
        var names = changed.Select(f => Path.GetRelativePath(_config.SourceDirectory, f).Replace('\\', '/')).ToList();

        // A template that the running build can re-read is applied in place, without a build: no restart, every component keeps its state.
        var htmls = changed.Where(f => f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && File.Exists(f) && !_created.Contains(f)).ToList();
        if (htmls.Count > 0 && TemplateReload.IsAvailable
            && changed.Except(htmls).All(f => f.EndsWith(".css", StringComparison.OrdinalIgnoreCase) && File.Exists(f) && !_created.Contains(f)))
        {
            var t = ApplyTemplates(htmls);
            if (t.Status == TemplateReloadStatus.Rejected)
            {
                foreach (var d in t.Diagnostics)
                {
                    Log(Format(d));
                }

                Log("rejected: the app keeps its last good UI. Save a fix and it reloads.");
                Finish(new ReloadResult(NextGeneration(), ReloadKind.Failed, "The template has errors; the running app was not changed.", names, t.Diagnostics, clock.ElapsedMilliseconds, []));
                return;
            }

            if (t.Status == TemplateReloadStatus.Applied)
            {
                changed = [.. changed.Except(htmls)];
                if (changed.Count == 0)
                {
                    _created.Clear();
                    Log("applied: template updated in place");
                    Finish(new ReloadResult(NextGeneration(), ReloadKind.Applied, "Template applied in place; component state, focus and scroll kept.", names, [], clock.ElapsedMilliseconds, []));
                    return;
                }
            }
            else
            {
                Log("the template needs a rebuild: " + t.Cause);
            }
        }
        // A stylesheet that did not exist before adds a call to the component's code, so it is a code change; so is a deleted one.
        var onlyStyles = changed.All(f => f.EndsWith(".css", StringComparison.OrdinalIgnoreCase) && File.Exists(f) && !_created.Contains(f));
        if (!onlyStyles)
        {
            _codeChanged = true;
        }

        _created.Clear();

        var next = (_slot + 1) % 2;
        var outDir = Path.Combine(_config.WorkRoot, "build" + next.ToString(CultureInfo.InvariantCulture));
        var genDir = Path.Combine(_config.WorkRoot, "generated");
        Log("rebuilding after " + string.Join(", ", names));
        var outcome = _build.Run(_config.Project, _config.Configuration, outDir, genDir);
        foreach (var d in outcome.Diagnostics.Where(d => d.Severity == "error"))
        {
            Log(Format(d));
        }

        if (!outcome.Succeeded)
        {
            Log("failed: the app keeps its last good UI. Save a fix and it reloads.");
            Finish(new ReloadResult(NextGeneration(), ReloadKind.Failed, "The build failed; the running app was not changed.", names, outcome.Diagnostics, clock.ElapsedMilliseconds, []));
            return;
        }

        if (!_codeChanged)
        {
            var sheets = GeneratedStyles.Read(genDir);
            var replaced = ApplyStyles(sheets);
            if (replaced is not null)
            {
                if (replaced.Count == 0)
                {
                    Log("unchanged: the build finished but no stylesheet on screen changed");
                    Finish(new ReloadResult(NextGeneration(), ReloadKind.Unchanged, "Built, but nothing on screen changed: no stylesheet of a shown component differs from the one the app already shows (a component not shown yet picks the edit up when it appears).", names, outcome.Diagnostics, clock.ElapsedMilliseconds, []));
                    return;
                }

                Log("applied: " + replaced.Count.ToString(CultureInfo.InvariantCulture) + " stylesheet(s) updated in place");
                Finish(new ReloadResult(NextGeneration(), ReloadKind.Applied, "Stylesheet(s) replaced in the running app; component state kept.", names, outcome.Diagnostics, clock.ElapsedMilliseconds, replaced));
                return;
            }
        }

        var result = new ReloadResult(NextGeneration(), ReloadKind.Restarted, "The change needs new code; the app restarted from the new build.", names, outcome.Diagnostics, clock.ElapsedMilliseconds, []);
        Log("restarting: the change needs a new build of the app.");
        CarryForm();
        if (_restart(outDir, result))
        {
            _slot = next;
            Record(result);
            _host.Post(_host.Quit);
        }
        else
        {
            Finish(new ReloadResult(result.Generation, ReloadKind.Failed, "The new build was made but could not be started.", names, [new ReloadDiagnostic("error", "ONEAPP", "The new build could not be started.", null, 0, 0)], clock.ElapsedMilliseconds, []));
        }
    }

    // Runs on the UI thread, so a page is never restyled in the middle of a frame. Null: some sheet is not known to the running app, so only new code can show it.
    private List<string>? ApplyStyles(Dictionary<string, string> sheets)
    {
        var done = new TaskCompletionSource<List<string>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Post(() =>
        {
            try
            {
                var hosts = _host.Windows.Select(w => w.Screen.Components).Where(c => c is not null).ToList();
                var replaced = new List<string>();
                foreach (var host in hosts)
                {
                    foreach (var (key, css) in sheets)
                    {
                        if (host!.ReplaceStyleSheet(key, css) && !replaced.Contains(key))
                        {
                            replaced.Add(key);
                        }
                    }
                }

                done.SetResult(hosts.Count == 0 ? null : replaced);
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    private readonly record struct TemplateOutcome(TemplateReloadStatus Status, IReadOnlyList<ReloadDiagnostic> Diagnostics, string Cause);

    // Runs on the UI thread. The new text of each template goes to every mounted instance of its component; a rejection stops everything, and
    // anything the running build cannot do (a member it lacks, a component not on screen) is a rebuild.
    private TemplateOutcome ApplyTemplates(List<string> files)
    {
        var done = new TaskCompletionSource<TemplateOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Post(() =>
        {
            try
            {
                var roots = _host.Windows.Where(w => !w.IsClosed && w.Root is not null).Select(w => w.Root!).ToList();
                var all = roots.SelectMany(r => ComponentState.Walk(r)).Select(x => x.Component).ToList();
                var applied = true;
                var cause = "";
                var diagnostics = new List<ReloadDiagnostic>();
                foreach (var file in files)
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    var text = File.ReadAllText(file);
                    var instances = all.Where(c => c.ComponentName == name && c.IsMounted).ToList();
                    if (instances.Count == 0)
                    {
                        applied = false;
                        cause = name + " is not on screen, so the running build cannot be checked against its template";
                        continue;
                    }

                    foreach (var c in instances)
                    {
                        var r = TemplateReload.Apply(c, text, file);
                        if (r.Status == TemplateReloadStatus.Rejected)
                        {
                            diagnostics.AddRange(r.Diagnostics.Select(d => new ReloadDiagnostic("error", d.Id, d.Message, d.File, d.Line, d.Column)));
                        }
                        else if (r.Status != TemplateReloadStatus.Applied)
                        {
                            applied = false;
                            cause = r.Causes.Count > 0 ? r.Causes[0] : r.Message;
                        }
                    }
                }

                done.SetResult(diagnostics.Count > 0
                    ? new TemplateOutcome(TemplateReloadStatus.Rejected, diagnostics, "")
                    : new TemplateOutcome(applied ? TemplateReloadStatus.Applied : TemplateReloadStatus.NeedsRebuild, [], cause));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    private void Finish(ReloadResult result)
    {
        Record(result);
        _host.Post(() => { });
    }

    // The text typed into the page's fields goes to a file the next process reads; failing to save it never stops the restart.
    private void CarryForm()
    {
        _formFile = null;
        _stateFile = null;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Post(() =>
        {
            try
            {
                if (_host.DefaultWindow.Root is { } root)
                {
                    var stateFile = Path.Combine(_config.WorkRoot, "state.json");
                    ComponentState.Capture(root, stateFile);
                    _stateFile = stateFile;
                }

                if (_host.DefaultWindow.Page is { } page)
                {
                    var file = Path.Combine(_config.WorkRoot, "form.json");
                    FormState.Capture(page, file);
                    _formFile = file;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                Log("could not save the typed text: " + ex.Message);
            }
            finally
            {
                done.SetResult();
            }
        });
        done.Task.GetAwaiter().GetResult();
    }

    private string? _formFile;
    private string? _stateFile;

    private bool Spawn(string outDir, ReloadResult result)
    {
        var apphost = Path.Combine(outDir, _config.AssemblyName + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        var dll = Path.Combine(outDir, _config.AssemblyName + ".dll");
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();
        ProcessStartInfo start;
        if (File.Exists(apphost))
        {
            start = new ProcessStartInfo(apphost);
        }
        else if (File.Exists(dll))
        {
            start = new ProcessStartInfo(DotnetBuild.FindDotnet());
            start.ArgumentList.Add(dll);
        }
        else
        {
            return false;
        }

        // The arguments after the program's own path are the app's.
        foreach (var a in args.Skip(args.Count > 0 && args[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
        {
            start.ArgumentList.Add(a);
        }

        start.UseShellExecute = false;
        start.Environment[EnvSlot] = ((_slot + 1) % 2).ToString(CultureInfo.InvariantCulture);
        start.Environment[EnvWait] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        start.Environment[EnvPrevious] = Serialize(result);
        if (_formFile is not null)
        {
            start.Environment[EnvForm] = _formFile;
        }
        else
        {
            start.Environment.Remove(EnvForm);
        }

        if (_stateFile is not null)
        {
            start.Environment[EnvState] = _stateFile;
        }
        else
        {
            start.Environment.Remove(EnvState);
        }
        try
        {
            using var started = Process.Start(start);
            if (started is not null && Environment.GetEnvironmentVariable("ONEAPP_HARNESS_INFO") is { Length: > 0 } info)
            {
                // Tells the tool that started this app (oneapp run) that the quit which follows is a handover, not the end.
                File.WriteAllBytes(info + ".restart", []);
            }

            return started is not null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log("could not start the new build: " + ex.Message);
            return false;
        }
    }

    internal const string EnvSlot = "ONEAPP_RELOAD_SLOT";
    internal const string EnvWait = "ONEAPP_RELOAD_WAIT_PID";
    internal const string EnvPrevious = "ONEAPP_RELOAD_PREVIOUS";
    internal const string EnvForm = "ONEAPP_RELOAD_FORM";
    internal const string EnvState = "ONEAPP_RELOAD_STATE";

    // What the next process inherits as its last reload: generation, files and summary only (the diagnostics of a restart are warnings at most).
    internal static string Serialize(ReloadResult r) =>
        r.Generation.ToString(CultureInfo.InvariantCulture) + "\n" + r.Milliseconds.ToString(CultureInfo.InvariantCulture) + "\n" + r.Summary + "\n" + string.Join("\n", r.Files);

    internal static ReloadResult? Deserialize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var lines = text.Split('\n');
        return lines.Length >= 3 && int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var gen) && long.TryParse(lines[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
            ? new ReloadResult(gen, ReloadKind.Restarted, lines[2], lines.Skip(3).ToList(), [], ms, [])
            : null;
    }

    internal static string Format(ReloadDiagnostic d) =>
        (d.File is null ? string.Empty : d.File + (d.Line > 0 ? "(" + d.Line.ToString(CultureInfo.InvariantCulture) + "," + d.Column.ToString(CultureInfo.InvariantCulture) + ")" : string.Empty) + ": ")
        + d.Severity + " " + d.Id + ": " + d.Message;

    // ONEAPP_RELOAD_TRACE=1 shows what the watcher saw, for when a save does not reload.
    private static readonly bool Tracing = Environment.GetEnvironmentVariable("ONEAPP_RELOAD_TRACE") == "1";

    private static void Trace(string message)
    {
        if (Tracing)
        {
            Console.Error.WriteLine("[oneapp reload] trace: " + message);
        }
    }

    private static void Log(string message) => Console.Error.WriteLine("[oneapp reload] " + message);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _watcher?.Dispose();
        _timer.Dispose();
    }
}
