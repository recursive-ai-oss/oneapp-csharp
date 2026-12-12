using NetProbeSample;

// Runs the network steps against the test server (tools/web/net-server.mjs) and prints a line each: NetProbe http://127.0.0.1:4300
if (args.Length != 1)
{
    Console.Error.WriteLine("usage: NetProbe <server origin>");
    return 2;
}

var failed = 0;
await NetProbe.RunAsync(args[0], line =>
{
    Console.WriteLine(line);
    if (line.StartsWith("fail", StringComparison.Ordinal))
    {
        failed++;
    }
});
return failed == 0 ? 0 : 1;
