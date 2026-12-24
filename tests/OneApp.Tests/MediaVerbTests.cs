#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The media harness verb: lists the page's audio and video elements, drives one, and shows the state a person sees.</summary>
[Collection("Harness listeners")]
public sealed class MediaVerbTests : IDisposable
{
    private readonly HarnessTests _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public void TheMediaVerbListsPlaysSeeksAndReportsAVideo()
    {
        var clip = new Uri(Path.Combine(AppContext.BaseDirectory, "TestMedia", "clip.mp4")).AbsoluteUri;
        using var host = _harness.Start(html: $"<body style='margin:0'><video id=v src='{clip}' controls style='display:block;width:320px;height:180px'></video><p id=other>text</p></body>");
        HarnessTests.Drive(host, null, async s =>
        {
            var listed = await s.Call("media", "{}");
            Assert.False(listed.IsError, listed.Json.ToString());
            Assert.Equal(1, listed.Json.GetProperty("media").GetArrayLength());
            for (var i = 0; i < 100 && (await s.Call("media", "{\"selector\":\"#v\"}")).Json.GetProperty("media")[0].GetProperty("readyState").GetInt32() < 4; i++)
            {
                await Task.Delay(50);
            }

            var m = (await s.Call("media", "{\"selector\":\"#v\"}")).Json.GetProperty("media")[0];
            Assert.SkipWhen(m.GetProperty("error").ValueKind != System.Text.Json.JsonValueKind.Null && m.GetProperty("error").GetProperty("code").GetString() == "srcNotSupported", "no H.264 decoder here");
            Assert.Equal("video", m.GetProperty("tag").GetString());
            Assert.Equal(320, m.GetProperty("videoWidth").GetInt32());
            Assert.True(m.GetProperty("paused").GetBoolean());

            var sought = (await s.Call("media", "{\"selector\":\"#v\",\"seek\":1.5,\"volume\":0.5,\"muted\":true}")).Json.GetProperty("media")[0];
            Assert.Equal(0.5, sought.GetProperty("volume").GetDouble(), 3);
            Assert.True(sought.GetProperty("muted").GetBoolean());
            var playing = (await s.Call("media", "{\"selector\":\"#v\",\"play\":true}")).Json.GetProperty("media")[0];
            Assert.False(playing.GetProperty("paused").GetBoolean());
            // Playback starts when the decoder has sound for the clock and a picture to show, which on a busy machine is later than any fixed delay; wait for what the
            // test is about, with a bound only so a hang ends.
            System.Text.Json.JsonElement later = default;
            for (var i = 0; i < 400; i++)
            {
                await Task.Delay(50);
                later = (await s.Call("media", "{\"selector\":\"#v\"}")).Json.GetProperty("media")[0];
                if (later.GetProperty("currentTime").GetDouble() > 1.5 && later.GetProperty("picturesShown").GetInt64() > 1)
                {
                    break;
                }
            }

            Assert.True(later.GetProperty("currentTime").GetDouble() > 1.5, "time " + later.GetProperty("currentTime"));
            Assert.True(later.GetProperty("picturesShown").GetInt64() > 1, "shown " + later.GetProperty("picturesShown"));

            var notMedia = await s.Call("media", "{\"selector\":\"#other\",\"play\":true}");
            Assert.True(notMedia.IsError);
            return 0;
        });
    }

    [Fact]
    public void TheMediaVerbAnswersWhenAHandlerChangesThePage()
    {
        using var host = AppHost.Create(new AppOptions(new MediaStage { Src = Silence() }) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 300, Harness = "unix:auto" });
        HarnessTests.Drive(host, null, async s =>
        {
            var set = await s.Call("media", "{\"selector\":\"#clip\",\"volume\":0.5,\"muted\":true}");
            Assert.False(set.IsError, set.Json.ToString());
            Assert.Equal(0.5, set.Json.GetProperty("media")[0].GetProperty("volume").GetDouble(), 3);
            return 0;
        });
    }

    // A tenth of a second of silence as a WAV data: address.
    private static string Silence()
    {
        var bytes = new MemoryStream();
        using (var w = new BinaryWriter(bytes))
        {
            const int n = 1600;
            w.Write("RIFF"u8);
            w.Write(36 + n);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(8000);
            w.Write(16000);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(n);
            w.Write(new byte[n]);
        }

        return "data:audio/wav;base64," + Convert.ToBase64String(bytes.ToArray());
    }
}
#endif
