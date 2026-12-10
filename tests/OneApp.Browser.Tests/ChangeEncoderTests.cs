using System.Text;
using OneApp.Browser.Internal;
using OneUI.Components;
using OneUI.Components.Reference;

namespace OneApp.Browser.Tests;

public class ChangeEncoderTests
{
    /// <summary>A reader that follows the layout documented on <see cref="ChangeEncoder"/>, as the bridge module does.</summary>
    private sealed class Decoded
    {
        public int Format, Version, Count;
        public long Sequence;
        public List<string> Strings = [];
        public List<(ChangeKind Kind, int[] Ints)> Ops = [];
        public List<object?> Typed = [];

        public static Decoded Read(ReadOnlySpan<byte> packed)
        {
            byte[] b = packed.ToArray();
            int p = 0;
            ulong V()
            {
                ulong r = 0;
                int shift = 0;
                byte x;
                do
                {
                    x = b[p++];
                    r |= (ulong)(x & 0x7f) << shift;
                    shift += 7;
                }
                while ((x & 0x80) != 0);
                return r;
            }

            double ReadDouble()
            {
                double v = BitConverter.ToDouble(b, p);
                p += 8;
                return v;
            }

            var d = new Decoded { Format = (int)V(), Version = (int)V(), Sequence = (long)V() };
            int strings = (int)V(), poolBytes = (int)V();
            d.Count = (int)V();
            int[] lengths = [.. Enumerable.Range(0, strings).Select(_ => (int)V())];
            string pool = Encoding.UTF8.GetString(b, p, poolBytes);
            p += poolBytes;
            int at = 0;
            foreach (int len in lengths)
            {
                d.Strings.Add(pool.Substring(at, len));
                at += len;
            }

            for (int i = 0; i < d.Count; i++)
            {
                var kind = (ChangeKind)b[p++];
                int n = kind switch
                {
                    ChangeKind.Insert or ChangeKind.Move => 3,
                    ChangeKind.Remove => 1,
                    ChangeKind.SetAttribute or ChangeKind.SetStyle or ChangeKind.SetProperty or ChangeKind.AddStyleSheet => kind == ChangeKind.AddStyleSheet ? 2 : 3,
                    _ => 2,
                };
                d.Ops.Add((kind, [.. Enumerable.Range(0, n).Select(_ => (int)V())]));
                if (kind == ChangeKind.SetProperty && d.Version >= 4)
                {
                    var pk = (PropertyKind)b[p++];
                    d.Typed.Add(pk switch
                    {
                        PropertyKind.Boolean => b[p++] != 0,
                        PropertyKind.Number => ReadDouble(),
                        PropertyKind.Null => null,
                        _ => pk.ToString(),
                    });
                }
            }

            return d;
        }
    }

    [Fact]
    public void RoundTripsEveryKindWithNonAsciiText()
    {
        var changes = new List<Change>
        {
            new(ChangeKind.CreateElement, 2, Name: "div"),
            new(ChangeKind.CreateText, 3, Value: "héllo 🙂 \ud800"),
            new(ChangeKind.Insert, 2, 3),
            new(ChangeKind.Insert, 1, 2, 0),
            new(ChangeKind.SetAttribute, 2, Name: "class", Value: "a b"),
            new(ChangeKind.AddClass, 2, Name: "a"),
            new(ChangeKind.SetStyle, 2, Name: "--x", Value: "1px"),
            new(ChangeKind.SetProperty, 2, Name: "value", Value: "1px"),
            new(ChangeKind.AddListener, 2, Name: "click"),
            new(ChangeKind.AddStyleSheet, Node: 0, Name: "k", Value: "p{color:red}"),
            new(ChangeKind.Remove, 2),
        };
        var set = MakeSet(7, changes);
        var enc = new ChangeEncoder();
        Decoded d = Decoded.Read(enc.Encode(set));

        Assert.Equal(ChangeEncoder.Format, d.Format);
        Assert.Equal(set.Version, d.Version);
        Assert.Equal(7, d.Sequence);
        Assert.Equal(changes.Select(c => c.Kind), d.Ops.Select(o => o.Kind));
        Assert.Contains("héllo 🙂 \ufffd", d.Strings);
        Assert.Equal(d.Strings.Count, d.Strings.Distinct().Count());
        Assert.Equal("div", d.Strings[d.Ops[0].Ints[1]]);
        Assert.Equal([1, 2, 0], d.Ops[3].Ints);
    }

