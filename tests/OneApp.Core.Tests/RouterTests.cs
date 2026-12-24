using OneApp.Navigation;

namespace OneApp.Core.Tests;

public sealed class RouterTests
{
    private static Router Make(string initial = "/")
    {
        var routes = new RouteTable()
            .Add("home", "/")
            .Add("list", "/deployments")
            .Add("detail", "/deployments/{id}")
            .Add("docs", "/docs/{*page}")
            .Add("settings", "/settings");
        return new Router(routes, initial);
    }

    [Fact]
    public void AUrlNoRouteMatchesStillMovesAndHasAnEmptyName()
    {
        var r = Make("/");
        Assert.True(r.Push("/nowhere"));
        Assert.Equal("", r.Current.Name);
        Assert.Equal("/nowhere", r.Current.Url);
        Assert.True(r.Back());
        Assert.Equal("home", r.Current.Name);
        Assert.True(r.Open("/also/nowhere"));
        Assert.False(r.Open("/also/nowhere"));
        Assert.False(r.Open("a\\b"));
    }

    [Fact]
    public void MatchesPatternsAndDecodesParameters()
    {
        var r = Make("/deployments/a%20b?tab=logs&x=1");
        Assert.Equal("detail", r.Current.Name);
        Assert.Equal("a b", r.Current.Param("id"));
        Assert.Equal("logs", r.Current.Query("tab"));
        Assert.Equal("/deployments/a%20b?tab=logs&x=1", r.Current.Url);
        Assert.Equal("", r.Current.Param("nope"));
        Assert.True(Make("/deployments/42").Current.TryGetInt("id", out var id) && id == 42);
        Assert.Equal("docs", Make("/docs/a/b/c").Current.Name);
        Assert.Equal("a/b/c", Make("/docs/a/b/c").Current.Param("page"));
        Assert.Equal("", Make("/nothing/here").Current.Name);
        Assert.Equal("list", Make("/deployments/").Current.Name);
    }

    [Fact]
    public void BuildsUrlsFromNamesAndEncodesValues()
    {
        var r = Make();
        Assert.Equal("/deployments/a%2Fb", r.Url("detail", ("id", "a/b")));
        Assert.Equal("/deployments/7?tab=logs%20now", r.Url("detail", ("id", "7"), ("tab", "logs now")));
        Assert.Equal("/", r.Url("home"));
        Assert.Throws<ArgumentException>(() => r.Url("detail"));
        Assert.Throws<ArgumentException>(() => r.Url("missing"));
    }

    [Fact]
    public void PushBackForwardKeepTheSameEntries()
    {
        var r = Make();
        var home = r.Current;
        Assert.True(r.Push("/deployments"));
        var list = r.Current;
        Assert.True(r.Push("/deployments/9"));
        var detail = r.Current;
        Assert.Equal([home.Id, list.Id, detail.Id], r.Stack.Select(e => e.Id));
        Assert.True(r.CanGoBack);
        Assert.True(r.Back());
        Assert.Same(list, r.Current);
        Assert.True(r.CanGoForward);
        Assert.Equal([home.Id, list.Id], r.Stack.Select(e => e.Id));
        Assert.True(r.Forward());
        Assert.Same(detail, r.Current);
        Assert.False(r.CanGoForward);
        Assert.True(r.Back() && r.Back());
        Assert.False(r.Back());
        Assert.Same(home, r.Current);
    }

    [Fact]
    public void EntriesKeepTheForwardScreensUntilANewPushDropsThem()
    {
        var r = Make();
        r.Push("/deployments");
        r.Push("/deployments/1");
        r.Back();
        Assert.Equal(r.Stack.Concat(r.ForwardEntries).Select(e => e.Id), r.Entries.Select(e => e.Id));
        Assert.Equal(3, r.Entries.Count);
        r.Push("/settings");
        Assert.Equal(3, r.Entries.Count);
        Assert.Empty(r.ForwardEntries);
    }

    [Fact]
    public void PushingTheCurrentUrlDoesNothingAndANewPushDropsForward()
    {
        var r = Make("/deployments");
        Assert.False(r.Push("/deployments"));
        r.Push("/settings");
        r.Back();
        Assert.True(r.CanGoForward);
        r.Push("/deployments/1");
        Assert.False(r.CanGoForward);
    }

    [Fact]
    public void ReplaceAndResetShapeTheStack()
    {
        var r = Make();
        r.Push("/deployments");
        r.Replace("/settings");
        Assert.Equal(2, r.Stack.Count);
        Assert.Equal("settings", r.Current.Name);
        r.Push("/deployments/3");
        r.Reset("/deployments");
        Assert.Single(r.Stack);
        Assert.False(r.CanGoBack);
    }

    [Fact]
    public void GoToJumpsSeveralEntriesAndKeepsTheRestForForward()
    {
        var r = Make();
        var home = r.Current;
        r.Push("/deployments");
        r.Push("/deployments/1");
        r.Push("/settings");
        var seen = new List<NavigationKind>();
        r.Navigated += e => seen.Add(e.Kind);
        Assert.True(r.GoTo(home.Id));
        Assert.Equal([NavigationKind.Back], seen);
        Assert.Equal(3, r.ForwardEntries.Count);
        Assert.Equal("list", r.ForwardEntries[0].Name);
        var last = r.ForwardEntries[2];
        Assert.True(r.GoTo(last.Id));
        Assert.Equal(4, r.Stack.Count);
        Assert.Equal(NavigationKind.Forward, seen[^1]);
        Assert.False(r.GoTo(9999));
        Assert.True(r.GoTo(r.Current.Id));
    }

