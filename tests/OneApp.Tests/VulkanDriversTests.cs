using System.Runtime.InteropServices;
using static OneApp.VulkanDrivers;

namespace OneApp.Tests;

/// <summary>
/// Runs alone: the driver variables are process-wide, and any test that makes a GPU device sets them for a moment, so a test that reads them
/// must not overlap one.
/// </summary>
[CollectionDefinition("Vulkan environment", DisableParallelization = true)]
public sealed class VulkanEnvironmentDefinition;

/// <summary>Which Vulkan driver manifests the loader is given: only the best present GPU's, never a software or other vendor's driver beside it.</summary>
[Collection("Vulkan environment")]
public sealed class VulkanDriversTests
{
    private static Manifest M(string file, string lib) => new("/usr/share/vulkan/icd.d/" + file, lib);

    private static readonly Manifest[] Installed =
    [
        M("lvp_icd.json", "libvulkan_lvp.so"),
        M("nvidia_icd.json", "libGLX_nvidia.so.0"),
        M("radeon_icd.json", "libvulkan_radeon.so"),
        M("intel_icd.json", "libvulkan_intel.so"),
        M("nouveau_icd.json", "libvulkan_nouveau.so"),
        M("virtio_icd.json", "libvulkan_virtio.so"),
    ];

    private static string[] Names(string[]? files) => files!.Select(Path.GetFileName).ToArray()!;

    [Fact]
    public void NvidiaPlusAnAmdIntegratedGpuMapsOnlyNvidiasOwnDriver() =>
        Assert.Equal(["nvidia_icd.json"], Names(Choose([Amd, Nvidia], Installed)));

    [Fact]
    public void AmdAloneMapsOnlyRadeonWithNoSoftwareDriver() =>
        Assert.Equal(["radeon_icd.json"], Names(Choose([Amd], Installed)));

    [Fact]
    public void IntelAloneMapsOnlyIntel() =>
        Assert.Equal(["intel_icd.json"], Names(Choose([Intel], Installed)));

    [Fact]
    public void TheOpenNvidiaDriverIsUsedWhenTheProprietaryOneIsNotInstalled() =>
        Assert.Equal(["nouveau_icd.json"], Names(Choose([Nvidia], Installed.Where(m => !m.Path.Contains("nvidia_icd")).ToArray())));

    [Fact]
    public void AMachineWithOnlyASoftwareDriverIsLeftToTheLoader()
    {
        Assert.Null(Choose([], Installed));
        Assert.Null(Choose([Nvidia], [M("lvp_icd.json", "libvulkan_lvp.so")]));
        Assert.Null(Choose([], [M("lvp_icd.json", "libvulkan_lvp.so")]));
    }

    [Fact]
    public void AnUnfamiliarDriverIsKeptBesideTheChosenOne() =>
        Assert.Equal(["nvidia_icd.json", "mystery_icd.json"], Names(Choose([Nvidia], [.. Installed, M("mystery_icd.json", "libmystery.so")])));

    [Fact]
    public void AnUnknownGpuVendorLeavesTheChoiceToTheLoader()
    {
        // A GPU no driver here is known to serve: nothing is claimed for it.
        Assert.Null(Choose([0x1234], Installed));
    }

