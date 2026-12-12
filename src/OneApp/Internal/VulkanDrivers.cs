using System.Text.Json;
using OnePlatform;

namespace OneApp;

/// <summary>
/// Keeps the Vulkan loader from mapping drivers the machine cannot use. The loader opens every installed driver (an ICD) when the first
/// instance is made, and a software driver drags in the compiler runtime with it (about 40 MB of resident memory); the app then picks one adapter and
/// the rest stay mapped. Telling the loader which driver files to use, through its documented environment, before the first instance, avoids that.
/// </summary>
internal static class VulkanDrivers
{
    internal const uint Nvidia = 0x10de;
    internal const uint Amd = 0x1002;
    internal const uint Intel = 0x8086;

    // The variables that already say which drivers to use; when any is set the user (or a tool) has chosen and nothing here changes it.
    private static readonly string[] UserChoice =
        ["VK_DRIVER_FILES", "VK_ICD_FILENAMES", "VK_ADD_DRIVER_FILES", "VK_LOADER_DRIVERS_SELECT", "VK_LOADER_DRIVERS_DISABLE", "ONEGPU_ADAPTER", "ONEGPU_VULKAN_LIBRARY"];

    /// <summary>One installed driver: its manifest file and the library the manifest names.</summary>
    internal readonly record struct Manifest(string Path, string Library);

    /// <summary>
    /// Runs <paramref name="create"/> (which makes the GPU device) with the loader told to use only the driver of the machine's best GPU, then puts
    /// the environment back so programs the app starts do not inherit it. Does nothing off Linux, when the user chose drivers, or when no
    /// installed driver matches a GPU in the machine (a virtual machine with only a software driver keeps it).
    /// </summary>
    internal static T WithDriversChosen<T>(Func<T> create)
    {
        string[]? files = null;
        if (OperatingSystem.IsLinux() && !OnePlatform.RunningOn.Android && !Array.Exists(UserChoice, n => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(n))))
        {
            try
            {
                files = Choose(PresentVendors(), InstalledManifests());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // An unreadable folder or a broken manifest: let the loader look at everything, as it did before.
            }
        }

        if (files is null)
        {
            return create();
        }

