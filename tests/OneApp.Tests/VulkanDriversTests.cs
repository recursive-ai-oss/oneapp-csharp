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
}
