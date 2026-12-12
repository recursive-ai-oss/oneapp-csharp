using OneApp.Kit.Gallery;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Kit.Tests;

public class ConversationPartsTests
{
    private static Page<GroupCGallery> Open(string demo) => new(new GroupCGallery { Show = demo });

    [Fact]
    public void BubblesCarryTheirVariantAndSide()
    {
        var page = Open("bubble");
        Assert.Equal(9, page.Dom.QueryAll("[data-slot=bubble]").Count);
        Assert.Equal("end", page.Attr("[data-slot=bubble][data-variant=default]", "data-align"));
        Assert.Single(page.Dom.QueryAll("[data-slot=bubble][data-variant=ghost]"));
        Assert.Equal("img", page.Attr("[data-slot=bubble-reactions]", "role"));
        Assert.Equal("Reactions: thumbs up", page.Attr("[data-slot=bubble-reactions]", "aria-label"));
        Assert.Equal("button", page.Q("button[data-slot=bubble-content]").Tag);
        page.Dom.Click("button[data-slot=bubble-content]");
        Assert.Equal("reply", page.Component.Status);
    }

    [Fact]
    public void MessagesAlignAndKeepTheirParts()
    {
        var page = Open("message");
        Assert.Equal("end", page.Attr("[data-slot=message]", "data-align"));
        Assert.Contains("end", page.Q("[data-slot=message]").Classes);
        Assert.Equal(3, page.Dom.QueryAll("[data-slot=message]").Count);
        Assert.Equal("Olivia", page.Q("[data-slot=message-header]").TextContent);
        Assert.Equal("Read Yesterday", page.Q("[data-slot=message-footer]").TextContent);
        Assert.Equal(3, page.Dom.QueryAll("[data-slot=message-avatar]").Count);
    }

    [Fact]
    public void MarkersHaveThreeLooksAndKeepTheirRole()
    {
        var page = Open("marker");
        Assert.Equal(4, page.Dom.QueryAll("[data-slot=marker]").Count);
        Assert.Equal("separator", page.Attr("[data-slot=marker][data-variant=separator]", "data-variant"));
        Assert.Equal("status", page.Attr("[data-slot=marker][role]", "role"));
        Assert.Equal("true", page.Attr("[data-slot=marker-icon]", "aria-hidden"));
    }

    [Fact]
    public void AttachmentsShowStateSizeAndKeepActionAndTriggerSeparate()
    {
        var page = Open("attachment");
        Assert.Equal("done", page.Attr("[data-slot=attachment]", "data-state"));
        Assert.Equal("uploading", page.Dom.QueryAll("[data-slot=attachment]")[1].GetAttribute("data-state"));
        Assert.Equal("error", page.Dom.QueryAll("[data-slot=attachment]")[2].GetAttribute("data-state"));
        Assert.Equal("sm", page.Dom.QueryAll("[data-slot=attachment]")[3].GetAttribute("data-size"));
        Assert.Equal("Remove sales-dashboard.pdf", page.Attr("[data-slot=attachment-action]", "aria-label"));
        page.Dom.Click("[data-slot=attachment-action]");
        Assert.Equal("removed", page.Component.Status);
        page.Dom.Click("[data-slot=attachment-trigger]");
        Assert.Equal("opened", page.Component.Status);
    }

    [Fact]
    public void ATraceStepExpandsToItsDetail()
    {
        var page = Open("trace");
        Assert.Equal(5, page.Dom.QueryAll("[data-slot=trace-line]").Count);
        Assert.Equal("running", page.Dom.QueryAll("[data-slot=trace-line]")[3].GetAttribute("data-status"));
        Assert.Equal("false", page.Attr("[data-slot=trace-collapsible-trigger]", "aria-expanded"));
        Assert.Empty(page.Dom.QueryAll("[data-slot=trace-collapsible-content]"));
        page.Dom.Click("[data-slot=trace-collapsible-trigger]");
        Assert.Equal("true", page.Attr("[data-slot=trace-collapsible-trigger]", "aria-expanded"));
        Assert.Contains("1 file changed", page.Q("[data-slot=trace-collapsible-content]").TextContent);
        Assert.True(page.Component.TraceOpen);
    }