    [Fact]
    public void ADriverChosenByTheUserIsNotChanged()
    {
        string[] names = ["ONEGPU_ADAPTER", "VK_DRIVER_FILES", "VK_ICD_FILENAMES"];
        var before = names.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            Environment.SetEnvironmentVariable("VK_DRIVER_FILES", null);
            Environment.SetEnvironmentVariable("VK_ICD_FILENAMES", null);
            Environment.SetEnvironmentVariable("ONEGPU_ADAPTER", "llvmpipe");
            Assert.Equal(7, WithDriversChosen(() => 7));
            Assert.Null(Environment.GetEnvironmentVariable("VK_DRIVER_FILES"));
            Assert.Null(Environment.GetEnvironmentVariable("VK_ICD_FILENAMES"));
        }
        finally
        {
            for (var i = 0; i < names.Length; i++)
            {
                Environment.SetEnvironmentVariable(names[i], before[i]);
            }
        }
    }

    [Fact]
    public void OnlyNvidiasEglVendorIsGivenWhenNvidiaIsChosen()
    {
        var dir = Path.Combine(Path.GetTempPath(), "egl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        const string Names = "__EGL_VENDOR_LIBRARY_FILENAMES";
        var before = Environment.GetEnvironmentVariable(Names);
        try
        {
            Environment.SetEnvironmentVariable(Names, null);
            File.WriteAllText(Path.Combine(dir, "50_mesa.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "10_nvidia.json"), "{}");
            var nvidia = new[] { "/usr/share/vulkan/icd.d/nvidia_icd.json" };
            Assert.Equal(Path.Combine(dir, "10_nvidia.json"), EglVendorFile(nvidia, [dir]));
            Assert.Null(EglVendorFile(["/usr/share/vulkan/icd.d/radeon_icd.json"], [dir]));
            Assert.Null(EglVendorFile(nvidia, [Path.Combine(dir, "missing")]));
            Environment.SetEnvironmentVariable(Names, "/x.json");
            Assert.Null(EglVendorFile(nvidia, [dir]));
        }
        finally
        {
            Environment.SetEnvironmentVariable(Names, before);
            Directory.Delete(dir, true);
        }
    }

    [DllImport("libc", EntryPoint = "getenv")]
    private static extern IntPtr GetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [Fact]
    public void AnEglVendorValueTheUserSetSurvivesTheCall()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        const string Name = "__EGL_VENDOR_LIBRARY_FILENAMES";
        OnePlatform.NativeEnvironment.Set(Name, "/user-choice.json");
        try
        {
            string? inside = null;
            Run(() => inside = Marshal.PtrToStringUTF8(GetEnv(Name)), ["/usr/share/vulkan/icd.d/nvidia_icd.json"], null);
            Assert.Equal("/user-choice.json", inside);
            Assert.Equal("/user-choice.json", Marshal.PtrToStringUTF8(GetEnv(Name)));
            Assert.Null(Marshal.PtrToStringUTF8(GetEnv("VK_DRIVER_FILES")));
        }
        finally
        {
            OnePlatform.NativeEnvironment.Set(Name, null);
        }
    }

    [Fact]
    public void HostsStartingTogetherEachSeeTheDriverChoiceWhileTheirLoaderRuns()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // Without a lock one host's cleanup removed the variables under another host's loader, and the process environment was
        // rewritten by many threads at once (setenv is not safe beside getenv, which crashed the process at random places).
        var missing = 0;
        var inside = 0;
        var threads = Enumerable.Range(0, 8).Select(_ => new Thread(() =>
        {
            for (var i = 0; i < 50; i++)
            {
                Run(() =>
                {
                    var now = Interlocked.Increment(ref inside);
                    if (now != 1 || Marshal.PtrToStringUTF8(GetEnv("VK_DRIVER_FILES")) != "/a.json")
                    {
                        Interlocked.Increment(ref missing);
                    }

                    Thread.Yield();
                    Interlocked.Decrement(ref inside);
                    return 0;
                }, ["/a.json"], null);
            }
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        Assert.Equal(0, missing);
        Assert.Null(Marshal.PtrToStringUTF8(GetEnv("VK_DRIVER_FILES")));
    }

    [Fact]
    public void WhenTheChosenDriversCannotMakeADeviceTheLoadersOwnChoiceIsTriedAndTheFailedChoiceIsNotRepeated()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var restrictedTries = 0;
        var unrestrictedTries = 0;
        int Create()
        {
            if (Marshal.PtrToStringUTF8(GetEnv("VK_DRIVER_FILES")) is not null)
            {
                restrictedTries++;
                throw new RecursiveAI.OneGpu.GpuException("incompatible driver");
            }

            unrestrictedTries++;
            return 7;
        }

        string[] choice = ["/" + Guid.NewGuid() + "/nvidia_icd.json"];
        Assert.Equal(7, RunWithFallback(Create, choice, null));
        Assert.Equal(7, RunWithFallback(Create, choice, null));
        Assert.Equal((1, 2), (restrictedTries, unrestrictedTries));
        Assert.Null(Marshal.PtrToStringUTF8(GetEnv("VK_DRIVER_FILES")));
    }
}
