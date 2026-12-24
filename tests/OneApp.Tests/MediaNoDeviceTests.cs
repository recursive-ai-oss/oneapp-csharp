using OneAudio.Devices;
using OneRender.Interaction;

namespace OneApp.Tests;

/// <summary>A machine with an audio system but no output device.</summary>
[CollectionDefinition("Audio backend", DisableParallelization = true)]
[Collection("Audio backend")]
public sealed class MediaNoDeviceTests : IDisposable
{
    private readonly ManualBackend _backend = new();

    public MediaNoDeviceTests()
    {
        _backend.SetDevices([]);
        AudioDevices.UseBackend(_backend);
    }

    public void Dispose() => AudioDevices.UseBackend(null);

    [Fact]
    public void ThePlayerSaysThatNoSoundReachesADevice()
    {
        var clip = new Uri(Path.Combine(AppContext.BaseDirectory, "TestMedia", "plain.mp3")).AbsoluteUri;
        using var host = AppHost.Create(new AppOptions($"<audio id=a src='{clip}'></audio>") { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = 200, Height = 100 });
        host.Step(0);
        var page = host.Page!;
        var a = page.GetMedia(page.NodeOf(page.MutableDocument!.GetElementById("a")))!;
        var until = DateTime.UtcNow.AddSeconds(15);
        while (a.ReadyState < MediaReadyState.EnoughData && DateTime.UtcNow < until)
        {
            host.Step(20);
        }

        a.Play();
        host.Step(20);
        Assert.False(a.Paused);
        var player = host.Media.Players.Single();
        Assert.False(player.UsesDevice);
        a.Pause();
        host.Step(20);
        Assert.False(player.UsesDevice);
    }
}
