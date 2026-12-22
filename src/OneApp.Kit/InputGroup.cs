using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One bordered field made of a text control and the things around it: <see cref="InputGroupAddon"/>s with icons, text or buttons, an
/// <see cref="InputGroupInput"/> or <see cref="InputGroupTextarea"/> in the middle. The border and focus ring belong to the group, so the
/// controls inside draw none.
/// </summary>
/// <remarks>The element is <c>role="group"</c>. All members are for the UI thread.</remarks>
public partial class InputGroup
{
    private ElementRef Root { get; } = new();

    // A click on the group that lands on nothing Tab reaches (an addon's text, icon or empty part) goes to the control.
    private void Clicked(MouseEvent e)
    {
        if (!Context.HasQueries || !Root.IsBound || Root.GetBoundingClientRect() is not { } box)
        {
            return;
        }

        // An open popover or menu of an addon is drawn outside the group; its clicks are its own.
        if (e.ClientX < box.X || e.ClientX > box.Right || e.ClientY < box.Y || e.ClientY > box.Bottom)
        {
            return;
        }

        foreach (int node in Root.GetTabbableNodes())
        {
            if (Context.Contains(node, e.Target))
            {
                return;
            }
        }

        InputGroupControls.FocusIn(Context, Root);
    }
}
