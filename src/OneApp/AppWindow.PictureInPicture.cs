using OneRender.Interaction;

namespace OneApp;

// Picture in picture for the video elements of this window (see AppHost.PictureInPictureWindow).
public sealed partial class AppWindow
{
    /// <summary>
    /// The <c>id</c> of the <c>video</c> of this window that floats in the picture-in-picture window, or null when none does. The element has
    /// received <c>enterpictureinpicture</c> and will receive <c>leavepictureinpicture</c> when the small window closes.
    /// </summary>
    public string? PictureInPictureElementId => _host.PictureInPictureState.Source is { } s && ReferenceEquals(s.Window, this) ? s.Id : null;

    /// <summary>
    /// Floats a <c>video</c> element in a small window that stays above the others (the Picture-in-Picture specification's
    /// <c>requestPictureInPicture()</c>). The window shows the pictures of the element's own player; the element keeps its controls, a click on the
    /// small window plays or pauses it, and closing the small window leaves playback with the element. Only one video floats at a time: a second
    /// request replaces the first, which receives <c>leavepictureinpicture</c>. The element receives <c>enterpictureinpicture</c>.
    /// </summary>
    /// <param name="elementId">The <c>id</c> of a <c>video</c> element of this window's page.</param>
    /// <exception cref="PictureInPictureUnavailableException">The window system cannot keep a window above the others (<see cref="CanKeepAbove"/> is false), the page is not ready or has no such video, or the window is closed. The message says which.</exception>
    /// <remarks>Call it on the UI thread.</remarks>
    public void RequestPictureInPicture(string elementId)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        if (IsClosed)
        {
            throw new PictureInPictureUnavailableException("The window is closed.");
        }

        if (Page is not { } page || page.FindElement(elementId) is not { IsNull: false } node || page.GetMedia(node) is not { IsVideo: true })
        {
            throw new PictureInPictureUnavailableException($"There is no video element with the id '{elementId}' in this window.");
        }

        if (!_host.PictureInPictureState.Offered(this))
        {
            throw new PictureInPictureUnavailableException("This window system cannot keep a window above the others, which a picture-in-picture window needs (see AppWindow.CanKeepAbove).");
        }

        if (!_screen.RequestPictureInPicture(node, true))
        {
            throw new PictureInPictureUnavailableException("The picture-in-picture window could not be opened.");
        }
    }
}

/// <summary>Picture in picture is not available for a video: the message says why (no keep-above on this window system, no such video, a closed window).</summary>
public sealed class PictureInPictureUnavailableException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">Why picture in picture is not available.</param>
    public PictureInPictureUnavailableException(string message)
        : base(message)
    {
    }
}
