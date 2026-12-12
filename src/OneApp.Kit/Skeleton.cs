using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// A pulsing placeholder for content that is still loading. It has no size of its own: set <c>style</c> or <c>class</c> on the tag
/// (for example <c>style="width: 250px; height: 16px"</c>, or a 48 px square with <c>style="border-radius: 9999px"</c> for an avatar).
/// </summary>
/// <remarks>The pulse is a CSS animation, so the page repaints about every frame while a skeleton is on screen. Hidden from assistive technology. All members are for the UI thread.</remarks>
public partial class Skeleton
{
}