        return RunWithFallback(create, files, EglVendorFile(files));
    }

    private static readonly HashSet<string> s_failedChoices = [];

    /// <summary>
    /// Tries <paramref name="create"/> with the chosen drivers; when they cannot make a device (an NVIDIA driver on a machine where its GPU is
    /// not usable, say) it tries again with the loader's own choice, which can reach a software driver. A choice that failed is not tried again
    /// in this process: each try maps and unmaps the driver. Callers hold <see cref="GpuDevices"/>' lock.
    /// </summary>
    internal static T RunWithFallback<T>(Func<T> create, string[] files, string? eglVendorFile)
    {
        var key = string.Join(':', files);
        lock (s_failedChoices)
        {
            if (s_failedChoices.Contains(key))
            {
                return create();
            }
        }

        try
        {
            return Run(create, files, eglVendorFile);
        }
        catch (Exception ex) when (ex is RecursiveAI.OneGpu.GpuException or DllNotFoundException or EntryPointNotFoundException)
        {
            lock (s_failedChoices)
            {
                s_failedChoices.Add(key);
            }

            return create();
        }
    }

    // Sets the loader variables (and the EGL vendor one only when a file was chosen, so a value the user set is never touched), runs, and removes what it set.
    internal static T Run<T>(Func<T> create, string[] files, string? eglVendorFile)
    {
        // The variables are the process's, so two hosts starting together would put them back under each other's loader.
        lock (s_environment)
        {
            return RunLocked(create, files, eglVendorFile);
        }
    }

    private static readonly object s_environment = new();

    private static T RunLocked<T>(Func<T> create, string[] files, string? eglVendorFile)
    {
        var list = string.Join(':', files);
        NativeEnvironment.Set("VK_DRIVER_FILES", list);
        NativeEnvironment.Set("VK_ICD_FILENAMES", list);
        if (eglVendorFile is not null)
        {
            NativeEnvironment.Set("__EGL_VENDOR_LIBRARY_FILENAMES", eglVendorFile);
        }

        try
        {
            return create();
        }
        finally
        {
            NativeEnvironment.Set("VK_DRIVER_FILES", null);
            NativeEnvironment.Set("VK_ICD_FILENAMES", null);
            if (eglVendorFile is not null)
            {
                NativeEnvironment.Set("__EGL_VENDOR_LIBRARY_FILENAMES", null);
            }
        }
    }

    /// <summary>
    /// The NVIDIA driver, when no X display answers, opens the EGL dispatch library while it starts, and that library loads every installed EGL
    /// vendor, Mesa's among them, with the compiler runtime behind it (about 42 MB resident). When the chosen driver is NVIDIA's, this returns the
    /// path of NVIDIA's own EGL vendor file so only that one is loaded. Null (change nothing) for other drivers, when the user already chose
    /// EGL vendors, or when no such file is installed.
    /// </summary>
    /// <param name="chosen">The driver manifests chosen for the Vulkan loader.</param>
    internal static string? EglVendorFile(IEnumerable<string> chosen) =>
        EglVendorFile(chosen, ["/etc/glvnd/egl_vendor.d", "/usr/share/glvnd/egl_vendor.d", "/usr/local/share/glvnd/egl_vendor.d"]);

    internal static string? EglVendorFile(IEnumerable<string> chosen, IEnumerable<string> folders)
    {
        if (!chosen.Any(f => System.IO.Path.GetFileName(f).Contains("nvidia", StringComparison.OrdinalIgnoreCase))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("__EGL_VENDOR_LIBRARY_FILENAMES"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("__EGL_VENDOR_LIBRARY_DIRS")))
        {
            return null;
        }

        foreach (var dir in folders)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(dir, "*.json").Order(StringComparer.Ordinal))
            {
                if (System.IO.Path.GetFileName(file).Contains("nvidia", StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Picks the driver manifests to give the loader: those of the best GPU vendor present (NVIDIA, then AMD, then Intel, then any other), plus
    /// manifests that name no vendor we know, which are kept so nothing unfamiliar is lost. Null when no manifest matches a present vendor.
    /// </summary>
    /// <param name="vendors">PCI vendor ids of the machine's GPUs.</param>
    /// <param name="manifests">The installed drivers.</param>
    internal static string[]? Choose(IReadOnlyCollection<uint> vendors, IReadOnlyList<Manifest> manifests)
    {
        var order = new List<uint> { Nvidia, Amd, Intel };
        foreach (var v in vendors)
        {
            if (!order.Contains(v))
            {
                order.Add(v);
            }
        }

        foreach (var vendor in order)
        {
            if (!vendors.Contains(vendor))
            {
                continue;
            }

            var own = manifests.Where(m => VendorOf(m) == vendor).ToList();
            if (vendor == Nvidia && own.Exists(m => Contains(m, "nvidia_icd") || Contains(m, "libGLX_nvidia")))
            {
                // The vendor's own driver wins over the open one when both are installed.
                own = own.Where(m => Contains(m, "nvidia_icd") || Contains(m, "libGLX_nvidia")).ToList();
            }

            if (own.Count == 0)
            {
                continue;
            }

            var unknown = manifests.Where(m => VendorOf(m) == 0 && !IsSoftware(m)).Select(m => m.Path);
            return [.. own.Select(m => m.Path).Concat(unknown).Distinct()];
        }

        return null;
    }

    private static bool Contains(Manifest m, string text) =>
        System.IO.Path.GetFileName(m.Path).Contains(text, StringComparison.OrdinalIgnoreCase) || m.Library.Contains(text, StringComparison.OrdinalIgnoreCase);

    private static bool IsSoftware(Manifest m) => Contains(m, "lvp") || Contains(m, "lavapipe") || Contains(m, "llvmpipe") || Contains(m, "swrast");

    // The vendor a manifest belongs to by its file and library names (Mesa and vendor driver names), or 0 when it is not one we can tell apart.
    private static uint VendorOf(Manifest m)
    {
        foreach (var (id, names) in Drivers)
        {
            foreach (var name in names)
            {
                if (Contains(m, name))
                {
                    return id;
                }
            }
        }

        return 0;
    }

    private static readonly (uint Id, string[] Names)[] Drivers =
    [
        (Nvidia, ["nvidia", "nouveau", "nvk"]),
        (Amd, ["radeon", "radv", "amdvlk", "amdgpu"]),
        (Intel, ["intel"]),
        (0x1af4, ["virtio", "gfxstream"]),
        (0x106b, ["asahi"]),
        (0x5143, ["freedreno", "turnip"]),
        (0x13b5, ["panfrost", "panvk"]),
        (0x14e4, ["broadcom", "v3dv"]),
        (0x1010, ["powervr"]),
    ];

    private static List<uint> PresentVendors()
    {
        var found = new List<uint>();
        const string drm = "/sys/class/drm";
        if (Directory.Exists(drm))
        {
            foreach (var card in Directory.EnumerateDirectories(drm, "card*"))
            {
                // card0, card1: the GPUs. card0-DP-1 and the like are connectors.
                if (Path.GetFileName(card).Contains('-'))
                {
                    continue;
                }

                var file = Path.Combine(card, "device", "vendor");
                if (File.Exists(file) && uint.TryParse(File.ReadAllText(file).Trim().AsSpan().TrimStart("0x"), System.Globalization.NumberStyles.HexNumber, null, out var id) && !found.Contains(id))
                {
                    found.Add(id);
                }
            }
        }

        // The proprietary NVIDIA driver without a display node (compute-only, or before the display driver loaded).
        if (!found.Contains(Nvidia) && Directory.Exists("/proc/driver/nvidia"))
        {
            found.Add(Nvidia);
        }

        return found;
    }

    private static List<Manifest> InstalledManifests()
    {
        // The loader's search order for driver manifests (Khronos loader documentation, "Driver Discovery on Linux").
        var home = Environment.GetEnvironmentVariable("HOME");
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : home is null ? null : Path.Combine(home, ".config");
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d ? d : home is null ? null : Path.Combine(home, ".local", "share");
        var dirs = new List<string>();
        void Add(string? root) { if (root is not null) { dirs.Add(Path.Combine(root, "vulkan", "icd.d")); } }
        Add(config);
        foreach (var x in (Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS") is { Length: > 0 } xc ? xc : "/etc/xdg").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            Add(x);
        }

        dirs.Add("/etc/vulkan/icd.d");
        Add(data);
        foreach (var x in (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } xd ? xd : "/usr/local/share:/usr/share").Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            Add(x);
        }

        var list = new List<Manifest>();
        foreach (var dir in dirs.Distinct())
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(dir, "*.json").Order(StringComparer.Ordinal))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var lib = doc.RootElement.TryGetProperty("ICD", out var icd) && icd.TryGetProperty("library_path", out var p) && p.GetString() is { } s ? s : "";
                list.Add(new Manifest(file, lib));
            }
        }

        return list;
    }
}
