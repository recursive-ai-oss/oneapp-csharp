using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

// AxProbe <pid> <step>...
//
// Reads and operates another process through the AXUIElement API, as a screen reader does. The program running it needs the Accessibility permission.
// It touches only the pid it is given. Steps run in order:
//
//   tree                 print the application's windows as a tree (role, subrole, label, value, frame, identifier, actions)
//   watch                start listening for the notifications below on every element of the tree as it is now
//   press:<label>        (a label may be AXRole/label to match only that role, as AXTextField/Name) AXPress the first element whose label, title or value is <label> (an exact match); #<id> matches the AXIdentifier instead
//   set:<label>=<text>   set AXValue of that element
//   focus:<label>        set AXFocused on that element
//   inc:<label> | dec:<label>   AXIncrement or AXDecrement it
//   show:<label>         print the element's role, value, label, checked state and focus
//   hit:<label>          hit test at the centre of the element's frame and print what is found there
//   focused              print the application's focused element
//   wait:<seconds>       run the run loop, delivering notifications
//   notes                print the notifications received so far
//   kids:<label>         print how many children the element has and how long asking took (milliseconds, all of them, whatever AXPROBE_FANOUT says)
//   rows:<label>         read a table the way a screen reader does: how many AXRows it counts, AXColumns, AXVisibleRows, and by ranges the first and last rows with their cells (how long each took)
//   front                make the app frontmost and raise its first window (AXFrontmost, AXRaise)
//   type:<text>          type the text with real key events, only while the app is frontmost (nothing is typed otherwise)
//
// AXPROBE_FANOUT=<n> looks at only the first and last n children of each element, for pages with too many rows to walk.
if (args.Length < 2 || !int.TryParse(args[0], CultureInfo.InvariantCulture, out var pid))
{
    Console.Error.WriteLine("usage: AxProbe <pid> <step>... (see the comment at the top of Program.cs)");
    return 2;
}

var ax = new Ax(pid);
return ax.Run(args.Skip(1));

internal sealed unsafe partial class Ax
{
    private const string AS = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const uint Utf8 = 0x08000100;

    [LibraryImport(AS)] private static partial byte AXIsProcessTrusted();
    [LibraryImport(AS)] private static partial nint AXUIElementCreateApplication(int pid);
    [LibraryImport(AS)] private static partial int AXUIElementCopyAttributeValue(nint el, nint attr, out nint value);
    [LibraryImport(AS)] private static partial int AXUIElementSetAttributeValue(nint el, nint attr, nint value);
    [LibraryImport(AS)] private static partial int AXUIElementGetAttributeValueCount(nint el, nint attr, out nint count);
    [LibraryImport(AS)] private static partial int AXUIElementCopyAttributeValues(nint el, nint attr, nint index, nint maxValues, out nint values);
    [LibraryImport(AS)] private static partial int AXUIElementCopyActionNames(nint el, out nint names);
    [LibraryImport(AS)] private static partial int AXUIElementPerformAction(nint el, nint action);
    [LibraryImport(AS)] private static partial int AXUIElementCopyElementAtPosition(nint app, float x, float y, out nint el);
    [LibraryImport(AS)] private static partial byte AXValueGetValue(nint v, int type, double* outp);
    [LibraryImport(AS)] private static partial int AXObserverCreate(int pid, delegate* unmanaged<nint, nint, nint, nint, void> cb, out nint obs);
    [LibraryImport(AS)] private static partial int AXObserverAddNotification(nint obs, nint el, nint note, nint refcon);
    [LibraryImport(AS)] private static partial nint AXObserverGetRunLoopSource(nint obs);
    [LibraryImport(AS)] private static partial nint CGEventCreateKeyboardEvent(nint source, ushort key, byte down);
    [LibraryImport(AS)] private static partial void CGEventKeyboardSetUnicodeString(nint ev, nint length, ushort* chars);
    [LibraryImport(AS)] private static partial void CGEventPost(uint tap, nint ev);
    [LibraryImport(CF)] private static partial void CFRelease(nint o);
    [LibraryImport(CF)] private static partial nint CFStringCreateWithCString(nint alloc, byte* s, uint enc);
    [LibraryImport(CF)] private static partial byte CFStringGetCString(nint s, byte* buf, nint size, uint enc);
    [LibraryImport(CF)] private static partial nint CFGetTypeID(nint o);
    [LibraryImport(CF)] private static partial nint CFStringGetTypeID();
    [LibraryImport(CF)] private static partial nint CFArrayGetTypeID();
    [LibraryImport(CF)] private static partial nint CFNumberGetTypeID();
    [LibraryImport(CF)] private static partial nint CFBooleanGetTypeID();
    [LibraryImport(CF)] private static partial byte CFBooleanGetValue(nint b);
    [LibraryImport(CF)] private static partial nint CFArrayGetCount(nint a);
    [LibraryImport(CF)] private static partial nint CFArrayGetValueAtIndex(nint a, nint i);
    [LibraryImport(CF)] private static partial byte CFNumberGetValue(nint n, int type, double* outp);
    [LibraryImport(CF)] private static partial nint CFNumberCreate(nint alloc, int type, long* v);
    [LibraryImport(CF)] private static partial nint CFRunLoopGetCurrent();
    [LibraryImport(CF)] private static partial void CFRunLoopAddSource(nint rl, nint src, nint mode);
    [LibraryImport(CF)] private static partial int CFRunLoopRunInMode(nint mode, double seconds, byte returnAfterHandled);

