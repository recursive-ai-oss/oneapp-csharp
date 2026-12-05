using OneApp.Rendering;
using OneFont;
using OneRender.Fonts;
using OneRender.Text;

namespace OneApp.Tests;

/// <summary>Generic and common family names resolve to the packaged faces in a window, as in OneRender's own default catalog.</summary>
public sealed class FontFamilyTests
{
    private static float Advance(string family, string text, float size)
    {
        var info = DefaultFonts.GetFaces(family)[0];
        var face = FontFace.Load(info.ReadAllBytes(), info.FaceIndex);
        return text.Sum(c => face.GetAdvance(face.GetGlyphIndex(c))) * size / face.UnitsPerEm;
    }

    [Fact]
    public void GenericFamiliesMeasureWithTheirPackagedFaces()
    {
        var p = new FontProbe();
        using var host = AppHost.Create(new AppOptions(p) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = 600, Height = 300 });
        host.Step(0);
        const string text = "font-family: monospace;ab";
        var mono = p.Mono.GetBoundingClientRect()!.Value.Width;
        var sans = p.Sans.GetBoundingClientRect()!.Value.Width;
        var serif = p.Serif.GetBoundingClientRect()!.Value.Width;
        var courier = p.Courier.GetBoundingClientRect()!.Value.Width;
        Assert.Equal(Advance("Liberation Mono", text, 14), mono, 1);
        Assert.Equal(Advance("Liberation Sans", text, 14), sans, 1);
        Assert.Equal(Advance("Liberation Serif", text, 14), serif, 1);
        Assert.Equal(mono, courier, 1);
        Assert.True(mono > sans + 20 && Math.Abs(sans - serif) > 5);
    }

    [Fact]
    public void AFamilyTheAppRegisteredWinsOverAnAliasOfTheSameName()
    {
        var fonts = new PageFonts(new FontLibrary());
        foreach (var info in DefaultFonts.Faces)
        {
            fonts.Add(info.ReadAllBytes(), info.Family);
        }

        string Primary(string name) => fonts.Catalog.Resolve(new FontRequest([new FontFamilyName(name)], 14)).PrimaryFace!.FamilyName;
        Assert.Equal("Liberation Mono", Primary("Courier New"));
        Assert.Equal("Liberation Sans", Primary("Arial"));
        fonts.Add(DefaultFonts.GetFaces("Liberation Serif")[0].ReadAllBytes(), "Arial");
        Assert.Equal("Arial", Primary("Arial"));
        Assert.Equal("Liberation Mono", Primary("Courier New"));
    }
}
