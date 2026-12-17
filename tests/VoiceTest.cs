using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading;
using System.Windows.Threading;

namespace LinguaJet
{
    // By default all WAV data stays in memory. --silent-device also tests
    // the Windows audio driver with a short buffer of zeroes. No microphone.
    internal static class VoiceTest
    {
        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine("PASS " + description);
        }

        private static void Await(Func<bool> ready)
        {
            var frame = new DispatcherFrame();
            var clock = Stopwatch.StartNew();
            var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            poll.Tick += delegate { if (ready() || clock.ElapsedMilliseconds > 20000) frame.Continue = false; };
            poll.Start();
            Dispatcher.PushFrame(frame);
            poll.Stop();
            if (!ready()) throw new TimeoutException("No speech completion callback");
        }

        private static byte[] SilentWave(int milliseconds)
        {
            int bytes = milliseconds * 32;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x46464952); writer.Write(bytes + 36); writer.Write(0x45564157);
                writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(16000); writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
                writer.Write(0x61746164); writer.Write(bytes); writer.Write(new byte[bytes]);
                return stream.ToArray();
            }
        }

        private static void TestDevice()
        {
            var timer = Stopwatch.StartNew();
            using (var done = new ManualResetEventSlim())
            using (var audio = new PcmPlayback(SilentWave(650), playback => done.Set()))
            {
                Thread.Sleep(100);
                audio.SetPaused(true);
                Check(!done.Wait(750), "WinMM held a 650 ms silent buffer for 750 ms");
                audio.SetPaused(false);
                Check(done.Wait(4000), "WinMM finished after resume, " + timer.ElapsedMilliseconds + " ms total");
            }
        }

        private static void TestProsody(string language)
        {
            var timer = Stopwatch.StartNew();
            using (var synth = new SpeechSynthesizer())
            using (var stream = new MemoryStream())
            {
                var voice = synth.GetInstalledVoices().First(v => v.Enabled &&
                            v.VoiceInfo.Culture.TwoLetterISOLanguageName == language).VoiceInfo;
                synth.SelectVoice(voice.Name);
                synth.SetOutputToWaveStream(stream);
                string text = language == "zh" ? "准备好了吗？太好了！\n我们，出发吧。" : "Ready? Excellent!\nNow, let's go.";
                synth.SpeakSsml(Voice.Prosody(text, voice.Culture));
                synth.SetOutputToNull();
                Check(stream.Length > 44, "SSML question, emphasis and breaks " + language + ", " +
                      stream.Length + " bytes, " + timer.ElapsedMilliseconds + " ms");
            }
        }

        private static void TestProvider(Voice voice, int ui)
        {
            int count = 0;
            bool worker = false;
            string spoken = "";
            var body = new String('甲', 419) + "。第二句话。";
            voice.WaveSink = wav => Interlocked.Increment(ref count);
            using (var started = new ManualResetEventSlim())
            using (var release = new ManualResetEventSlim())
            using (var returned = new ManualResetEventSlim())
            {
                voice.CustomWave = (text, language, rate) =>
                {
                    worker = Thread.CurrentThread.ManagedThreadId != ui && language == "zh" && rate == 5;
                    spoken += text;
                    started.Set();
                    if (!release.Wait(5000)) throw new TimeoutException();
                    returned.Set();
                    return SilentWave(250);
                };
                var timer = Stopwatch.StartNew();
                voice.Speak(body, "auto", 20);
                Await(() => started.IsSet);
                voice.TogglePause();
                release.Set();
                Await(() => returned.IsSet);
                var hold = Stopwatch.StartNew();
                Await(() => hold.ElapsedMilliseconds >= 150);
                Check(voice.Speaking && voice.Paused && count == 0 && spoken.Length == 420,
                      "Paused provider response stays silent and blocks next chunk");
                voice.TogglePause();
                Await(() => !voice.Speaking);
                Check(!voice.Paused && worker && count == 2 && spoken == body,
                      "Background WAV provider resumes two chunks in order, " + timer.ElapsedMilliseconds + " ms incl hold");

                started.Reset(); release.Reset(); returned.Reset();
                voice.Speak(body, "zh", 5);
                Await(() => started.IsSet);
                voice.TogglePause();
                voice.Stop();
                release.Set();
                Await(() => returned.IsSet);
                hold.Restart();
                Await(() => hold.ElapsedMilliseconds >= 120);
                Check(!voice.Speaking && !voice.Paused && count == 2, "Stopped generation ignores late audio");
            }
            voice.CustomWave = (text, language, rate) => new byte[44];
            voice.Speak("bad data", "en", 0);
            Await(() => !voice.Speaking);
            Check(count == 2, "Invalid provider WAV rejected before playback");
            voice.CustomWave = null;
        }

        [STAThread]
        public static void Main(string[] args)
        {
            var total = Stopwatch.StartNew();
            Console.WriteLine("In-memory voice verification, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            if (args.Contains("--silent-device")) TestDevice();
            int ui = Thread.CurrentThread.ManagedThreadId;
            bool correctlyDispatched = true, listening = false;
            string status = "", result = "", draft = "";
            int finals = 0, changes = 0;
            Action threadCheck = delegate { correctlyDispatched &= ui == Thread.CurrentThread.ManagedThreadId; };
            Check(Voice.GuessLanguage("你好，世界！") == "zh" && Voice.GuessLanguage("hello") == "en" &&
                  Voice.GuessLanguage("Bonjour, le monde.") == "fr" && Voice.GuessLanguage("¡Hola!") == "es",
                  "Selection language hints");
            string longText = new String('x', 419) + "\ud83c\udf32" + new String('字', 10000);
            string[] chunks = Voice.Chunks(longText).ToArray();
            Check(String.Concat(chunks) == longText && chunks.All(c =>
                c.Length <= 420 && !Char.IsHighSurrogate(c[c.Length - 1])), "Bounded lossless UTF-16 chunks");
            var ssml = Voice.Prosody("<audio src='x'/> & 3.14, ready? Yes!", new CultureInfo("en-US"));
            Check(!ssml.Contains("<audio") && ssml.Contains("&lt;audio") && ssml.Contains("&amp;") &&
                  ssml.Contains("3.14") && ssml.Contains("<prosody") && ssml.Contains("<emphasis") &&
                  ssml.Contains("<break"), "Selection stays text, punctuation controls SSML");

            string[] voices;
            using (var test = new SpeechSynthesizer())
                voices = test.GetInstalledVoices().Where(v => v.Enabled)
                        .Select(v => v.VoiceInfo.Culture.TwoLetterISOLanguageName).ToArray();
            var engines = SpeechRecognitionEngine.InstalledRecognizers()
                        .Select(r => r.Culture.TwoLetterISOLanguageName).ToArray();
            Console.WriteLine("TTS " + String.Join("/", voices) + "  ASR " + String.Join("/", engines));
            foreach (string lang in voices.Distinct().Where(l => l == "zh" || l == "en")) TestProsody(lang);
            int nativePauses = 0, nativeStarts = 0;

            using (var audio = new MemoryStream())
            using (var voice = new Voice(
                s => { threadCheck(); status = s; Console.WriteLine("  " + s); },
                s => { threadCheck(); draft = s; },
                s => { threadCheck(); ++finals; result = s; },
                b => { threadCheck(); ++changes; listening = b; },
                synth =>
                {
                    audio.SetLength(0);
                    synth.SetOutputToWaveStream(audio);
                    synth.StateChanged += (sender, e) =>
                    {
                        if (e.State == SynthesizerState.Paused) Interlocked.Increment(ref nativePauses);
                        if (e.State == SynthesizerState.Speaking) Interlocked.Increment(ref nativeStarts);
                    };
                },
                engine => { audio.Position = 0; engine.SetInputToWaveStream(audio); }))
            {
                int notifications = 0;
                voice.StateChanged += () => { threadCheck(); ++notifications; };
                voice.TogglePause();
                Check(notifications == 0 && !voice.Speaking && !voice.Paused, "Idle pause is a no-op");
                TestProvider(voice, ui);
                Check(notifications == 9, "Playback state notifications for start, pause, resume, stop and failure");
                voice.Speak(" ", "auto", 0);
                Check(status.Contains("选中") && audio.Length == 0, "No audio for empty input");
                voice.Speak("test", "xx", 0);
                Await(() => status.Contains("未安装") || status.Contains("不可用"));
                Check(status.Contains("未安装"), "Missing synthesis voice explained");
                voice.ToggleMic("xx");
                Await(() => !listening);
                Check(status.Contains("未安装") && changes == 2 && finals == 0, "Absent recognizer leaves microphone off");

                var samples = new[] {
                    new { Lang = "en", Text = "Good morning." },
                    new { Lang = "fr", Text = "Bonjour tout le monde." },
                    new { Lang = "es", Text = "Buenos días." },
                    new { Lang = "zh", Text = "今天天气很好。" }
                };
                voice.WaveSink = wav => { audio.SetLength(0); audio.Write(wav, 0, wav.Length); };
                foreach (var sample in samples)
                {
                    string lang = sample.Lang;
                    if (!voices.Contains(lang) && !((lang == "fr" || lang == "es") && File.Exists(Voice.RendererPath))) { Console.WriteLine("SKIP TTS " + lang); continue; }
                    var timer = Stopwatch.StartNew();
                    voice.Speak(sample.Text, "auto", 0);
                    Await(() => status.Contains("完成") || status.Contains("出错") || status.Contains("不可用") || status.Contains("未安装"));
                    Check(status.Contains("完成") && audio.Length > 44 &&
                          BitConverter.ToInt32(audio.ToArray(), 0) == 0x46464952,
                          "WAV " + lang + ", " + audio.Length + " bytes, " + timer.ElapsedMilliseconds + " ms");
                    if (!engines.Contains(lang)) { Console.WriteLine("SKIP ASR " + lang); continue; }
                    int before = finals;
                    timer.Restart();
                    voice.ToggleMic(lang);
                    Await(() => !listening);
                    Check(finals == before + 1 && draft == "" && !String.IsNullOrWhiteSpace(result),
                          "One offline ASR final " + lang + ", " + result + ", " + timer.ElapsedMilliseconds + " ms");
                }
                if (File.Exists(Voice.RendererPath) && !voices.Contains("fr"))
                {
                    audio.SetLength(0);
                    voice.Speak("Bonjour, comment allez-vous ?", "fr", 0);
                    voice.TogglePause();
                    var pending = Stopwatch.StartNew();
                    Await(() => pending.ElapsedMilliseconds >= 250);
                    Check(voice.Paused && audio.Length == 0, "eSpeak NG is silent during early pause");
                    voice.TogglePause();
                    Await(() => !voice.Speaking);
                    Check(!voice.Paused && audio.Length > 44 && status.Contains("完成"),
                          "eSpeak NG resumed, " + pending.ElapsedMilliseconds + " ms incl hold");
                }
                string available = voices.FirstOrDefault();
                if (available != null)
                {
                    int calls = 0;
                    using (var simulated = new Voice(
                        s => { threadCheck(); status = s; }, s => {}, s => { ++finals; }, b => { listening = b; },
                        synth => { ++calls; throw new IOException("speaker unavailable"); },
                        engine => { ++calls; throw new IOException("mic unavailable"); }))
                    {
                        simulated.Speak("Test.", available, 0);
                        Await(() => status.Contains("不可用"));
                        Check(calls == 1 && status.Contains("speaker unavailable"), "Audio output error reported");
                        if (engines.Length > 0)
                        {
                            simulated.ToggleMic(engines[0]);
                            Await(() => !listening);
                            Check(calls == 2 && status.Contains("mic unavailable"), "Microphone error releases recording state");
                            simulated.ToggleMic(engines[0]);
                            simulated.ToggleMic(engines[0]);
                            Await(() => !listening);
                            Check(calls == 2 && status.Contains("已停止"), "Early second press avoids opening microphone");
                        }
                    }
                    if (engines.Length > 0)
                    {
                        using (var silence = new MemoryStream(new byte[8 * 16000 * 2]))
                        using (var silent = new Voice(
                            s => { threadCheck(); status = s; }, s => {}, s => { ++finals; }, b => { listening = b; },
                            synth => synth.SetOutputToNull(),
                            engine => engine.SetInputToAudioStream(silence, new SpeechAudioFormatInfo(
                                16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono))))
                        {
                            int initial = finals;
                            silent.ToggleMic(engines[0]);
                            Await(() => !listening);
                            Check(status.Contains("没有听清") && finals == initial, "Eight seconds of PCM silence stops with no final");
                        }
                    }
                    string phrase = available == "zh" ? "你好。" : "Hello.";
                    int starts = nativeStarts;
                    var elapsed = Stopwatch.StartNew();
                    voice.Speak(String.Concat(Enumerable.Repeat(phrase, 15)), available, 0);
                    Await(() => nativeStarts > starts || !voice.Speaking);
                    voice.TogglePause();
                    Await(() => nativePauses > 0 || !voice.Speaking);
                    Check(voice.Speaking && voice.Paused && nativePauses > 0, "Native Windows synthesis paused");
                    voice.TogglePause();
                    Await(() => !voice.Speaking);
                    Check(!voice.Paused && status.Contains("完成") && audio.Length > 44,
                          "Native Windows synthesis resumed and finished, " + elapsed.ElapsedMilliseconds + " ms");
                    starts = nativeStarts;
                    int pauses = nativePauses;
                    voice.Speak(String.Concat(Enumerable.Repeat(phrase, 30)), available, 0);
                    Await(() => nativeStarts > starts || !voice.Speaking);
                    voice.TogglePause();
                    Await(() => nativePauses > pauses || !voice.Speaking);
                    voice.Stop();
                    Check(!voice.Speaking && !voice.Paused, "Stop clears a paused native session");
                    var body = phrase + new String(' ', 420 - phrase.Length) + phrase;
                    voice.Speak(phrase, available, 0);
                    Await(() => status.Contains("完成") || status.Contains("出错") || status.Contains("不可用"));
                    long firstLength = audio.Length;
                    voice.Speak(body, available, 0);
                    Await(() => status.Contains("完成") || status.Contains("出错") || status.Contains("不可用"));
                    Check(status.Contains("完成") && audio.Length > firstLength * 1.5, "Multi-part WAV continues beyond first chunk");
                    voice.Speak(longText, available, 15);
                    Await(() => status.Contains("正在朗读") || status.Contains("不可用"));
                    voice.Stop();
                    voice.Speak("Test.", available, -15);
                    Await(() => status.Contains("完成") || status.Contains("出错") || status.Contains("不可用"));
                    Check(status.Contains("完成") && audio.Length > 44, "Cancel and restart; rate clamped");
                }
                int prior = finals;
                voice.ToggleMic("auto");
                voice.Stop();
                Check(!listening && finals == prior && status.Contains("停止"), "Immediate mic cancellation");
                Check(correctlyDispatched, "All callbacks dispatched to UI");
            }
            Console.WriteLine("Elapsed " + total.ElapsedMilliseconds + " ms");
        }
    }
}
