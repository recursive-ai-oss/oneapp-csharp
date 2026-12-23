using System.Diagnostics;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>CSS animations on a page that changes while it is open.</summary>
public sealed class AnimationChangeTests
{
    private static AppHost Open(AnimationStage stage)
    {
        var host = AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 320, Height = 120 });
        host.Step(0);
        return host;
    }

    // Long enough for the animation to end and hold its last value.
    private static void Run(AppHost host)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 400)
        {
            host.Step(10);
        }
    }

    [Fact]
    public void AnAnimationSurvivesAClassChangeThatBringsGeneratedContent()
    {
        var stage = new AnimationStage();
        using var host = Open(stage);
        Run(host);
        Assert.Equal(210, host.BoundsOf("box")!.Value.W);
        stage.Marked = true;
        host.Step(0);
        host.Step(0);
        Assert.Equal(210, host.BoundsOf("box")!.Value.W);
    }

    [Fact]
    public void AnInsertedElementStartsItsAnimation()
    {
        var stage = new AnimationStage();
        using var host = Open(stage);
        Run(host);
        stage.Inserted = true;
        host.Step(0);
        Run(host);
        Assert.Equal(210, host.BoundsOf("late")!.Value.W);
    }
}
