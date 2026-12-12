using OneUI.Components;

namespace NetProbeSample;

/// <summary>Runs <see cref="NetProbe"/> against the server named by the element's <c>server</c> attribute and shows each line.</summary>
public partial class NetProbePage
{
    [State]
    public partial string Log { get; set; }

    public string Server { get; set; } = "";

    public NetProbePage() => Log = "ready";

    private void Run() => _ = RunAsync();

    private async Task RunAsync()
    {
        Log = "";
        await NetProbe.RunAsync(Server, line => Log += line + "\n");
        Log += "done\n";
    }
}
