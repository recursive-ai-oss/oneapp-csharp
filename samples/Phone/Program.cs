using OneApp;
using TodoSample;

/// <summary>
/// A phone-sized app: the todo list with enough rows to scroll, a text field that raises the soft keyboard and a button. On iOS the app's own
/// Main runs on a thread of its own once the window exists (see docs/mobile.md), so the entry point is a method, not top-level statements.
/// </summary>
internal static class Program
{
    internal static int Main(string[] args)
    {
        var todo = new TodoApp();
        todo.Seed(40);
        using var host = AppHost.Create(new AppOptions(todo) { Title = "OneApp Phone", AppId = "dev.recursiveai.oneapp.phone", Width = 420, Height = 800 });
        host.Run();
        return 0;
    }
}