    [Fact]
    public void ACodeBlockShowsItsLinesAndReportsCopy()
    {
        var page = Open("code-block");
        Assert.Equal(5, page.Dom.QueryAll("[data-slot=code-block-line]").Count);
        Assert.Equal("route.ts", page.Q("[data-slot=code-block-title]").TextContent);
        Assert.Equal("typescript", page.Attr("[data-slot=code-block-code]", "data-language"));
        Assert.Equal("Copy code", page.Attr("[data-slot=code-block-copy-button]", "aria-label"));
        page.Dom.Click("[data-slot=code-block-copy-button]");
        Assert.StartsWith("import { streamText }", page.Component.Copied);
        Assert.Equal("Copied", page.Attr("[data-slot=code-block-copy-button]", "aria-label"));
    }

    [Fact]
    public void DirectionSetsTheDirAttribute()
    {
        var page = Open("direction");
        Assert.Equal("rtl", page.Attr("[data-slot=direction]", "dir"));
    }

    [Fact]
    public void TheMessageScrollerIsALogThatTheKeyboardCanReach()
    {
        var page = Open("message-scroller");
        Assert.Equal("log", page.Attr("[data-slot=message-scroller-viewport]", "role"));
        Assert.Equal("0", page.Attr("[data-slot=message-scroller-viewport]", "tabindex"));
        Assert.Equal(12, page.Dom.QueryAll("[data-slot=message]").Count);
        Assert.Empty(page.Dom.QueryAll("[data-slot=message-scroller-button]"));
    }

    [Fact]
    public void TheQuestionnaireAsksOneQuestionAtATimeAndReportsTheAnswers()
    {
        var page = Open("questionnaire");
        Assert.Equal("Question 1 of 3", page.Q("[data-slot=questionnaire-progress]").TextContent);
        Assert.Equal("1", page.Attr("[data-slot=questionnaire-progress]", "aria-valuenow"));
        Assert.Equal("radiogroup", page.Attr("[data-slot=questionnaire-choices]", "role"));
        Assert.Empty(page.Dom.QueryAll("[data-slot=questionnaire-skip]"));
        Assert.NotNull(page.Attr("[data-slot=questionnaire-previous]", "disabled"));

        page.Dom.Click("[data-slot=questionnaire-next]");
        Assert.Equal("Choose an answer to continue.", page.Q("[data-slot=questionnaire-error]").TextContent);
        Assert.Equal("Question 1 of 3", page.Q("[data-slot=questionnaire-progress]").TextContent);

        page.Dom.Press("[data-slot=questionnaire]", "b");
        Assert.Equal("true", page.Attr("[data-value=approvals]", "aria-checked"));
        page.Dom.Click("[data-slot=questionnaire-next]");
        Assert.Equal("Question 2 of 3", page.Q("[data-slot=questionnaire-progress]").TextContent);
        Assert.Equal("group", page.Attr("[data-slot=questionnaire-choices]", "role"));
        Assert.Equal("checkbox", page.Attr("[data-slot=questionnaire-choice]", "role"));

        page.Dom.Click("[data-value=progress]");
        page.Dom.Click("[data-value=risks]");
        page.Dom.Click("[data-slot=questionnaire-next]");
        Assert.Equal("Question 3 of 3", page.Q("[data-slot=questionnaire-progress]").TextContent);
        Assert.Empty(page.Dom.QueryAll("[data-slot=questionnaire-next]"));

        page.Dom.Click("[data-value=now]");
        page.Dom.Click("[data-slot=questionnaire-submit]");
        Assert.Equal("next=approvals; include=progress,risks; when=now", page.Q("[data-slot=answers]").TextContent);
    }

    [Fact]
    public void ASkippedQuestionHasNoAnswer()
    {
        var page = Open("questionnaire");
        page.Dom.Click("[data-value=timeline]");
        page.Dom.Click("[data-slot=questionnaire-next]");
        page.Dom.Click("[data-slot=questionnaire-skip]");
        Assert.Equal("Question 3 of 3", page.Q("[data-slot=questionnaire-progress]").TextContent);
        page.Dom.Click("[data-slot=questionnaire-submit]");
        Assert.Equal("next=timeline", page.Q("[data-slot=answers]").TextContent);
    }
}
