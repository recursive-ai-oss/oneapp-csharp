using System.Diagnostics;

namespace OneApp.Harness;

// Speech as a page sees it: the voices, an utterance spoken through the system's service, and the events it raised, in order.
internal sealed partial class Verbs
{
    private Verb SpeechVerb => new("speech",
        "Reports the speech service and the utterances' events, and drives AppHost.SpeechSynthesis. Returns {available, reason, capabilities, speaking, pending, paused, voiceCount, voices[{voiceURI, name, lang, default, localService}], trace[{utterance, type, elapsed, charIndex, charLength, error}]}. "
        + "'trace' lists the events since the host started, oldest first (start, boundary, pause, resume, end, error), at most 512. 'voices' holds at most 'voiceLimit' voices (default 10), those whose language starts with 'voiceLang' when given. "
        + "'speak' queues an utterance with 'lang', 'voice' (a voiceURI or a name from 'voices'), 'rate', 'pitch' and 'volume'; 'silent' speaks it at volume 0 so nothing is heard; 'cancel', 'pause' and 'resume' act as the Web Speech calls do, after the speak. "
        + "'sinceUtterance' skips the events of earlier utterances. 'waitMs' then runs the app until nothing is speaking or queued, or that long has passed. The system's own service is used; a machine with none reports available false and each utterance ends with synthesis-unavailable.",
        Schema(Props(
            Prop("speak", "string", "Text to say."),
            Prop("lang", "string", "Language tag for the utterance."),
            Prop("voice", "string", "A voiceURI or name from 'voices'."),
            Prop("rate", "number", "0.1 to 10.", ",\"minimum\":0.1,\"maximum\":10"),
            Prop("pitch", "number", "0 to 2.", ",\"minimum\":0,\"maximum\":2"),
            Prop("volume", "number", "0 to 1.", ",\"minimum\":0,\"maximum\":1"),
            Prop("silent", "boolean", "Speak at volume 0."),
            Prop("cancel", "boolean", "Call cancel()."),
            Prop("pause", "boolean", "Call pause()."),
            Prop("resume", "boolean", "Call resume()."),
            Prop("voiceLimit", "integer", "How many voices to list (default 10).", ",\"minimum\":0,\"maximum\":1000"),
            Prop("voiceLang", "string", "List only voices whose language starts with this."),
            Prop("sinceUtterance", "integer", "List only the events of utterances numbered from this (the first is 1).", ",\"minimum\":1"),
            Prop("waitMs", "integer", "Run the app until nothing is speaking or queued, at most this long.", ",\"minimum\":0,\"maximum\":600000"))), true,
        a =>
        {
            var speech = _host.SpeechSynthesis;
            var voices = speech.GetVoices();
            if (a.String("speak") is { } text)
            {
                var utterance = new SpeechSynthesisUtterance(text);
                if (a.String("lang") is { } lang)
                {
                    utterance.Lang = lang;
                }

                if (a.String("voice") is { } voice)
                {
                    utterance.Voice = voices.FirstOrDefault(v => v.VoiceUri == voice) ?? voices.FirstOrDefault(v => v.Name == voice)
                        ?? throw new HarnessException("no_match", $"No voice is called '{voice}'.");
                }

                utterance.Rate = a.Number("rate") ?? 1;
                utterance.Pitch = a.Number("pitch") ?? 1;
                utterance.Volume = a.Bool("silent") == true ? 0 : a.Number("volume") ?? 1;
                speech.Speak(utterance);
            }

            if (a.Bool("pause") == true)
            {
                speech.Pause();
            }

            if (a.Bool("resume") == true)
            {
                speech.Resume();
            }

            if (a.Bool("cancel") == true)
            {
                speech.Cancel();
            }

            if (a.Int("waitMs", 0, 600000) is { } wait)
            {
                var clock = Stopwatch.StartNew();
                do
                {
                    _host.Step(10);
                }
                while ((speech.Speaking || speech.Pending) && clock.ElapsedMilliseconds < wait && !_host.IsClosed);
            }
            else
            {
                Settle();
            }

            voices = speech.GetVoices();
            var prefix = a.String("voiceLang");
            var limit = a.Int("voiceLimit", 0, 1000) ?? 10;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("available", speech.IsAvailable);
            w.WriteString("reason", speech.UnavailableReason);
            w.WriteStartArray("capabilities");
            if (speech.Capabilities is { } caps)
            {
                if (caps.Voices)
                {
                    w.WriteStringValue("voices");
                }

                if (caps.WordBoundaries)
                {
                    w.WriteStringValue("wordBoundaries");
                }

                if (caps.Pause)
                {
                    w.WriteStringValue("pause");
                }

                if (caps.Pitch)
                {
                    w.WriteStringValue("pitch");
                }

                if (caps.Volume)
                {
                    w.WriteStringValue("volume");
                }
            }

            w.WriteEndArray();
            w.WriteBoolean("speaking", speech.Speaking);
            w.WriteBoolean("pending", speech.Pending);
            w.WriteBoolean("paused", speech.Paused);
            w.WriteNumber("voiceCount", voices.Count);
            w.WriteStartArray("voices");
            foreach (var v in voices.Where(v => prefix is null || v.Lang.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Take(limit))
            {
                w.WriteStartObject();
                w.WriteString("voiceURI", v.VoiceUri);
                w.WriteString("name", v.Name);
                w.WriteString("lang", v.Lang);
                w.WriteBoolean("default", v.IsDefault);
                w.WriteBoolean("localService", v.LocalService);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteStartArray("trace");
            var since = a.Int("sinceUtterance", 1, int.MaxValue) ?? 1;
            foreach (var e in speech.Trace.Where(e => e.Utterance >= since))
            {
                w.WriteStartObject();
                w.WriteNumber("utterance", e.Utterance);
                w.WriteString("type", e.Type);
                w.WriteNumber("elapsed", Math.Round(e.ElapsedSeconds, 3));
                w.WriteNumber("charIndex", e.CharIndex);
                w.WriteNumber("charLength", e.CharLength);
                w.WriteString("error", e.Error);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
