using OneUI.Components;

namespace OneApp.Kit;

/// <summary>What a <see cref="PaginationLink"/> shows.</summary>
public enum PaginationKind
{
    /// <summary>A page number (the content of the tag), a 32 px square.</summary>
    Page,

    /// <summary>A chevron and the word "Previous" (or <see cref="PaginationLink.Label"/>), for going back.</summary>
    Previous,

    /// <summary>The word "Next" (or <see cref="PaginationLink.Label"/>) and a chevron, for going forward.</summary>
    Next,
}

/// <summary>
/// A button in a <see cref="Pagination"/>: a page number, or the previous and next controls. The current page is outlined and has <c>aria-current="page"</c>.
/// </summary>
/// <remarks>
/// Handle the click with <c>on:click</c> on the tag. <see cref="Kind"/> picks the page, previous or next look; shadcn/ui's separate
/// <c>PaginationPrevious</c> and <c>PaginationNext</c> are this component with that kind. Attributes the page writes on the tag that are not parameters go to the button. All members are for the UI thread.
/// </remarks>
public partial class PaginationLink
{
    /// <summary>Whether this is the current page.</summary>
    [Param]
    public partial bool Active { get; set; }

    /// <summary>Whether the button is dimmed and takes no input.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>What the button shows. Default <see cref="PaginationKind.Page"/>.</summary>
    [Param]
    public partial PaginationKind Kind { get; set; }

    /// <summary>The text of a previous or next button; null for "Previous" or "Next".</summary>
    [Param]
    public partial string? Label { get; set; }

    private string PreviousText => Label ?? "Previous";

    private string NextText => Label ?? "Next";

    private string? AriaLabel => Kind == PaginationKind.Previous ? "Go to previous page" : Kind == PaginationKind.Next ? "Go to next page" : null;
}
