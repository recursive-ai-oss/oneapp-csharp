using OneApp.Kit;
using OneUI.Components;

namespace TextTiming;

public partial class EditorPage
{
    [State] private partial string Text { get; set; }

    public EditorPage(string text) => Text = text;
}
