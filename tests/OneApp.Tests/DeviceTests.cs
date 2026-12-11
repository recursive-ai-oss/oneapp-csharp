using OneApp.Device;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The device calls (position, camera, "confirm it's you"): their mapping to the app's types and errors, on a fake backend, and the stand-ins' typed answer.</summary>
public sealed class DeviceTests
{
    private sealed class FakeBackend : AppShell.IDeviceBackend
    {
        public Action<GeoPosition>? Position;
        public Action<Exception>? Error;
        public bool Stopped;
        public Exception? Fail;

        public Task<GeoPosition> GetPosition(GeolocationOptions options, CancellationToken cancellationToken) =>
            Fail is null ? Task.FromResult(new GeoPosition(52.5, 13.4, 5, 40, null, null, null, DateTimeOffset.UnixEpoch)) : Task.FromException<GeoPosition>(Fail);

        public IDisposable Watch(GeolocationOptions options, Action<GeoPosition> position, Action<Exception> error)
        {
            Position = position;
            Error = error;
            return new Stop(() => Stopped = true);
        }

        public UserPresenceResult CanConfirm(UserPresenceOptions options) => UserPresenceResult.NotEnrolled;

        public Task<UserPresenceResult> Confirm(string reason, UserPresenceOptions options, CancellationToken cancellationToken) =>
            Task.FromResult(reason == "ok" ? UserPresenceResult.Success : UserPresenceResult.Cancelled);

        public Task<AppFile?> Capture(CaptureOptions options, CancellationToken cancellationToken) =>
            Task.FromException<AppFile?>(new DevicePermissionDeniedException("Camera", "refused"));

        private sealed class Stop(Action stop) : IDisposable
        {
            public void Dispose() => stop();
        }
    }

    private static AppHost Start() => AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });

    private static T Finish<T>(AppHost host, Task<T> task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        return task.GetAwaiter().GetResult();
    }

    private static TException Catch<TException>(AppHost host, Task task) where TException : Exception
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(10))
        {
            host.Step(5);
        }

        try
        {
            task.GetAwaiter().GetResult();
        }
        catch (TException e)
        {
            return e;
        }

        throw new Xunit.Sdk.XunitException("The call did not throw " + typeof(TException).Name);
    }

    [Fact]
    public void StandInsHaveNoSensorsAndSayWhichOneIsMissing()
    {
        using var host = Start();
        var position = Catch<DeviceUnavailableException>(host, host.Shell.GetPositionAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("Geolocation", position.Service);
        var camera = Catch<DeviceUnavailableException>(host, host.Shell.CaptureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("The camera", camera.Service);
        Assert.Equal(UserPresenceResult.NotAvailable, Finish(host, host.Shell.CanConfirmPresenceAsync()));
    }

    [Fact]
    public void APositionComesBackOnTheUiThread()
    {
        using var host = Start();
        host.Shell.DeviceBackend = new FakeBackend();
        var p = Finish(host, host.Shell.GetPositionAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(52.5, p.Latitude);
        Assert.Equal(40, p.Altitude);
        Assert.Null(p.Heading);
    }

    [Fact]
    public void ARefusedPositionIsThePermissionDeniedCode()
    {
        using var host = Start();
        host.Shell.DeviceBackend = new FakeBackend { Fail = new GeolocationException(GeolocationError.PermissionDenied, "no") };
        var e = Catch<GeolocationException>(host, host.Shell.GetPositionAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(GeolocationError.PermissionDenied, e.Code);
    }

    [Fact]
    public void AWatchDeliversFixesUntilItIsDisposed()
    {
        using var host = Start();
        var fake = new FakeBackend();
        host.Shell.DeviceBackend = fake;
        var seen = new List<double>();
        var watch = host.Shell.WatchPosition(p => seen.Add(p.Latitude));
        fake.Position!(new GeoPosition(1, 2, 3, null, null, null, null, DateTimeOffset.UnixEpoch));
        host.Step(5);
        watch.Dispose();
        fake.Position!(new GeoPosition(9, 2, 3, null, null, null, null, DateTimeOffset.UnixEpoch));
        host.Step(5);
        Assert.Equal([1.0], seen);
        Assert.True(fake.Stopped);
    }

    [Fact]
    public void PresenceAndCaptureAnswerThroughTheBackend()
    {
        using var host = Start();
        host.Shell.DeviceBackend = new FakeBackend();
        Assert.Equal(UserPresenceResult.Success, Finish(host, host.Shell.ConfirmPresenceAsync("ok", null, TestContext.Current.CancellationToken)));
        Assert.Equal(UserPresenceResult.Cancelled, Finish(host, host.Shell.ConfirmPresenceAsync("nope", null, TestContext.Current.CancellationToken)));
        Assert.Throws<ArgumentException>(() => { _ = host.Shell.ConfirmPresenceAsync(" ", null, TestContext.Current.CancellationToken); });
        Catch<DevicePermissionDeniedException>(host, host.Shell.CaptureAsync(cancellationToken: TestContext.Current.CancellationToken));
    }
}
