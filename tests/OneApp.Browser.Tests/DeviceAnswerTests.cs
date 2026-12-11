using OneApp.Device;

namespace OneApp.Browser.Tests;

/// <summary>The bridge answers device calls as text; the host turns them into the same positions and errors the native host gives.</summary>
public class DeviceAnswerTests
{
    private const string U = "\u001f";

    [Fact]
    public void AFixKeepsItsOptionalFieldsOptional()
    {
        var p = BrowserHost.ParseOrThrow($"52.5{U}13.4{U}5{U}{U}{U}{U}{U}1700000000000");
        Assert.Equal(52.5, p.Latitude);
        Assert.Equal(13.4, p.Longitude);
        Assert.Equal(5, p.Accuracy);
        Assert.Null(p.Altitude);
        Assert.Null(p.Speed);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000000000), p.Timestamp);
    }

    [Theory]
    [InlineData("1", GeolocationError.PermissionDenied)]
    [InlineData("2", GeolocationError.PositionUnavailable)]
    [InlineData("3", GeolocationError.Timeout)]
    public void ABrowserErrorKeepsItsCode(string code, GeolocationError expected)
    {
        var e = Assert.Throws<GeolocationException>(() => BrowserHost.ParseOrThrow($"E{U}{code}{U}why"));
        Assert.Equal(expected, e.Code);
    }

    [Fact]
    public void NoGeolocationIsATypedUnavailable() =>
        Assert.Equal("Geolocation", Assert.Throws<DeviceUnavailableException>(() => BrowserHost.ParseOrThrow($"E{U}0{U}")).Service);

    [Theory]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("91\u001f13\u001f5\u001f\u001f\u001f\u001f\u001f1")]
    [InlineData("1\u001f181\u001f5\u001f\u001f\u001f\u001f\u001f1")]
    [InlineData("x\u001f13\u001f5\u001f\u001f\u001f\u001f\u001f1")]
    [InlineData("1\u001f13\u001f5\u001f\u001f\u001f\u001f\u001f-5")]
    public void AMalformedAnswerIsAnErrorNotAPosition(string answer) =>
        Assert.Throws<GeolocationException>(() => BrowserHost.ParseOrThrow(answer));
}
