using System.Globalization;
using System.Text.Json;

namespace OneApp.Harness;

internal sealed partial class Verbs
{
    private static Verb MemoryVerb => new("memory",
        "What the app's process holds: {\"rssBytes\", \"anonBytes\", \"fileBytes\", \"managed\": {heapBytes, committedBytes, fragmentedBytes, allocatedBytes, gen0, gen1, gen2}}. rssBytes is the resident size; anonBytes and fileBytes split it where the system reports that (Linux: the private memory of the process against mapped files and libraries, so a graphics driver's mappings show in fileBytes). With 'collect' the verb first runs a full blocking collection, so 'managed' shows what the app really keeps.",
        Schema(Props(Prop("collect", "boolean", "Run a full, compacting collection first (default false)."))), false,
        a =>
        {
            if (a.Bool("collect") == true)
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }

            var (rss, anon, file) = ReadResident();
            var info = GC.GetGCMemoryInfo();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("pid", Environment.ProcessId);
            w.WriteNumber("rssBytes", rss);
            if (anon >= 0)
            {
                w.WriteNumber("anonBytes", anon);
                w.WriteNumber("fileBytes", file);
            }

            w.WriteStartObject("managed");
            w.WriteNumber("heapBytes", info.HeapSizeBytes);
            w.WriteNumber("committedBytes", info.TotalCommittedBytes);
            w.WriteNumber("fragmentedBytes", info.FragmentedBytes);
            w.WriteNumber("allocatedBytes", GC.GetTotalMemory(false));
            w.WriteNumber("gen0", GC.CollectionCount(0));
            w.WriteNumber("gen1", GC.CollectionCount(1));
            w.WriteNumber("gen2", GC.CollectionCount(2));
            w.WriteEndObject();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    // Resident bytes of this process; the anonymous/file split comes from /proc on Linux and is -1 elsewhere.
    private static (long Rss, long Anon, long File) ReadResident()
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                long rss = -1, anon = -1, file = -1;
                foreach (var line in File.ReadLines("/proc/self/status"))
                {
                    if (line.StartsWith("VmRSS:", StringComparison.Ordinal))
                    {
                        rss = Kb(line);
                    }
                    else if (line.StartsWith("RssAnon:", StringComparison.Ordinal))
                    {
                        anon = Kb(line);
                    }
                    else if (line.StartsWith("RssFile:", StringComparison.Ordinal))
                    {
                        file = Kb(line);
                    }
                }

                if (rss >= 0)
                {
                    return (rss, anon, file);
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return (System.Diagnostics.Process.GetCurrentProcess().WorkingSet64, -1, -1);
    }

    private static long Kb(string line)
    {
        var digits = line.AsSpan(line.IndexOf(':') + 1).Trim();
        var end = digits.IndexOf(' ');
        if (end >= 0)
        {
            digits = digits[..end];
        }

        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var kb) ? checked(kb * 1024) : -1;
    }
}
