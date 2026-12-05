using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

/// <summary>Behaviour of the overlay components on the reference document: ARIA, focus movement and the keys of the WAI-ARIA patterns.</summary>
public class DialogTests
{
    private static Page<OverlayGallery> Open(string demo = "dialog")
    {
        var page = new Page<OverlayGallery>(new OverlayGallery());
        page.Dom.Click($"[data-demo={demo}] .trigger button");
        return page;
    }

    private static string FocusedSlot(Page<OverlayGallery> p) => p.Dom.ActiveElement?.GetAttribute("data-slot") ?? p.Dom.ActiveElement?.Tag ?? "none";

    [Fact]
    public void ClosedUntilTheTriggerIsClicked()
    {
        var page = new Page<OverlayGallery>(new OverlayGallery());
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        page.Dom.Click("[data-demo=dialog] .trigger button");
        Assert.NotNull(page.Dom.Query("[data-slot=dialog-content]"));
        Assert.NotNull(page.Dom.Query("[data-slot=dialog-overlay]"));
    }

    [Fact]
    public void HasDialogRoleModalFlagAndNameAndDescriptionFromItsParts()
    {
        var page = Open();
        DomNode d = page.Q("[data-slot=dialog-content]");
        Assert.Equal("dialog", d.GetAttribute("role"));
        Assert.Equal("true", d.GetAttribute("aria-modal"));
        Assert.Equal("edit-profile-title", d.GetAttribute("aria-labelledby"));
        Assert.Equal("edit-profile-description", d.GetAttribute("aria-describedby"));
        Assert.Equal("Edit profile", page.Dom.Text("#edit-profile-title"));
        Assert.StartsWith("Make changes", page.Dom.Text("#edit-profile-description"));
    }

    [Fact]
    public void FocusMovesInsideWhenItOpens()
    {
        var page = Open();
        DomNode? active = page.Dom.ActiveElement;
        Assert.NotNull(active);
        Assert.Contains(active, Ancestors(page.Q("[data-slot=dialog-content]"), active));
    }

    [Fact]
    public void TabStaysInsideAndWraps()
    {
        var page = Open();
        DomNode dialog = page.Q("[data-slot=dialog-content]");
        var seen = new List<string> { page.Dom.ActiveElement!.GetAttribute("id")! };
        for (int i = 0; i < 12; i++)
        {
            page.Dom.Press("Tab");
            DomNode? a = page.Dom.ActiveElement;
            Assert.NotNull(a);
            Assert.True(IsInside(dialog, a), $"Tab {i + 1} left the dialog: {a.Tag} {a.GetAttribute("data-slot")}");
            seen.Add(a.GetAttribute("id") ?? a.GetAttribute("data-slot") ?? a.Tag!);
        }

        // Opening focused the first control; Tab visits the rest in order (username, Cancel, Save, close), then wraps back to the first.
        Assert.Equal("dlg-name", seen[0]);
        Assert.Equal("dlg-user", seen[1]);
        Assert.Contains("dialog-close", seen);
        Assert.True(seen.Skip(5).Contains("dlg-name"), string.Join(",", seen));
    }

    [Fact]
    public void ShiftTabFromTheStartWrapsToTheLastControl()
    {
        var page = Open();
        page.Dom.Press("Tab", EventModifiers.Shift);
        Assert.Equal("dialog-close", FocusedSlot(page));
        page.Dom.Press("Tab", EventModifiers.Shift);
        Assert.Equal("button", page.Dom.ActiveElement!.Tag);
        DomNode dialog = page.Q("[data-slot=dialog-content]");
        Assert.True(IsInside(dialog, page.Dom.ActiveElement));
    }

    [Fact]
    public void EscapeClosesAndFocusReturnsToTheTrigger()
    {
        var page = Open();
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        Assert.True(page.Dom.IsFocused("[data-demo=dialog] .trigger button"));
    }

    [Fact]
    public void ClickingTheBackdropClosesIt()
    {
        var page = Open();
        page.Dom.Click("[data-slot=dialog-overlay]");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        Assert.True(page.Dom.IsFocused("[data-demo=dialog] .trigger button"));
    }

    [Fact]
    public void TheCloseButtonAndCancelClose()
    {
        var page = Open();
        page.Dom.Click("[data-slot=dialog-close]");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        page.Dom.Click("[data-demo=dialog] .trigger button");
        page.Dom.Click("[data-slot=dialog-footer] button");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
    }

    [Fact]
    public void TheCloseButtonIsNamed()
    {
        var page = Open();
        Assert.Equal("Close", page.Attr("[data-slot=dialog-close]", "aria-label"));
        Assert.Equal("button", page.Q("[data-slot=dialog-close]").Tag);
    }

    [Fact]
    public void AlertDialogIsAnAlertDialogWithoutCloseButtonAndIgnoresBackdropClicks()
    {
        var page = Open("alert-dialog");
        DomNode d = page.Q("[data-slot=dialog-content]");
        Assert.Equal("alertdialog", d.GetAttribute("role"));
        Assert.Equal("true", d.GetAttribute("aria-modal"));
        Assert.Equal("sure-title", d.GetAttribute("aria-labelledby"));
        Assert.Null(page.Dom.Query("[data-slot=dialog-close]"));

        page.Dom.Click("[data-slot=dialog-overlay]");
        Assert.NotNull(page.Dom.Query("[data-slot=dialog-content]"));

        page.Dom.Press("Tab");
        Assert.True(IsInside(d, page.Dom.ActiveElement!));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
        Assert.True(page.Dom.IsFocused("[data-demo=alert-dialog] .trigger button"));
    }

    [Fact]
    public void AlertDialogKeepsFocusAndEscapeStillClosesItAfterABackdropClick()
    {
        var page = Open("alert-dialog");
        DomNode d = page.Q("[data-slot=dialog-content]");
        DomNode before = page.Dom.ActiveElement!;

        // A press on the backdrop takes focus off the focused button (a pointer press on a non-focusable element blurs it) before the click arrives.
        page.Dom.Blur("[data-slot=dialog-content] button");
        Assert.Null(page.Dom.ActiveElement);
        page.Dom.Click("[data-slot=dialog-overlay]");

        Assert.NotNull(page.Dom.Query("[data-slot=dialog-content]"));
        Assert.Same(before, page.Dom.ActiveElement);
        Assert.True(IsInside(d, page.Dom.ActiveElement!));
        page.Dom.Press("Escape");
        Assert.Null(page.Dom.Query("[data-slot=dialog-content]"));
    }

    [Fact]
    public void AlertDialogTabWrapsBetweenItsButtons()
    {
        var page = Open("alert-dialog");
        DomNode d = page.Q("[data-slot=dialog-content]");
        var seen = new List<string> { page.Dom.ActiveElement!.TextContent };
        for (int i = 0; i < 6; i++)
        {
            page.Dom.Press("Tab");
            Assert.True(IsInside(d, page.Dom.ActiveElement!));
            seen.Add(page.Dom.ActiveElement!.TextContent);
        }

        Assert.Equal("Cancel", seen[0]);
        Assert.Equal("Continue", seen[1]);
        Assert.Contains("Cancel", seen.Skip(2));
    }

    internal static bool IsInside(DomNode root, DomNode n)
    {
        for (DomNode? a = n; a is not null; a = a.Parent)
        {
            if (ReferenceEquals(a, root))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<DomNode> Ancestors(DomNode root, DomNode n)
    {
        for (DomNode? a = n; a is not null; a = a.Parent)
        {
            if (ReferenceEquals(a, root))
            {
                yield return n;
            }
        }
    }
}
