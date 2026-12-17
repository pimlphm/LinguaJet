using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Threading;
using System.Windows.Threading;

namespace LinguaJet
{
    // No speaker or microphone access. Feed the synthesizer's own in-memory
    // output into the Windows desktop recognizer, if both are installed.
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

        [STAThread]
        public static void Main()
        {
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

            string[] voices;
            using (var test = new SpeechSynthesizer())
                voices = test.GetInstalledVoices().Where(v => v.Enabled)
                        .Select(v => v.VoiceInfo.Culture.TwoLetterISOLanguageName).ToArray();
            var engines = SpeechRecognitionEngine.InstalledRecognizers()
                        .Select(r => r.Culture.TwoLetterISOLanguageName).ToArray();
            Console.WriteLine("TTS " + String.Join("/", voices) + "  ASR " + String.Join("/", engines));

            using (var audio = new MemoryStream())
            using (var voice = new Voice(
                s => { threadCheck(); status = s; Console.WriteLine("  " + s); },
                s => { threadCheck(); draft = s; },
                s => { threadCheck(); ++finals; result = s; },
                b => { threadCheck(); ++changes; listening = b; },
                synth => { audio.SetLength(0); synth.SetOutputToWaveStream(audio); },
                engine => { audio.Position = 0; engine.SetInputToWaveStream(audio); }))
            {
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
        }
    }
}
