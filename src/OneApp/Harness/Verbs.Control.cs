using System.Diagnostics;
using System.Text.Json;
using OnePlatform;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

internal sealed partial class Verbs
{
    // ---- captures -------------------------------------------------------------------------------------------------------------------

    private Verb Capture => new("capture",
        "A PNG of the window. 'source': window (the frame the window shows, read back from its back buffer), gpu (the page drawn on the GPU offscreen, the same drawing), raster (OneRender's own rasterizer, needs no GPU), or auto (window, then gpu, then raster). With 'selector' the image is clipped to that element's box. The PNG is written to 'path' and/or returned inline (inline is the default when there is no path). Pixels are device pixels.",
        Schema(Props(
            OneOf("source", "Which drawing to capture (default auto).", "auto", "window", "gpu", "raster"),
            SelectorProp,
            IndexProp,
            Prop("path", "string", "File to write the PNG to; folders are created."),
            Prop("inline", "boolean", "Return the PNG in the reply (default true without a path)."))), false,
        a =>
        {
            var source = a.Choice("source", "auto", "window", "gpu", "raster") ?? "auto";
            var selector = a.String("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var path = a.String("path");
            var inline = a.Bool("inline") ?? path is null;
            if (W.IsClosed)
            {
                throw new HarnessException("no_window", "The window is closed.");
            }

            _ = Page;
            Settle();
            var frame = TakeFrame(source);
            if (selector is not null)
            {
                var el = Find(selector, index, out _);
                ScrollIntoViewShown(el);
                if (BoxOf(el) is not { } box)
                {
                    throw new HarnessException("not_visible", $"'{selector}' has no box on the page to clip to.");
                }

                frame = Crop(frame, box, Scale, selector, (int)OriginX, (int)OriginY);
            }

            var png = frame.ToPng();
            string? full = null;
            if (path is not null)
            {
                full = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, png);
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteString("source", frame.Source);
            o.Writer.WriteNumber("width", frame.Width);
            o.Writer.WriteNumber("height", frame.Height);
            o.Writer.WriteNumber("bytes", png.Length);
            if (full is not null)
            {
                o.Writer.WriteString("path", full);
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish(), inline ? png : null);
        });

    private CapturedFrame TakeFrame(string source)
    {
        switch (source)
        {
            case "raster":
                return W.CaptureRasterized();
            case "gpu":
                return Gpu(() => W.CaptureGpu());
            case "window":
                return Gpu(() => W.CaptureWindow());
            default:
                try
                {
                    return W.CaptureWindow();
                }
                catch (InvalidOperationException)
                {
                    // Headless windows and machines without a GPU cannot present; the drawing is then not available either.
                }

                try
                {
                    return W.CaptureGpu();
                }
                catch (InvalidOperationException)
                {
                    return W.CaptureRasterized();
                }
        }
    }

    private static CapturedFrame Gpu(Func<CapturedFrame> take)
    {
        try
        {
            return take();
        }
        catch (InvalidOperationException ex)
        {
            throw new HarnessException("unavailable", ex.Message + " Try source 'raster', which needs no GPU or window.");
        }
    }

    private static CapturedFrame Crop(CapturedFrame frame, OneRender.Layout.Rect box, float scale, string selector, int originX, int originY)
    {
        var x0 = Math.Clamp((int)Math.Floor(box.X * scale) + originX, 0, frame.Width);
        var y0 = Math.Clamp((int)Math.Floor(box.Y * scale) + originY, 0, frame.Height);
        var x1 = Math.Clamp((int)Math.Ceiling((box.X + box.Width) * scale) + originX, 0, frame.Width);
        var y1 = Math.Clamp((int)Math.Ceiling((box.Y + box.Height) * scale) + originY, 0, frame.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            throw new HarnessException("not_visible", $"'{selector}' is outside the window.");
        }

        var w = x1 - x0;
        var h = y1 - y0;
        var pixels = new byte[checked(w * h * 4)];
        var src = frame.Rgba;
        for (var row = 0; row < h; row++)
        {
            src.Slice(((y0 + row) * frame.Width + x0) * 4, w * 4).CopyTo(pixels.AsSpan(row * w * 4, w * 4));
        }

        return new CapturedFrame(w, h, pixels, frame.Source);
    }

    // ---- control --------------------------------------------------------------------------------------------------------------------

    private Verb Wait => new("wait",
        "Runs the app until a condition holds or 'timeoutMs' passes (error 'timeout' with what was last seen). With 'selector': until it is present (default), absent, visible, hidden, focused, enabled or disabled; with 'text' the element's text must equal it, with 'textContains' contain it. Without a selector, 'text'/'textContains' test the whole page text. With only 'ms' it just lets the app run that long (transitions, timers).",
        Schema(Props(
            SelectorProp,
            IndexProp,
            OneOf("until", "The element state to wait for (default present).", "present", "absent", "visible", "hidden", "focused", "enabled", "disabled"),
            Prop("text", "string", "The text must equal this."),
            Prop("textContains", "string", "The text must contain this."),
            Prop("ms", "integer", "Just run the app this many milliseconds.", ",\"minimum\":0,\"maximum\":600000"),
            Prop("timeoutMs", "integer", "Give up after this long (default 5000).", ",\"minimum\":0,\"maximum\":600000"))), false,
        a =>
        {
            var selector = a.String("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var until = a.Choice("until", "present", "absent", "visible", "hidden", "focused", "enabled", "disabled");
            var text = a.String("text");
            var contains = a.String("textContains");
            var ms = a.Int("ms", 0, 600000);
            var timeout = a.Int("timeoutMs", 0, 600000) ?? 5000;
            var clock = Stopwatch.StartNew();
            if (ms is { } sleep)
            {
                if (selector is not null || text is not null || contains is not null || until is not null)
                {
                    throw HarnessException.Invalid("'ms' runs the app for a while and cannot be combined with a condition.");
                }

                while (clock.ElapsedMilliseconds < sleep && !_host.IsClosed)
                {
                    _host.Step((int)Math.Min(10, sleep - clock.ElapsedMilliseconds));
                }

                return Waited(clock, "ran");
            }

            if (selector is null && text is null && contains is null)
            {
                throw HarnessException.Invalid("'wait' needs 'selector', 'text', 'textContains' or 'ms'.");
            }

            if (selector is null && until is not null)
            {
                throw HarnessException.Invalid("'until' needs a 'selector'.");
            }

            string seen;
            while (true)
            {
                seen = Check(selector, index, until ?? "present", text, contains, out var ok);
                if (ok)
                {
                    return Waited(clock, "matched");
                }

                if (clock.ElapsedMilliseconds >= timeout || _host.IsClosed)
                {
                    throw new HarnessException("timeout", $"After {clock.ElapsedMilliseconds} ms: {seen}");
                }

                _host.Step((int)Math.Min(10, Math.Max(1, timeout - clock.ElapsedMilliseconds)));
            }
        });

    private static VerbResult Waited(Stopwatch clock, string what)
    {
        using var o = new JsonOut();
        o.Writer.WriteStartObject();
        o.Writer.WriteString("result", what);
        o.Writer.WriteNumber("elapsedMs", clock.ElapsedMilliseconds);
        o.Writer.WriteEndObject();
        return new VerbResult(o.Finish());
    }

    // One look at the condition. Returns what was seen, for the timeout message.
    private string Check(string? selector, int index, string until, string? text, string? contains, out bool ok)
    {
        string actual;
        if (selector is null)
        {
            var body = Page.Page.Document.Root.QuerySelector("body");
            actual = body.IsNull ? string.Empty : TextOf(body);
            ok = TextMatches(actual, text, contains);
            return $"page text is '{Clip(actual, 300)}'.";
        }

        var all = FindAll(selector);
        if (until == "absent")
        {
            ok = all.Count == 0;
            return $"'{selector}' matches {all.Count} element(s).";
        }

        if (index >= all.Count)
        {
            ok = false;
            return $"'{selector}' matches {all.Count} element(s) (wanted index {index}).";
        }

        var el = all[index];
        actual = TextOf(el);
        var state = until switch
        {
            "visible" => IsVisible(el),
            "hidden" => !IsVisible(el),
            "focused" => Page.FocusedElement == el,
            "enabled" => !el.HasAttribute("disabled"),
            "disabled" => el.HasAttribute("disabled"),
            _ => true,
        };
        ok = state && TextMatches(actual, text, contains);
        return $"'{selector}' is {Describe(el)}, until={until} is {(state ? "met" : "not met")}, text is '{Clip(actual, 300)}'.";
    }

    private static bool TextMatches(string actual, string? text, string? contains) =>
        (text is null || string.Equals(actual, text, StringComparison.Ordinal)) && (contains is null || actual.Contains(contains, StringComparison.Ordinal));

    private Verb Resize => new("resize",
        "Asks the window to take a new size in window pixels (physical pixels, not logical units: a window of 960 logical units on a scale-2 display is 1920 pixels) and runs the app until it has (up to a second). The page lays out again at the new size.",
        Schema(Props(
            Prop("width", "integer", "New width.", ",\"minimum\":1,\"maximum\":16384"),
            Prop("height", "integer", "New height.", ",\"minimum\":1,\"maximum\":16384"),
            Prop("id", "integer", "Window id (default the first window).")), "\"width\",\"height\""), true,
        a =>
        {
            var width = a.Int("width", 1, 16384) ?? throw HarnessException.Invalid("'resize' needs 'width'.");
            var height = a.Int("height", 1, 16384) ?? throw HarnessException.Invalid("'resize' needs 'height'.");
            var window = WindowArg(a);
            window.RequestSize(width, height);
            var clock = Stopwatch.StartNew();
            while ((window.Width != width || window.Height != height) && clock.ElapsedMilliseconds < 1000)
            {
                _host.Step(10);
            }

            Settle();
            using var o = new JsonOut();
            WriteWindow(o.Writer, window);
            return new VerbResult(o.Finish());
        });

    private OnePlatform.Window WindowArg(HarnessArgs a)
    {
        var id = a.Int("id", 0, int.MaxValue);
        var windows = _host.Platform.Windows;
        var window = id is { } i ? windows.FirstOrDefault(w => w.Id == i) : windows.FirstOrDefault(w => !w.IsClosed);
        return window ?? throw new HarnessException("no_window", id is null ? "The app has no open window." : $"No window has id {id}. Call 'windows' to list them.");
    }

    private Verb CloseWindow => new("close_window",
        "Closes a window as the close button does (default the first one). Closing the last window ends the app.",
        Schema(Prop("id", "integer", "Window id (default the first window).")), true,
        a =>
        {
            var window = WindowArg(a);
            window.Close();
            Settle();
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("closed", true);
            o.Writer.WriteBoolean("appClosed", _host.IsClosed);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb KeepAbove => new("keep_above",
        "Reads, and with 'value' sets, whether the window is kept above ordinary windows. Returns {keepAbove, canKeepAbove, pending}; 'pending' is true while "
        + "a request waits for the window to be shown. Errors: unavailable (the window system cannot do it here).",
        Schema(Prop("value", "boolean", "True to keep the window on top, false to stack it normally; omit to only read.")), true,
        a =>
        {
            var window = W;
            if (a.Bool("value") is { } wanted)
            {
                try
                {
                    window.KeepAbove = wanted;
                }
                catch (KeepAboveUnavailableException ex)
                {
                    throw new HarnessException("unavailable", ex.Message);
                }

                Settle();
            }

            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("keepAbove", window.KeepAbove);
            o.Writer.WriteBoolean("canKeepAbove", window.CanKeepAbove);
            o.Writer.WriteBoolean("pending", window.KeepAbovePending);
            if (window.KeepAboveFailure is { } failure)
            {
                o.Writer.WriteString("failure", failure.Message);
            }

            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb GpuSimulateLoss => new("gpu_simulate_loss",
        "Marks the window's GPU device lost, as a driver reset would, then runs the app so the window's next frame fails on the GPU and the window falls back to the CPU presenter. "
        + "Returns {before, after}, each {presenter, reason, detail?}. The device is shared, so every window of the app falls back as it next draws. "
        + "Errors: unavailable (the window is already on the CPU presenter; the message names the reason).",
        Schema(string.Empty), true,
        a =>
        {
            var window = W;
            if (window.GpuDevice is not { } device)
            {
                var now = window.Presenter;
                throw new HarnessException("unavailable", "This window is drawn on the " + now.Kind.ToString().ToLowerInvariant() + " presenter (" + now.Reason + (now.Detail is null ? "" : ": " + now.Detail) + "), so there is no GPU device to lose.");
            }

            var before = window.Presenter;
            device.SimulateLoss();
            window.Invalidate();
            Settle();
            var after = window.Presenter;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            WritePresenter(w, "before", before);
            WritePresenter(w, "after", after);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private static void WritePresenter(Utf8JsonWriter w, string name, PresenterStatus status)
    {
        w.WriteStartObject(name);
        w.WriteString("presenter", status.Kind.ToString().ToLowerInvariant());
        w.WriteString("reason", status.Reason.ToString());
        if (status.Detail is not null)
        {
            w.WriteString("detail", status.Detail);
        }

        w.WriteEndObject();
    }

    private Verb Quit => new("quit",
        "Asks the app to quit, as the OS's quit request does. The reply is sent before the process exits.",
        Schema(string.Empty), true,
        a =>
        {
            _host.Platform.RequestQuit();
            Settle();
            using var o = new JsonOut();
            o.Writer.WriteStartObject();
            o.Writer.WriteBoolean("quitting", true);
            o.Writer.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
