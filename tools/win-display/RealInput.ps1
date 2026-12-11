# Real keyboard and pointer input for the window of one process, through SendInput, so a window can be driven the way a person does it: letters
# into a focused field, an input method's composition, clicks at a point of the client area, two fingers on a touch screen. It only ever
# addresses the window of the process it is given.
#
#   . .\RealInput.ps1
#   $h = [RealInput]::Window($pid)                         the main window's handle
#   [RealInput]::Foreground($h)
#   [RealInput]::InputLanguage($h, 'E0010411')             switch that window's input language (here Microsoft IME, Japanese)
#   [RealInput]::Key(0x16)                                 VK_IME_ON; any virtual key, down then up
#   [RealInput]::Letters('nihongo')                        letters as key presses
#   [RealInput]::ClickClient($h, 120, 80)                  left click at client pixels
#   [RealInput]::Touch(...)                                see Pinch
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class RealInput
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
        [FieldOffset(8)] public MOUSEINPUT mi;
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    // Without this, Windows hands this process scaled coordinates at any display scale above 100% and every click lands off its target.
    static RealInput() { SetProcessDpiAwarenessContext(new IntPtr(-4)); }

    public static IntPtr Window(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) =>
        {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid && IsWindowVisible(h)) { var t = new StringBuilder(64); GetWindowText(h, t, 64); if (t.Length > 0) { found = h; return false; } }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("imm32.dll")] static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

    /// <summary>The input language of the window's thread, and whether its input method is open (composing mode) and its conversion mode.</summary>
    public static string ImeState(IntPtr h)
    {
        uint pid; var tid = GetWindowThreadProcessId(h, out pid);
        var ime = ImmGetDefaultIMEWnd(h);
        var open = SendMessage(ime, 0x283, (IntPtr)5, IntPtr.Zero);
        var mode = SendMessage(ime, 0x283, (IntPtr)1, IntPtr.Zero);
        return "layout " + GetKeyboardLayout(tid).ToInt64().ToString("X") + " imeOpen " + open + " conversion " + mode.ToInt64().ToString("X");
    }

    /// <summary>Opens or closes the window's input method (composing mode), as the IME on/off key does, for keyboards that do not have that key.</summary>
    public static void ImeOpen(IntPtr h, bool open)
    {
        SendMessage(ImmGetDefaultIMEWnd(h), 0x283, (IntPtr)6, (IntPtr)(open ? 1 : 0));
    }

    public static void Foreground(IntPtr h) { SetForegroundWindow(h); }

    public static string InputLanguage(IntPtr h, string klid)
    {
        var hkl = LoadKeyboardLayout(klid, 1);
        PostMessage(h, 0x0050, IntPtr.Zero, hkl); // WM_INPUTLANGCHANGEREQUEST
        return "requested " + hkl.ToInt64().ToString("X");
    }

    static void Send(params INPUT[] i) { SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(INPUT))); }

    static INPUT K(ushort vk, bool up)
    {
        var i = new INPUT { type = 1 };
        i.ki.vk = vk; i.ki.scan = (ushort)MapVirtualKey(vk, 0);
        i.ki.flags = (uint)(up ? 2 : 0);
        return i;
    }

    public static void Key(ushort vk, int holdMs = 40) { Send(K(vk, false)); System.Threading.Thread.Sleep(holdMs); Send(K(vk, true)); System.Threading.Thread.Sleep(80); }

    public static void Chord(ushort mod, ushort vk) { Send(K(mod, false)); Send(K(vk, false)); Send(K(vk, true)); Send(K(mod, true)); System.Threading.Thread.Sleep(80); }

    public static void Letters(string s) { foreach (var c in s.ToUpperInvariant()) Key((ushort)c); }

    static void Mouse(uint flags, int data = 0) { var i = new INPUT { type = 0 }; i.mi.flags = flags; i.mi.data = (uint)data; Send(i); }

    /// <summary>Left button down at a screen point, a move to another screen point (in steps, so the system's size and move loops follow), and the release.</summary>
    public static void MouseDownAt(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(80); Mouse(2); System.Threading.Thread.Sleep(80); }
    public static void MoveTo(int x, int y) { SetCursorPos(x, y); System.Threading.Thread.Sleep(30); }
    public static void MouseUp() { Mouse(4); System.Threading.Thread.Sleep(100); }

    public static string ClientToScreenPoint(IntPtr h, int x, int y)
    {
        var p = new POINT { X = x, Y = y }; ClientToScreen(h, ref p); return p.X + "," + p.Y;
    }

    public static void ClickClient(IntPtr h, int x, int y)
    {
        var p = new POINT { X = x, Y = y }; ClientToScreen(h, ref p);
        SetCursorPos(p.X, p.Y); System.Threading.Thread.Sleep(60);
        Mouse(2); System.Threading.Thread.Sleep(40); Mouse(4); System.Threading.Thread.Sleep(100);
    }

    public static string Client(IntPtr h)
    {
        RECT c, w; GetClientRect(h, out c); GetWindowRect(h, out w);
        return "client " + c.R + "x" + c.B + " window " + w.L + "," + w.T + " " + (w.R - w.L) + "x" + (w.B - w.T);
    }

    /// <summary>Visible top-level windows of the input method (candidate list, composition): class and rectangle, so a placement can be checked against the caret.</summary>
    public static string ImeWindows()
    {
        var sb = new StringBuilder();
        EnumWindows((h, l) =>
        {
            if (!IsWindowVisible(h)) return true;
            var c = new StringBuilder(128); GetClassName(h, c, 128);
            var n = c.ToString();
            if (n.IndexOf("IME", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Candidate", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("TSF", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                RECT r; GetWindowRect(h, out r);
                sb.AppendLine(n + " " + r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T));
            }
            return true;
        }, IntPtr.Zero);
        return sb.ToString();
    }

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr h, bool altTab);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    /// <summary>Brings the window to the foreground the way a system accepts from a background job: an ALT tap first, then SetForegroundWindow.</summary>
    public static bool ForegroundHard(IntPtr h)
    {
        keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero);
        SwitchToThisWindow(h, true); SetForegroundWindow(h); System.Threading.Thread.Sleep(300);
        return GetForegroundWindow() == h;
    }

    /// <summary>Every visible top-level window as "hwnd|class|pid|left,top widthxheight|title", for telling which ones an input method opened.</summary>
    public static List<string> Windows()
    {
        var l = new List<string>();
        EnumWindows((h, p) =>
        {
            if (!IsWindowVisible(h)) return true;
            var c = new StringBuilder(128); GetClassName(h, c, 128);
            var t = new StringBuilder(128); GetWindowText(h, t, 128);
            uint pid; GetWindowThreadProcessId(h, out pid);
            RECT r; GetWindowRect(h, out r);
            l.Add(h.ToInt64().ToString("X") + "|" + c + "|" + pid + "|" + r.L + "," + r.T + " " + (r.R - r.L) + "x" + (r.B - r.T) + "|" + t);
            return true;
        }, IntPtr.Zero);
        return l;
    }

    /// <summary>The window's rectangle on the screen as left,top,right,bottom.</summary>
    public static int[] WindowRect(IntPtr h) { RECT r; GetWindowRect(h, out r); return new[] { r.L, r.T, r.R, r.B }; }
    public static int[] ClientOrigin(IntPtr h) { var p = new POINT(); ClientToScreen(h, ref p); return new[] { p.X, p.Y }; }

    // ---- touch injection (Windows 8+): a synthetic touch device, two contacts for a pinch ----
    [StructLayout(LayoutKind.Sequential)]
    struct POINTER_INFO
    {
        public uint pointerType, pointerId, frameId, pointerFlags; public IntPtr sourceDevice, hwndTarget;
        public POINT ptPixelLocation, ptHimetricLocation, ptPixelLocationRaw, ptHimetricLocationRaw;
        public uint dwTime, historyCount; public int InputData; public uint dwKeyStates; public ulong PerformanceCount; public int ButtonChangeType;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct POINTER_TOUCH_INFO
    {
        public POINTER_INFO pointerInfo; public uint touchFlags, touchMask; public RECT rcContact, rcContactRaw; public uint orientation, pressure;
    }
    [DllImport("user32.dll")] static extern bool InitializeTouchInjection(uint max, uint mode);
    [DllImport("user32.dll")] static extern bool InjectTouchInput(uint count, POINTER_TOUCH_INFO[] c);

    static POINTER_TOUCH_INFO T(uint id, int x, int y, uint flags)
    {
        var t = new POINTER_TOUCH_INFO();
        t.pointerInfo.pointerType = 2; t.pointerInfo.pointerId = id; t.pointerInfo.pointerFlags = flags;
        t.pointerInfo.ptPixelLocation = new POINT { X = x, Y = y };
        t.touchMask = 1 | 2 | 4; t.orientation = 90; t.pressure = 32000;
        t.rcContact = new RECT { L = x - 2, T = y - 2, R = x + 2, B = y + 2 };
        return t;
    }

    /// <summary>Two fingers either side of a client point, moved from startDist to endDist apart (client pixels) in steps, then lifted. Returns the injection result.</summary>
    public static string Pinch(IntPtr h, int cx, int cy, int startDist, int endDist, int steps)
    {
        if (!InitializeTouchInjection(2, 1)) return "InitializeTouchInjection failed " + Marshal.GetLastWin32Error();
        var o = new POINT { X = cx, Y = cy }; ClientToScreen(h, ref o);
        const uint down = 0x10000 | 0x2 | 0x4, update = 0x20000 | 0x2 | 0x4, up = 0x40000;
        Func<int, POINT[]> at = d => new[] { new POINT { X = o.X - d / 2, Y = o.Y }, new POINT { X = o.X + d / 2, Y = o.Y } };
        var a = at(startDist);
        bool ok = InjectTouchInput(2, new[] { T(0, a[0].X, a[0].Y, down), T(1, a[1].X, a[1].Y, down) });
        if (!ok) return "InjectTouchInput failed " + Marshal.GetLastWin32Error();
        for (int s = 1; s <= steps; s++)
        {
            System.Threading.Thread.Sleep(30);
            var b = at(startDist + (endDist - startDist) * s / steps);
            InjectTouchInput(2, new[] { T(0, b[0].X, b[0].Y, update), T(1, b[1].X, b[1].Y, update) });
        }
        System.Threading.Thread.Sleep(30);
        var e = at(endDist);
        InjectTouchInput(2, new[] { T(0, e[0].X, e[0].Y, up), T(1, e[1].X, e[1].Y, up) });
        return "ok";
    }
}
'@
