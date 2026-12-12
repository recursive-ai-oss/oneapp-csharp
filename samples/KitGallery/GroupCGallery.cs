using OneUI.Components;

namespace OneApp.Kit.Gallery;

/// <summary>
/// The kit's sidebar, resizable panels, carousel, chart, input OTP, aspect ratio, kbd, empty, field, input group, button group, item, native select and typography.
/// Each demo sits in an element with a <c>data-demo</c> name; when <see cref="Show"/> names one only that demo is drawn.
/// </summary>
public partial class GroupCGallery
{
    /// <summary>The demo to show alone, or null for all: <c>kbd</c>, <c>empty</c>, <c>button-group</c>, <c>input-group</c>, <c>item</c>, <c>native-select</c>, <c>input-otp</c>, <c>aspect-ratio</c>, <c>resizable</c>, <c>carousel</c>, <c>field</c>, <c>typography</c>, <c>chart-area</c>, <c>chart-bar</c>, <c>chart-line</c>, <c>chart-pie</c>, <c>sidebar</c>, <c>sidebar-icon</c>, <c>direction</c>, <c>rtl</c>, <c>rtl-controls</c>, <c>rtl-nav</c> (tabs and pagination, right to left).</summary>
    [Param]
    public partial string? Show { get; set; }

    /// <summary>The first code field's text.</summary>
    [State]
    public partial string Code { get; set; }

    /// <summary>The chosen status.</summary>
    [State]
    public partial string Status { get; set; }

    /// <summary>The search text.</summary>
    [State]
    public partial string Search { get; set; }

    /// <summary>The page picked in the sidebar demo.</summary>
    [State]
    public partial string Page { get; set; }

    /// <summary>How many codes were completed.</summary>
    [State]
    public partial int Done { get; set; }

    /// <summary>The sidebar demo's state; an app that keeps it between runs passes a model it created from the saved value.</summary>
    [Param]
    public partial SidebarModel Nav { get; set; }

    /// <summary>The panels of the resizable demo.</summary>
    public ResizableModel Outer { get; } = new();

    /// <summary>The nested vertical panels of the resizable demo.</summary>
    public ResizableModel Inner { get; } = new() { Orientation = Orientation.Vertical };

    /// <summary>The joined toggle group of the right-to-left controls demo.</summary>
    /// <summary>The tabs of the right-to-left navigation demo.</summary>
    public TabsModel RtlTab { get; } = new("overview");

    /// <summary>The pagination of the right-to-left navigation demo.</summary>
    public PaginationModel RtlPager { get; } = new(20, 5);

    public ToggleGroupModel RtlGroup { get; } = new(true, "bold") { Variant = ToggleVariant.Outline };

    /// <summary>The slides of the carousel demo.</summary>
    public CarouselModel Slides { get; } = new();

    /// <summary>Months for the chart demos.</summary>
    public IReadOnlyList<string> Months { get; } = ["January", "February", "March", "April", "May", "June"];

    /// <summary>Two series over <see cref="Months"/>.</summary>
    public IReadOnlyList<ChartSeries> Visitors { get; } =
    [
        new("desktop", "Desktop", [186, 305, 237, 73, 209, 214], "var(--chart-1)"),
        new("mobile", "Mobile", [80, 200, 120, 190, 130, 140], "var(--chart-2)"),
    ];

    /// <summary>The first series alone, for the bar chart.</summary>
    public IReadOnlyList<ChartSeries> Desktop { get; }

    /// <summary>The browsers of the pie demo.</summary>
    public IReadOnlyList<string> Browsers { get; } = ["Chrome", "Safari", "Firefox", "Edge", "Other"];

    /// <summary>The pie's slices.</summary>
    public IReadOnlyList<ChartSeries> Share { get; } = [new("visitors", "Visitors", [275, 200, 187, 173, 90])];

    /// <summary>Whether the first trace step is open, for the conversation demos.</summary>
    [State]
    public partial bool TraceOpen { get; set; }

    /// <summary>What the questionnaire last reported, as text; empty before it is submitted.</summary>
    [State]
    public partial string Answers { get; set; }

    /// <summary>The text the code block's copy button last reported.</summary>
    [State]
    public partial string Copied { get; set; }

    /// <summary>The questions the questionnaire demo asks.</summary>
    public IReadOnlyList<QuestionnaireQuestion> Quiz { get; } =
    [
        new QuestionnaireQuestion { Name = "next", Title = "What should the agent build next?", Description = "Choose a direction or describe another task.", Required = true,
            Choices = [new("timeline", "Tool call timeline", "Show what the agent ran and what came back."), new("approvals", "Approval checkpoints", "Ask before sensitive or destructive actions."), new("handoffs", "Sub-agent handoffs")] },
        new QuestionnaireQuestion { Name = "include", Title = "What should every progress update include?", Description = "Select all that apply, or skip this question.", Multiple = true,
            Choices = [new("progress", "Progress"), new("decisions", "Decisions"), new("risks", "Risks"), new("next", "Next step")] },
        new QuestionnaireQuestion { Name = "when", Title = "When should work begin?", Freeform = true, Placeholder = "Or write your own answer",
            Choices = [new("now", "Start now"), new("cycle", "Next development cycle"), new("backlog", "Add it to the backlog")] },
    ];

    /// <summary>The code the code block demo shows.</summary>
    public string Sample { get; } = "import { streamText } from \"ai\"\n\nexport async function POST(req) {\n  return streamText({ model, messages })\n}\n";

    /// <summary>Creates the gallery.</summary>
    public GroupCGallery()
    {
        Code = "";
        Status = "";
        Search = "";
        Answers = "";
        Copied = "";
        Page = "Dashboard";
        Nav = new SidebarModel();
        Desktop = [Visitors[0]];
    }

    private void Reported(IReadOnlyDictionary<string, IReadOnlyList<string>> answers) =>
        Answers = string.Join("; ", answers.Select(a => a.Key + "=" + string.Join(",", a.Value)));

    private bool Shows(string demo) => Show is null || Show == demo;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Outer.Sizes = [50, 50];
        if (Show == "sidebar-icon")
        {
            Nav.Open = false;
        }
    }
}
