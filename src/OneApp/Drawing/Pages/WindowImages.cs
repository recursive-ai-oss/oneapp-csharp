using OneRender.Image;
using OneRender.Painting;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

/// <summary>
/// The image source one window's page asks: the app's own <see cref="PageImages"/> first, then the host-supplied source. Handles the host source hands out
/// are its own, so each one is mirrored under a handle of the shared <see cref="PageImages"/>, with its pixels taken from the source's
/// <see cref="IImageResolver"/>, and that is what the display list draws. A source that is no resolver, or has no pixels for a handle, shows nothing.
/// </summary>
internal sealed class WindowImages(PageImages own, IImageSource source) : IImageSource
{
    private readonly Dictionary<int, ImageHandle> _mirrored = [];

    public IImageSource Source => source;

    public bool TryGetImage(string address, out ImageInfo image) => TryGetImage(address, false, out image);

    public bool TryGetImage(string address, bool storedOrientation, out ImageInfo image) =>
        ((IImageSource)own).TryGetImage(address, storedOrientation, out image) || (source.TryGetImage(address, storedOrientation, out var outside) && Mirror(outside, out image));

    public bool TryGetImage(string address, bool storedOrientation, PageImages.AnimationView view, out ImageInfo image) =>
        own.TryGetImage(address, view, out image) || (source.TryGetImage(address, storedOrientation, out var outside) && Mirror(outside, out image));

    public bool TryGetElementSource(Node element, out string address) => source.TryGetElementSource(element, out address);

    public bool TryGetCanvas(Node element, out ImageInfo image)
    {
        image = default;
        return source.TryGetCanvas(element, out var outside) && Mirror(outside, out image);
    }

    /// <summary>The window-local handle that stands for the host source's handle, if one was made.</summary>
    public bool TryGetMirror(ImageHandle outside, out ImageHandle mirrored) => _mirrored.TryGetValue(outside.Value, out mirrored);

    private bool Mirror(ImageInfo outside, out ImageInfo image)
    {
        image = default;
        if (source is not IImageResolver resolver || resolver.Resolve(outside.Handle) is not { } pixels)
        {
            return false;
        }

        try
        {
            var handle = own.SetMirror(this, outside.Handle, pixels);
            _mirrored[outside.Handle.Value] = handle;
            image = new ImageInfo(handle, outside.Width, outside.Height);
            return true;
        }
        catch (AtlasAssetException)
        {
            // A bitmap the atlas refuses (too large, set full) is no image, as a failed fetch is none.
            return false;
        }
    }

    /// <summary>Takes the pixels behind a host handle again; returns the mirrored handle when the page shows it.</summary>
    public bool Refresh(ImageHandle outside, out ImageHandle mirrored)
    {
        mirrored = default;
        if (!_mirrored.TryGetValue(outside.Value, out var known) || source is not IImageResolver resolver || resolver.Resolve(outside) is not { } pixels)
        {
            return false;
        }

        try
        {
            mirrored = own.SetMirror(this, outside, pixels);
        }
        catch (AtlasAssetException)
        {
            return false;
        }

        return mirrored == known;
    }
}
