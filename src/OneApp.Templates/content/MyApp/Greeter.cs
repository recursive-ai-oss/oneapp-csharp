namespace MyApp;

/// <summary>
/// The app's rules, as a plain class with no UI types, so a test can call it directly. The page below shows what it returns
/// and passes the person's input back to it.
/// </summary>
public sealed class Greeter
{
    /// <summary>The greeting for a name; a blank name greets the world.</summary>
    public string Greeting(string name) => name.Trim().Length == 0 ? "Hello, World" : $"Hello, {name.Trim()}";

    /// <summary>The button's text for a number of clicks.</summary>
    public string ClickLabel(int clicks) => clicks == 1 ? "Clicked 1 time" : $"Clicked {clicks} times";
}