    private static readonly List<string> Seen = [];
    private static readonly string[] Notifications =
    [
        "AXValueChanged", "AXTitleChanged", "AXFocusedUIElementChanged", "AXLayoutChanged", "AXSelectedTextChanged", "AXSelectedChildrenChanged",
        "AXRowExpanded", "AXRowCollapsed", "AXAnnouncementRequested",
    ];

    private readonly int _pid;
    private readonly nint _app;
    private readonly nint _mode;
    private nint _observer;

    public Ax(int pid)
    {
        _pid = pid;
        _mode = S("kCFRunLoopDefaultMode");
        _app = AXUIElementCreateApplication(pid);
    }

    public int Run(IEnumerable<string> steps)
    {
        var trusted = AXIsProcessTrusted() != 0;
        Console.WriteLine("AXIsProcessTrusted=" + trusted);
        if (!trusted)
        {
            Console.Error.WriteLine("This program may not use the Accessibility API.");
            return 3;
        }

        var failed = 0;
        foreach (var step in steps)
        {
            var colon = step.IndexOf(':', StringComparison.Ordinal);
            var verb = colon < 0 ? step : step[..colon];
            var arg = colon < 0 ? "" : step[(colon + 1)..];
            Console.WriteLine("== " + step);
            try
            {
                failed += Step(verb, arg) ? 0 : 1;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("   FAILED: " + ex.Message);
                failed++;
            }
        }

        return failed == 0 ? 0 : 1;
    }

    private bool Step(string verb, string arg)
    {
        switch (verb)
        {
            case "tree":
                foreach (var w in Windows())
                {
                    Print(w, 0);
                }

                return true;
            case "watch":
                Watch();
                return true;
            case "press":
                var element = Find(arg);
                var pressClock = System.Diagnostics.Stopwatch.StartNew();
                var pressed = Report(AXUIElementPerformAction(element, S("AXPress")));
                Console.WriteLine($"   the app took {pressClock.Elapsed.TotalMilliseconds:0} ms to answer");
                return pressed;
            case "inc":
                return Report(AXUIElementPerformAction(Find(arg), S("AXIncrement")));
            case "dec":
                return Report(AXUIElementPerformAction(Find(arg), S("AXDecrement")));
            case "set":
                var eq = arg.IndexOf('=', StringComparison.Ordinal);
                return Report(AXUIElementSetAttributeValue(Find(arg[..eq]), S("AXValue"), S(arg[(eq + 1)..])));
            case "focus":
                long one = 1;
                return Report(AXUIElementSetAttributeValue(Find(arg), S("AXFocused"), CFNumberCreate(0, 4, &one)));
            case "show":
                Show(Find(arg));
                return true;
            case "hit":
                var f = Frame(Find(arg));
                var status = AXUIElementCopyElementAtPosition(_app, (float)(f.X + f.W / 2), (float)(f.Y + f.H / 2), out var el);
                Console.WriteLine($"   status={status} at ({f.X + f.W / 2:0},{f.Y + f.H / 2:0})");
                if (status == 0)
                {
                    Show(el);
                }

                return status == 0;
            case "focused":
                Show(Attr(_app, "AXFocusedUIElement"));
                return true;
            case "wait":
                Pump(double.Parse(arg, CultureInfo.InvariantCulture));
                return true;
            case "kids":
                var target = Find(arg);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var code = AXUIElementCopyAttributeValue(target, S("AXChildren"), out var all);
                Console.WriteLine($"   children={(all != 0 && CFGetTypeID(all) == CFArrayGetTypeID() ? CFArrayGetCount(all) : -1)} status={code} in {clock.Elapsed.TotalMilliseconds:0} ms");
                return all != 0;
            case "rows":
                return Rows(Find(arg));
            case "front":
                var fr = AXUIElementSetAttributeValue(_app, S("AXFrontmost"), CFBooleanTrue());
                foreach (var w in Windows().Take(1))
                {
                    _ = AXUIElementPerformAction(w, S("AXRaise"));
                }

                Pump(1);
                Console.WriteLine("   frontmost=" + Describe(Attr(_app, "AXFrontmost")));
                return Report(fr);
            case "type":
                if (Describe(Attr(_app, "AXFrontmost")) != "true")
                {
                    Console.WriteLine("   the app is not frontmost; nothing typed");
                    return false;
                }

                foreach (var ch in arg)
                {
                    var u = (ushort)ch;
                    foreach (byte down in (ReadOnlySpan<byte>)[1, 0])
                    {
                        var ev = CGEventCreateKeyboardEvent(0, 0, down);
                        CGEventKeyboardSetUnicodeString(ev, 1, &u);
                        CGEventPost(0, ev);
                        CFRelease(ev);
                    }

                    Pump(0.15);
                }

                Pump(1);
                return true;
            case "notes":
                Console.WriteLine(Seen.Count == 0 ? "   none" : string.Join(Environment.NewLine, Seen.Select(s => "   " + s)));
                return true;
            default:
                throw new InvalidOperationException("unknown step " + verb);
        }
    }

