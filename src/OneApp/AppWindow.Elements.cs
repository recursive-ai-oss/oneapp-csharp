namespace OneApp;

// The page's dialog and popover elements, opened and closed from app code the way the DOM's methods do.
public sealed partial class AppWindow
{
    /// <summary>
    /// Opens a <c>dialog</c> element of a component page as <c>show()</c> does: it gets the <c>open</c> attribute and nothing else changes.
    /// </summary>
    /// <param name="elementId">The <c>id</c> of a <c>dialog</c> element.</param>
    /// <returns>False when there is no such dialog, it is already open or the window shows no component page.</returns>
    /// <remarks>Call it on the UI thread.</remarks>
    public bool ShowDialog(string elementId) => OpenDialog(elementId, modal: false);

    /// <summary>
    /// Opens a <c>dialog</c> element as <c>showModal()</c> does. A modal dialog is a close-request target: Escape raises <c>cancel</c> on it (a handler
    /// can call <c>PreventDefault</c> to keep it open), and then closes it and raises <c>close</c>. The rest of the page is not made inert.
    /// </summary>
    /// <param name="elementId">The <c>id</c> of a <c>dialog</c> element.</param>
    /// <returns>False when there is no such dialog, it is already open or the window shows no component page.</returns>
    /// <remarks>Call it on the UI thread.</remarks>
    public bool ShowModalDialog(string elementId) => OpenDialog(elementId, modal: true);

    /// <summary>Closes an open <c>dialog</c> element as <c>close()</c> does: the <c>open</c> attribute goes and the element raises <c>close</c>.</summary>
    /// <param name="elementId">The <c>id</c> of a <c>dialog</c> element.</param>
    /// <returns>False when there is no such dialog or it is not open.</returns>
    /// <remarks>Call it on the UI thread.</remarks>
    public bool CloseDialog(string elementId)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        if (_screen.Components is not { } components)
        {
            return false;
        }

        var ok = components.CloseDialog(components.ElementById(elementId), null);
        components.Settle();
        return ok;
    }

    /// <summary>
    /// Shows or hides an element with the <c>popover</c> attribute as <c>showPopover()</c> and <c>hidePopover()</c> do, raising <c>beforetoggle</c> and
    /// <c>toggle</c>. A popover that is not <c>manual</c> hides on Escape and on a click outside it.
    /// </summary>
    /// <param name="elementId">The <c>id</c> of an element with the <c>popover</c> attribute.</param>
    /// <param name="show">True to show, false to hide.</param>
    /// <returns>False when there is no such popover or a <c>beforetoggle</c> handler cancelled showing it.</returns>
    /// <remarks>Call it on the UI thread.</remarks>
    public bool SetPopover(string elementId, bool show)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        if (_screen.Components is not { } components || components.ElementById(elementId) is not { IsNull: false } el || !el.HasAttribute("popover"))
        {
            return false;
        }

        var ok = components.SetPopover(el, show);
        components.Settle();
        return ok;
    }

    /// <summary>Whether the popover with this <c>id</c> is showing.</summary>
    /// <param name="elementId">The <c>id</c> of an element with the <c>popover</c> attribute.</param>
    /// <returns>True while it shows.</returns>
    /// <remarks>Call it on the UI thread.</remarks>
    public bool IsPopoverShowing(string elementId)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        return _screen.Components is { } components && components.ElementById(elementId) is { IsNull: false } el && components.IsPopoverShowing(el);
    }

    /// <summary>The files the user chose for an <c>&lt;input type=file&gt;</c>, to read through streams.</summary>
    /// <param name="elementId">The <c>id</c> of the file input.</param>
    /// <returns>The chosen files in order; empty when nothing was chosen or the element is not a file input. On a phone they are copies in the app's cache folder (a page's file input asks for the copy, not the document). A folder input's files carry their <see cref="AppFile.RelativePath"/>.</returns>
    /// <remarks>Call it on the UI thread, for instance from the input's <c>change</c> handler.</remarks>
    public IReadOnlyList<AppFile> GetInputFiles(string elementId)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        if (Page is not { } page || page.FindElement(elementId) is not { IsNull: false } node)
        {
            return [];
        }

        return [.. page.GetFiles(node).Where(f => f.Handle is string).Select(f => new AppFile((string)f.Handle!, folder: false, f.RelativePath))];
    }

    private bool OpenDialog(string elementId, bool modal)
    {
        ArgumentNullException.ThrowIfNull(elementId);
        if (_screen.Components is not { } components)
        {
            return false;
        }

        var ok = components.OpenDialog(components.ElementById(elementId), modal);
        components.Settle();
        return ok;
    }
}
