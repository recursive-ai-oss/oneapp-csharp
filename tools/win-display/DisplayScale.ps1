# Reads or sets the display scale of the primary monitor for the signed-in user, the way Settings > Display > Scale does, and lists or sets the
# resolution. For checking a window at 125%, 150% or 200% without signing out. Restore the values you read first.
#
#   DisplayScale.ps1 get                 current scale, and the range the display allows
#   DisplayScale.ps1 set 150             scale in percent (100 125 150 175 200 225 250 300 350 400 450 500)
#   DisplayScale.ps1 modes               the resolutions the display offers
#   DisplayScale.ps1 mode 1920 1080      change the resolution (reverts by itself unless confirmed: the call is a test, then permanent)
param([string]$Command = 'get', [int]$A = 0, [int]$B = 0)

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Disp
{
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    // The first active path's source: adapter LUID (8 bytes) and id (4 bytes).
    static byte[] Source()
    {
        uint np, nm;
        GetDisplayConfigBufferSizes(2, out np, out nm);
        var paths = new byte[np * 72]; var modes = new byte[nm * 64];
        QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero);
        var s = new byte[12]; Array.Copy(paths, 0, s, 0, 12); return s;
    }

    static byte[] Packet(int type, int size, byte[] src)
    {
        var p = new byte[size];
        BitConverter.GetBytes(type).CopyTo(p, 0);
        BitConverter.GetBytes((uint)size).CopyTo(p, 4);
        Array.Copy(src, 0, p, 8, 12);
        return p;
    }

    /// <summary>Returns minRel, curRel, maxRel (steps from the recommended scale) as a string with the scale in percent.</summary>
    public static string Get()
    {
        var p = Packet(-3, 32, Source());
        int r = DisplayConfigGetDeviceInfo(p);
        if (r != 0) return "error " + r;
        int min = BitConverter.ToInt32(p, 20), cur = BitConverter.ToInt32(p, 24), max = BitConverter.ToInt32(p, 28);
        int rec = -min; // index of the recommended scale is -min steps from the smallest
        return string.Format("scale {0}% (steps min {1} cur {2} max {3}; range {4}%..{5}%)", Steps[rec + cur], min, cur, max, Steps[rec + min], Steps[rec + max]);
    }

    public static string Set(int percent)
    {
        var p = Packet(-3, 32, Source());
        if (DisplayConfigGetDeviceInfo(p) != 0) return "get failed";
        int min = BitConverter.ToInt32(p, 20);
        int rec = -min;
        int want = Array.IndexOf(Steps, percent);
        if (want < 0) return "not a scale step";
        var q = Packet(-4, 24, Source());
        BitConverter.GetBytes(want - rec).CopyTo(q, 20);
        int r = DisplayConfigSetDeviceInfo(q);
        return r == 0 ? Get() : "set failed " + r;
    }

    public static string Modes()
    {
        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
        var seen = new System.Collections.Generic.SortedSet<string>();
        for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++) seen.Add(dm.dmPelsWidth + "x" + dm.dmPelsHeight);
        EnumDisplaySettings(null, -1, ref dm);
        return "current " + dm.dmPelsWidth + "x" + dm.dmPelsHeight + "; offered " + string.Join(" ", seen);
    }

    public static string Mode(int w, int h)
    {
        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
        EnumDisplaySettings(null, -1, ref dm);
        dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmFields = 0x80000 | 0x100000;
        int r = ChangeDisplaySettings(ref dm, 0);
        return r == 0 ? Modes() : "change failed " + r;
    }
}
'@

switch ($Command) {
    'get' { [Disp]::Get() }
    'set' { [Disp]::Set($A) }
    'modes' { [Disp]::Modes() }
    'mode' { [Disp]::Mode($A, $B) }
}