    // The ranged reads a client uses on a table too big to list: counts first, then a few rows and their cells by position.
    private static bool Rows(nint table)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string Count(string attr)
        {
            clock.Restart();
            var code = AXUIElementGetAttributeValueCount(table, S(attr), out var n);
            return $"{attr}={(code == 0 ? n.ToString(CultureInfo.InvariantCulture) : "error " + code)} ({clock.Elapsed.TotalMilliseconds:0.0} ms)";
        }

        Console.WriteLine("   " + Count("AXRows") + " " + Count("AXColumns") + " " + Count("AXVisibleRows") + " " + Count("AXChildren"));
        Console.WriteLine($"   AXRowCount={Describe(Attr(table, "AXRowCount"))} AXColumnCount={Describe(Attr(table, "AXColumnCount"))}");
        if (AXUIElementGetAttributeValueCount(table, S("AXRows"), out var rows) != 0 || rows == 0)
        {
            return false;
        }

        var ok = true;
        foreach (var at in new[] { 0, 1, rows / 2, rows - 2, rows - 1 }.Distinct().Where(i => i >= 0 && i < rows))
        {
            clock.Restart();
            var code = AXUIElementCopyAttributeValues(table, S("AXRows"), at, 1, out var list);
            if (code != 0 || list == 0 || CFArrayGetCount(list) == 0)
            {
                Console.WriteLine($"   row {at}: error {code}");
                ok = false;
                continue;
            }

            var row = CFArrayGetValueAtIndex(list, 0);
            var took = clock.Elapsed.TotalMilliseconds;
            var cellCode = AXUIElementCopyAttributeValues(row, S("AXChildren"), 1, 1, out var cells);
            var cell = cellCode == 0 && cells != 0 && CFArrayGetCount(cells) > 0 ? CFArrayGetValueAtIndex(cells, 0) : 0;
            Console.WriteLine($"   row {at}: role={Str(Attr(row, "AXRole"))} AXIndex={Describe(Attr(row, "AXIndex"))} in {took:0.0} ms; second cell role={(cell == 0 ? "-" : Str(Attr(cell, "AXRole")))} title={(cell == 0 ? "-" : Describe(Attr(cell, "AXTitle")))} value={(cell == 0 ? "-" : Describe(Attr(cell, "AXValue")))} rows={(cell == 0 ? "-" : Describe(Attr(cell, "AXRowIndexRange")))}");
        }

