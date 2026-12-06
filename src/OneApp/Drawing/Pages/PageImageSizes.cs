using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneApp.Rendering;

/// <summary>
/// Tells the engine the natural size of the images a page shows, from the same source the painter draws from. Without it the engine cannot tell an
/// image it will be given from one that is missing, and shows an <c>img</c> that has alt text as that text.
/// </summary>
internal sealed class PageImageSizes(IImageSource images) : IResourceResolver
{
    public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height)
    {
        width = height = 0;
        if (kind != ReplacedKind.Image || source.IsEmpty || !images.TryGetImage(source.ToString(), out var info))
        {
            return false;
        }

        (width, height) = (info.Width, info.Height);
        return true;
    }
}