    [Fact]
    public void TheGuardCanRefuseEveryKindOfMove()
    {
        var r = Make();
        r.Push("/deployments");
        var asked = new List<(NavigationKind, string)>();
        r.Guard = req =>
        {
            asked.Add((req.Kind, req.ToUrl));
            return false;
        };
        Assert.False(r.Push("/settings"));
        Assert.False(r.Back());
        Assert.False(r.Replace("/settings"));
        Assert.False(r.Reset("/"));
        Assert.Equal("list", r.Current.Name);
        Assert.Equal(4, asked.Count);
        Assert.Equal((NavigationKind.Back, "/"), asked[1]);
    }

    [Fact]
    public void EventsCarryKindAndPrevious()
    {
        var r = Make();
        var got = new List<NavigationEvent>();
        r.Navigated += got.Add;
        r.Push("/settings");
        r.Back();
        Assert.Equal(NavigationKind.Push, got[0].Kind);
        Assert.Equal("settings", got[0].Entry.Name);
        Assert.Equal("home", got[0].Previous!.Name);
        Assert.Equal(NavigationKind.Back, got[1].Kind);
    }

    [Fact]
    public void TitlesAreSetOnTheCurrentEntryAndAnnounced()
    {
        var r = Make();
        var titles = new List<string?>();
        r.TitleChanged += e => titles.Add(e.Title);
        r.SetTitle("Home");
        r.SetTitle("Home");
        r.Push("/settings");
        r.SetTitle("Settings");
        Assert.Equal(["Home", "Settings"], titles);
        Assert.Equal("Home", r.Stack[0].Title);
    }

    [Fact]
    public void TheStackIsCappedAndTheOldestEntryDrops()
    {
        var r = Make();
        for (var i = 0; i < Router.MaxDepth + 5; i++)
        {
            r.Push("/deployments/" + i);
        }

        Assert.Equal(Router.MaxDepth, r.Stack.Count);
        Assert.Equal("/deployments/" + (Router.MaxDepth + 4), r.Current.Url);
    }

    [Theory]
    [InlineData("")]
    [InlineData("deployments")]
    [InlineData("//evil.example/x")]
    [InlineData("/a/../b")]
    [InlineData("/a/%2e%2e/b")]
    [InlineData("/a\\b")]
    [InlineData("/a\u0001b")]
    [InlineData("/a/%2F/b")]
    public void MalformedUrlsAreRefused(string url)
    {
        var r = Make();
        Assert.Throws<ArgumentException>(() => r.Push(url));
        Assert.False(Router.TryNormalize(url, out _));
        Assert.Single(r.Stack);
    }

    [Fact]
    public void TooLongOrTooDeepUrlsAreRefused()
    {
        Assert.False(Router.TryNormalize("/" + new string('a', 3000), out _));
        Assert.False(Router.TryNormalize("/" + string.Join('/', Enumerable.Repeat("a", 40)), out _));
        Assert.False(Router.TryNormalize("/?" + string.Join('&', Enumerable.Range(0, 70).Select(i => "k" + i + "=1")), out _));
    }

    [Theory]
    [InlineData("myapp://deployments/42", "/deployments/42")]
    [InlineData("myapp:///deployments/42?tab=logs", "/deployments/42?tab=logs")]
    [InlineData("myapp:settings", "/settings")]
    [InlineData("/settings", "/settings")]
    public void DeepLinksBecomeRoutes(string link, string expected)
    {
        var r = Make();
        Assert.True(r.Open(link));
        Assert.Equal(expected, r.Current.Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("1abc://x")]
    [InlineData("myapp://a/../b")]
    [InlineData("http://[")]
    [InlineData("https://[::1/x")]
    public void MalformedDeepLinksAreIgnored(string? link)
    {
        var r = Make();
        Assert.False(r.Open(link));
        Assert.Single(r.Stack);
    }

    [Fact]
    public void RouteTableRejectsBadPatterns()
    {
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "x"));
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "/{}"));
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "/{id}/{id}"));
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "/{*rest}/more"));
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "/pre{id}"));
        Assert.Throws<ArgumentException>(() => new RouteTable().Add("a", "/a").Add("a", "/b"));
    }

    [Theory]
    [InlineData("https://example.org/item/5", "/item/5")]
    [InlineData("HTTP://user@example.org:8080/item/5?a=1#top", "/item/5?a=1")]
    [InlineData("https://example.org?a=1", "/?a=1")]
    public void AWebLinkIsRoutedByItsPathWithoutTheServer(string link, string url)
    {
        var router = new Router(new RouteTable().Add("start", "/start"), "/start");
        Assert.True(router.Open(link));
        Assert.Equal(url, router.Current.Url);
    }

    [Fact]
    public void ARepeatedQueryNameStaysInTheUrlAndTheLastValueCounts()
    {
        var router = new Router(new RouteTable(), "/");
        router.Push("/item/1?tab=logs&tab=runs");
        Assert.Equal("/item/1?tab=logs&tab=runs", router.Current.Url);
        Assert.Equal("runs", router.Current.Query("tab"));
    }
}
