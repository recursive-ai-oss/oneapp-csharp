using System.Reflection;
using OneApp;
using OneRender.Interaction;

// Shows the version this build was made with and how many times the app has been started by this user. The count lives in the user's own data
// folder, outside anything an installer writes, so it survives an upgrade and is still there after an uninstall.
const string AppId = "org.recursiveai.Installable";

var version = (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown").Split('+')[0];
var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppId);
Directory.CreateDirectory(dataDir);
var countFile = Path.Combine(dataDir, "launches.txt");
var launches = (File.Exists(countFile) && int.TryParse(File.ReadAllText(countFile), out var n) ? n : 0) + 1;
File.WriteAllText(countFile, launches.ToString(System.Globalization.CultureInfo.InvariantCulture));

string Html()
{
    using var stream = typeof(Program).Assembly.GetManifestResourceStream("Page.html")!;
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

void Wire(InteractivePage page)
{
    page.SetTextContent(page.FindElement("version"), version);
    page.SetTextContent(page.FindElement("launches"), $"Started {launches} time{(launches == 1 ? "" : "s")} by this user");
    page.SetTextContent(page.FindElement("where"), "Data: " + dataDir);
}

var options = new AppOptions(Html()) { Title = "Installable " + version, Width = 640, Height = 420, AppId = AppId, Setup = Wire };
using var host = AppHost.Create(options);
host.Run();
return 0;
