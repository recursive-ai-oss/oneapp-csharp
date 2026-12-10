using OnePlatform.Printing;

namespace OneApp.Harness;

// Page zoom and printing, driven the way the keyboard and the print dialog drive them.
internal sealed partial class Verbs
{
    private Task<PrintResult>? _print;
    private string? _printFailure;

    private Verb ZoomVerb => new("zoom",
        "Reads, and with an argument changes, the addressed window's page zoom. 'zoom' sets it (a number from 0.25 to 5, 1 is 100%); 'step' moves one level as Ctrl+= or Ctrl+- does ('in', 'out') or back to 100% ('reset'). "
        + "Returns {zoom, scale, viewport:{width,height}, devicePixelRatio, shortcuts}: the zoom, the page's device pixels per CSS pixel (display scale times text scale times zoom), the page's size in CSS pixels, and whether the zoom shortcuts are on.",
        Schema(Props(
            Prop("zoom", "number", "The zoom to set, 0.25 to 5.", ",\"minimum\":0.25,\"maximum\":5"),
            OneOf("step", "Move one zoom level: in, out, or reset to 100%.", "in", "out", "reset"))),
        true,
        a =>
        {
            if (W.IsClosed)
            {
                throw new HarnessException("no_window", "The window is closed.");
            }

            var zoom = a.Number("zoom");
            var step = a.Choice("step", "in", "out", "reset");
            if (zoom is not null && step is not null)
            {
                throw HarnessException.Invalid("'zoom': give 'zoom' or 'step', not both.");
            }

            if (zoom is { } z)
            {
                if (!(z >= 0.25 && z <= 5))
                {
                    throw HarnessException.Invalid("'zoom': 'zoom' must be a number from 0.25 to 5.");
                }

                W.Zoom = z;
            }
            else if (step == "in")
            {
                W.ZoomIn();
            }
            else if (step == "out")
            {
                W.ZoomOut();
            }
            else if (step == "reset")
            {
                W.ResetZoom();
            }

            W.EnsurePage();
            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("zoom", W.Zoom);
            w.WriteNumber("scale", Scale);
            w.WriteStartObject("viewport");
            w.WriteNumber("width", ViewportWidth);
            w.WriteNumber("height", ViewportHeight);
            w.WriteEndObject();
            w.WriteNumber("devicePixelRatio", Scale);
            w.WriteBoolean("shortcuts", W.ZoomShortcuts);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb PrintVerb => new("print",
        "Prints the addressed window's page as Ctrl+P does. On a headless app the print dialog and printer are stand-ins: the dialog answers at once with the paper chosen by 'paper' and 'landscape' (default A4, portrait) "
        + "or, with 'cancel', as a person closing it, and the printed PDF is kept; 'path' saves the last printed PDF to a file. With a real desktop the system's dialog opens and the job follows the person's choices. "
        + "'action' is 'print' (default), or 'status' to read the last job. Returns {state: 'done'|'pending'|'failed'|'none', cancelled, pages, paper:{widthPoints,heightPoints,landscape}, jobs, path, error}.",
        Schema(Props(
            OneOf("action", "print starts a print; status reports the last one.", "print", "status"),
            Prop("cancel", "boolean", "Stand-in dialog only: answer the next dialog as cancelled."),
            OneOf("paper", "Stand-in dialog only: the paper the dialog answers with.", "a4", "letter"),
            Prop("landscape", "boolean", "Stand-in dialog only: the orientation the dialog answers with."),
            Prop("path", "string", "Save the last printed PDF here (stand-in printer); folders are created."))),
        true,
        a =>
        {
            var action = a.Choice("action", "print", "status") ?? "print";
            var shell = _host.Shell;
            if (action == "print")
            {
                if (W.IsClosed)
                {
                    throw new HarnessException("no_window", "The window is closed.");
                }

                if (shell.IsSimulated)
                {
                    var printer = shell.Simulation.Printer;
                    var paper = a.Choice("paper", "a4", "letter") ?? "a4";
                    printer.Settings = new PrintSettings
                    {
                        PaperName = paper == "a4" ? "iso_a4" : "na_letter",
                        PaperWidthPoints = paper == "a4" ? 595.2756 : 612,
                        PaperHeightPoints = paper == "a4" ? 841.8898 : 792,
                        Orientation = a.Bool("landscape") == true ? PrintOrientation.Landscape : PrintOrientation.Portrait,
                    };
                    printer.CancelNext = a.Bool("cancel") == true;
                }

                Settle();
                _printFailure = null;
                _print = StartPrint();
                for (var i = 0; i < 200 && !_print.IsCompleted; i++)
                {
                    _host.Step(5);
                    if (!shell.IsSimulated && i > 20)
                    {
                        break;
                    }
                }
            }

            return new VerbResult(PrintJson(a.String("path")));
        });

    private Task<PrintResult> StartPrint()
    {
        var task = W.PrintAsync();
        task.ContinueWith(t => _printFailure = t.Exception?.GetBaseException().GetType().Name + ": " + t.Exception?.GetBaseException().Message, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return task;
    }

    private string PrintJson(string? path)
    {
        var shell = _host.Shell;
        var jobs = shell.IsSimulated ? shell.Simulation.Printer.Jobs : [];
        using var o = new JsonOut();
        var w = o.Writer;
        w.WriteStartObject();
        var state = _print is null ? "none" : !_print.IsCompleted ? "pending" : _print.IsFaulted || _print.IsCanceled ? "failed" : "done";
        w.WriteString("state", state);
        if (_print is { IsCompletedSuccessfully: true } done)
        {
            var r = done.Result;
            w.WriteBoolean("cancelled", r.Cancelled);
            w.WriteNumber("pages", r.Pages);
            if (r.Settings is { } s)
            {
                w.WriteStartObject("paper");
                w.WriteNumber("widthPoints", s.PaperWidthPoints);
                w.WriteNumber("heightPoints", s.PaperHeightPoints);
                w.WriteBoolean("landscape", s.Orientation is PrintOrientation.Landscape or PrintOrientation.ReverseLandscape);
                w.WriteEndObject();
            }
        }
        else if (_print is { IsFaulted: true } faulted)
        {
            w.WriteString("error", _printFailure ?? faulted.Exception?.GetBaseException().Message);
        }

        w.WriteNumber("jobs", jobs.Count);
        if (path is not null)
        {
            if (jobs.Count == 0)
            {
                throw new HarnessException("no_match", "Nothing has been printed to a stand-in printer yet.");
            }

            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, jobs[^1].Pdf);
            w.WriteString("path", full);
        }

        w.WriteEndObject();
        return o.Finish();
    }
}