    [Fact]
    public void TheWindowAndDocumentListenersCrossAsTheTopOfTheUnsignedRange()
    {
        var changes = new List<Change>
        {
            new(ChangeKind.AddListener, ChangeSetProtocol.WindowNode, Name: "resize"),
            new(ChangeKind.AddListener, ChangeSetProtocol.DocumentNode, Name: "visibilitychange"),
            new(ChangeKind.RemoveListener, ChangeSetProtocol.WindowNode, Name: "resize"),
        };
        Decoded d = Decoded.Read(new ChangeEncoder().Encode(MakeSet(1, changes)));
        Assert.Equal(5, d.Version);
        // The bridge reads these as 4294967295 and 4294967294; the test's reader narrows them to int, which is the id again.
        Assert.Equal([ChangeSetProtocol.WindowNode, ChangeSetProtocol.DocumentNode, ChangeSetProtocol.WindowNode], d.Ops.Select(o => o.Ints[0]));
        Assert.Throws<OverflowException>(() => new ChangeEncoder().Encode(MakeSet(2, [new Change(ChangeKind.AddListener, -3, Name: "resize")])));
    }

    [Fact]
    public void ATypedPropertyCrossesWithItsKindAndExactNumber()
    {
        var changes = new List<Change>
        {
            new(ChangeKind.SetProperty, 2, Name: "volume", Value: "0.1") { ValueKind = PropertyKind.Number, Number = 0.1 },
            new(ChangeKind.SetProperty, 2, Name: "muted", Value: "false") { ValueKind = PropertyKind.Boolean, Number = 0 },
            new(ChangeKind.SetProperty, 2, Name: "src", Value: null) { ValueKind = PropertyKind.Null },
            new(ChangeKind.SetProperty, 2, Name: "title", Value: "t") { ValueKind = PropertyKind.Text },
            new(ChangeKind.SetProperty, 2, Name: "big", Value: "NaN") { ValueKind = PropertyKind.Number, Number = double.NaN },
            new(ChangeKind.Remove, 2),
        };
        Decoded d = Decoded.Read(new ChangeEncoder().Encode(MakeSet(1, changes)));
        Assert.Equal(changes.Select(c => c.Kind), d.Ops.Select(o => o.Kind));
        Assert.Equal(0.1, d.Typed[0]);
        Assert.Equal(false, d.Typed[1]);
        Assert.Null(d.Typed[2]);
        Assert.Equal("Text", d.Typed[3]);
        Assert.True(double.IsNaN((double)d.Typed[4]!));
    }

    [Fact]
    public void RepeatedStringsAreSentOnceAndTheBufferIsReused()
    {
        var enc = new ChangeEncoder();
        var many = Enumerable.Range(2, 500).Select(i => new Change(ChangeKind.CreateElement, i, Name: "li")).ToList();
        Decoded d = Decoded.Read(enc.Encode(MakeSet(1, many)));
        Assert.Equal(["li"], d.Strings);
        Decoded d2 = Decoded.Read(enc.Encode(MakeSet(2, [new Change(ChangeKind.Remove, 9)])));
        Assert.Equal(2, d2.Sequence);
        Assert.Empty(d2.Strings);
    }

    [Fact]
    public void EncodesARealCommitFromAComponent()
    {
        var sink = new CapturingSink();
        var ctx = new UiContext(sink);
        ctx.Mount(new Hello());
        Decoded d = Decoded.Read(new ChangeEncoder().Encode(sink.Sets[0]));
        Assert.Equal(sink.Sets[0].Changes.Count, d.Count);
        Assert.Contains("section", d.Strings);
    }

    private static ChangeSet MakeSet(long sequence, List<Change> changes) =>
        (ChangeSet)Activator.CreateInstance(typeof(ChangeSet), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, [sequence, changes.ToArray()], null)!;

    private sealed class CapturingSink : IChangeSink
    {
        public List<ChangeSet> Sets { get; } = [];

        public void Apply(ChangeSet changes) => Sets.Add(changes);
    }

    private sealed class Hello : Component
    {
        protected override void Build(Scope scope, int parent, int before)
        {
            int el = scope.Context.CreateElement("section");
            scope.Context.Insert(parent, el, before);
        }
    }
}

public class ProxyCacheTests
{
    private sealed class Proxy : IDisposable
    {
        public bool Disposed;

        public void Dispose() => Disposed = true;
    }

    private sealed class Host : IElementProxyHost
    {
        public int Asked;

        public object GetProxy(int node, string tag)
        {
            Asked++;
            return new Proxy();
        }
    }

    [Fact]
    public void OneProxyPerNodeAndRemovedNodesAreDroppedAndDisposed()
    {
        var host = new Host();
        var alive = new HashSet<int>();
        var cache = new ProxyCache(host, alive.Contains);
        var kept = new List<Proxy>();
        for (int round = 0; round < 50; round++)
        {
            int node = round + 2;
            alive.Add(node);
            var p = (Proxy)cache.GetProxy(node, "x-a");
            Assert.Same(p, cache.GetProxy(node, "x-a"));
            kept.Add(p);
            if (round >= 3)
            {
                alive.Remove(node - 3);
                cache.Prune();
            }
        }

        Assert.Equal(50, host.Asked);
        Assert.True(cache.Count <= 4, $"count {cache.Count}");
        Assert.True(kept[0].Disposed);
        Assert.False(kept[^1].Disposed);
    }
}
