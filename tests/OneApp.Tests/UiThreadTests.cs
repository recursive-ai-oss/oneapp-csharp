using OnePlatform;
using Xunit;

namespace OneApp.Tests;

// An await begun on the UI thread must resume there: windows and pages are not thread-safe, and shell calls finish on other threads.
public sealed class UiThreadTests
{
    [Fact]
    public void AnAwaitStartedOnTheUiThreadResumesOnIt()
    {
        var failure = (Exception?)null;
        var thread = new Thread(() =>
        {
            try
            {
                using var host = AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });
                var ui = Environment.CurrentManagedThreadId;
                var resumedOn = 0;
                async Task Work()
                {
                    await Task.Run(() => Thread.Sleep(20)).ConfigureAwait(true);
                    resumedOn = Environment.CurrentManagedThreadId;
                }

                var task = Work();
                var deadline = Environment.TickCount64 + 5000;
                while (!task.IsCompleted && Environment.TickCount64 < deadline)
                {
                    host.Step(20);
                }

                Assert.True(task.IsCompleted, "the continuation never ran on the host's loop");
                Assert.Equal(ui, resumedOn);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