        return ok;
    }

    private static bool Report(int status)
    {
        Console.WriteLine("   result=" + (status == 0 ? "ok" : "error " + status));
        return status == 0;
    }

    private static void Show(nint el)
    {
        if (el == 0)
        {
            Console.WriteLine("   (nothing)");
            return;
        }

        Console.WriteLine($"   role={Str(Attr(el, "AXRole"))} subrole={Str(Attr(el, "AXSubrole")) ?? "-"} label={Describe(Attr(el, "AXDescription"))} title={Describe(Attr(el, "AXTitle"))} value={Describe(Attr(el, "AXValue"))} focused={Describe(Attr(el, "AXFocused"))} enabled={Describe(Attr(el, "AXEnabled"))} id={Str(Attr(el, "AXIdentifier"))}");
    }

    private List<nint> Windows()
    {
        var list = new List<nint>();
        var a = Attr(_app, "AXWindows");
        if (a != 0 && CFGetTypeID(a) == CFArrayGetTypeID())
        {
            for (nint i = 0, n = CFArrayGetCount(a); i < n; i++)
            {
                list.Add(CFArrayGetValueAtIndex(a, i));
            }
        }

        return list;
    }

    private nint Find(string label)
    {
        foreach (var w in Windows())
        {
            if (FindIn(w, label) is var el and not 0)
            {
                return el;
            }
        }

        throw new InvalidOperationException("no element labelled '" + label + "'");
    }

    private static nint FindIn(nint el, string label)
    {
        // "AXTextField/Name" matches only an element of that role.
        if (label.StartsWith("AX", StringComparison.Ordinal) && label.IndexOf('/', StringComparison.Ordinal) is var slash and > 0)
        {
            if (Str(Attr(el, "AXRole")) == label[..slash] && FindIn(el, label[(slash + 1)..], matchOnly: true))
            {
                return el;
            }

            foreach (var k in Kids(el))
            {
                if (FindIn(k, label) is var hit and not 0)
                {
                    return hit;
                }
            }

            return 0;
        }

        var matches = label.StartsWith('#')
            ? Str(Attr(el, "AXIdentifier")) == label[1..]
            : Str(Attr(el, "AXDescription")) == label || Str(Attr(el, "AXTitle")) == label || Str(Attr(el, "AXValue")) == label;
        if (matches)
        {
            return el;
        }

        foreach (var k in Kids(el))
        {
            if (FindIn(k, label) is var hit and not 0)
            {
                return hit;
            }
        }

        return 0;
    }

    private static bool FindIn(nint el, string label, bool matchOnly) =>
        Str(Attr(el, "AXDescription")) == label || Str(Attr(el, "AXTitle")) == label || Str(Attr(el, "AXValue")) == label;

    private void Watch()
    {
        if (_observer == 0)
        {
            _ = AXObserverCreate(_pid, &OnNotification, out _observer);
            CFRunLoopAddSource(CFRunLoopGetCurrent(), AXObserverGetRunLoopSource(_observer), _mode);
        }

        var count = 0;
        foreach (var w in Windows())
        {
            count += WatchAll(w);
        }

        _ = AXObserverAddNotification(_observer, _app, S("AXFocusedUIElementChanged"), 0);
        Console.WriteLine("   watching " + count + " elements");
    }

    private int WatchAll(nint el)
    {
        foreach (var n in Notifications)
        {
            _ = AXObserverAddNotification(_observer, el, S(n), 0);
        }

        var count = 1;
        foreach (var k in Kids(el))
        {
            count += WatchAll(k);
        }

        return count;
    }

    private static void Print(nint el, int depth)
    {
        var f = Frame(el);
        Console.WriteLine($"{new string(' ', depth * 2)}{Str(Attr(el, "AXRole"))}/{Str(Attr(el, "AXSubrole")) ?? "-"} label={Describe(Attr(el, "AXDescription"))} value={Describe(Attr(el, "AXValue"))} frame=({f.X:0},{f.Y:0},{f.W:0},{f.H:0}) id={Str(Attr(el, "AXIdentifier")) ?? ""} actions=[{Actions(el)}]{Extras(el)}");
        foreach (var k in Kids(el))
        {
            Print(k, depth + 1);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnNotification(nint obs, nint el, nint note, nint refcon) =>
        Seen.Add(Str(note) + " on " + (Str(Attr(el, "AXIdentifier")) ?? Str(Attr(el, "AXRole")) ?? "?") + " (" + Describe(Attr(el, "AXDescription")) + ")");

    private void Pump(double seconds) => _ = CFRunLoopRunInMode(_mode, seconds, 0);

    private static nint S(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s + "\0");
        fixed (byte* p = bytes)
        {
            return CFStringCreateWithCString(0, p, Utf8);
        }
    }

    private static string? Str(nint cf)
    {
        if (cf == 0 || CFGetTypeID(cf) != CFStringGetTypeID())
        {
            return null;
        }

        var buf = stackalloc byte[4096];
        return CFStringGetCString(cf, buf, 4096, Utf8) != 0 ? Marshal.PtrToStringUTF8((nint)buf) : null;
    }

    // The attributes a screen reader reads beyond role, label and value, printed only where the element has them: its title, help text,
    // role description, heading level, placeholder, required flag, the element that titles it and a disabled state.
    private static string Extras(nint el)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (key, name) in new[] { ("title", "AXTitle"), ("help", "AXHelp"), ("roledesc", "AXRoleDescription"), ("level", "AXHeadingLevel"), ("placeholder", "AXPlaceholderValue"), ("required", "AXRequired"), ("invalid", "AXInvalid"), ("selected", "AXSelected") })
        {
            var v = Attr(el, name);
            if (v != 0 && Describe(v) is var d && d != "\"\"")
            {
                sb.Append(' ').Append(key).Append('=').Append(d);
            }
        }

        if (Attr(el, "AXEnabled") is var en && en != 0 && Describe(en) == "false")
        {
            sb.Append(" enabled=false");
        }

        if (Attr(el, "AXTitleUIElement") is var t && t != 0)
        {
            sb.Append(" titleUI=").Append(Describe(Attr(t, "AXValue")) is var tv && tv != "-" ? tv : Describe(Attr(t, "AXDescription")));
        }

        return sb.ToString();
    }

    private static nint Attr(nint el, string name) => el != 0 && AXUIElementCopyAttributeValue(el, S(name), out var v) == 0 ? v : 0;

    private static string Describe(nint v)
    {
        if (v == 0)
        {
            return "-";
        }

        if (CFGetTypeID(v) == CFStringGetTypeID())
        {
            return "\"" + Str(v) + "\"";
        }

        if (CFGetTypeID(v) == CFBooleanGetTypeID())
        {
            return CFBooleanGetValue(v) != 0 ? "true" : "false";
        }

        if (CFGetTypeID(v) == CFNumberGetTypeID())
        {
            double d;
            CFNumberGetValue(v, 13, &d);
            return d.ToString(CultureInfo.InvariantCulture);
        }

        return "<object>";
    }

    private static (double X, double Y, double W, double H) Frame(nint el)
    {
        var v = Attr(el, "AXFrame");
        var r = stackalloc double[4];
        return v != 0 && AXValueGetValue(v, 3, r) != 0 ? (r[0], r[1], r[2], r[3]) : default;
    }

    private static readonly int Fanout = int.TryParse(Environment.GetEnvironmentVariable("AXPROBE_FANOUT"), CultureInfo.InvariantCulture, out var fan) ? fan : int.MaxValue;

    private static nint CFBooleanTrue()
    {
        var h = NativeLibrary.Load(CF);
        return *(nint*)NativeLibrary.GetExport(h, "kCFBooleanTrue");
    }

    private static List<nint> Kids(nint el)
    {
        var list = new List<nint>();
        // A big element hands over only the start of AXChildren in one read, so its last children come by range, as a screen reader asks for them.
        if (Fanout < int.MaxValue && AXUIElementGetAttributeValueCount(el, S("AXChildren"), out var count) == 0 && count > 2L * Fanout)
        {
            AddRange(list, el, 0, Fanout);
            AddRange(list, el, count - Fanout, Fanout);
            return list;
        }

        var a = Attr(el, "AXChildren");
        if (a != 0 && CFGetTypeID(a) == CFArrayGetTypeID())
        {
            for (nint i = 0, n = CFArrayGetCount(a); i < n; i++)
            {
                list.Add(CFArrayGetValueAtIndex(a, i));
            }
        }

        return list;
    }

    private static void AddRange(List<nint> list, nint el, nint at, nint length)
    {
        if (AXUIElementCopyAttributeValues(el, S("AXChildren"), at, length, out var a) == 0 && a != 0)
        {
            for (nint i = 0, n = CFArrayGetCount(a); i < n; i++)
            {
                list.Add(CFArrayGetValueAtIndex(a, i));
            }
        }
    }

    private static string Actions(nint el)
    {
        if (AXUIElementCopyActionNames(el, out var names) != 0 || names == 0)
        {
            return "";
        }

        var l = new List<string>();
        for (nint i = 0, n = CFArrayGetCount(names); i < n; i++)
        {
            l.Add(Str(CFArrayGetValueAtIndex(names, i)) ?? "?");
        }

        return string.Join(",", l);
    }
}
