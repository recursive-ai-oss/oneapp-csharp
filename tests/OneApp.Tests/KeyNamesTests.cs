using OnePlatform;

namespace OneApp.Tests;

/// <summary>The DOM key and code strings of the input-method keys (UI Events, KeyboardEvent key values and code values).</summary>
public sealed class KeyNamesTests
{
    [Theory]
    [InlineData(Key.KanjiMode, "KanjiMode", "Lang5")]
    [InlineData(Key.KanaMode, "KanaMode", "KanaMode")]
    [InlineData(Key.Convert, "Convert", "Convert")]
    [InlineData(Key.NonConvert, "NonConvert", "NonConvert")]
    [InlineData(Key.Lang1, "HangulMode", "Lang1")]
    [InlineData(Key.Lang2, "HanjaMode", "Lang2")]
    [InlineData(Key.Process, "Process", "")]
    public void TheInputMethodKeysHaveTheirDomNames(Key key, string domKey, string domCode)
    {
        Assert.Equal(domKey, KeyNames.ToDomKey(key, shift: false));
        Assert.Equal(domCode, KeyNames.ToDomCode(key));
    }
}
