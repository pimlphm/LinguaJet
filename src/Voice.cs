using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace LinguaJet
{
    // In-memory PCM via the Windows wave mapper. Unlike SoundPlayer, it can
    // pause mid-sentence and resume at exactly the same sample position.
    internal sealed class PcmPlayback : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct Format
        {
            public ushort Type, Channels;
            public uint Rate, BytesPerSecond;
            public ushort Align, Bits, Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public IntPtr Data;
            public int Bytes, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr data, uint flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutPause(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveOutRestart(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr device);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr device);

        private static readonly int Size = Marshal.SizeOf(typeof(Header));
        private readonly Header[] header = new Header[1];
        private GCHandle buffer, pinned;
        private IntPtr output;
        private AutoResetEvent ready;
        private RegisteredWaitHandle wait;
        private bool prepared;

        private static void Check(int code)
        {
            if (code != 0) throw new IOException("无法播放音频 (" + code + ")");
        }

        // Allow LIST / JUNK chunks before data, but never feed an untrusted
        // provider's byte count or codec identifiers directly to a driver.
        private static Format ReadFormat(byte[] wav, out int offset, out int count)
        {
            Format format = new Format();
            var invalid = new InvalidDataException("请选择 PCM WAV 音频。");
            if (wav == null || wav.Length < 44 || BitConverter.ToInt32(wav, 0) != 0x46464952 ||
                BitConverter.ToInt32(wav, 8) != 0x45564157) throw invalid;
            for (int i = 12; i <= wav.Length - 8; )
            {
                int key = BitConverter.ToInt32(wav, i);
                count = BitConverter.ToInt32(wav, i + 4);
                offset = i + 8;
                if (count < 0 || count > wav.Length - offset) throw invalid;
                if (key == 0x20746d66) // fmt
                {
                    if (count < 16) throw invalid;
                    format.Type = BitConverter.ToUInt16(wav, offset);
                    format.Channels = BitConverter.ToUInt16(wav, offset + 2);
                    format.Rate = BitConverter.ToUInt32(wav, offset + 4);
                    format.Bits = BitConverter.ToUInt16(wav, offset + 14);
                    if (format.Type != 1 || format.Channels < 1 || format.Channels > 2 ||
                        format.Rate < 8000 || format.Rate > 192000 ||
                        format.Bits < 8 || format.Bits > 32 || format.Bits % 8 != 0) throw invalid;
                    format.Align = (ushort)(format.Bits / 8 * format.Channels);
                    format.BytesPerSecond = format.Rate * format.Align;
                }
                if (key == 0x61746164 && format.Align != 0 && count > 0 && count % format.Align == 0)
                    return format;
                i = offset + count + (count & 1);
            }
            throw invalid;
        }

        internal static void Validate(byte[] wav)
        {
            int offset, count;
            ReadFormat(wav, out offset, out count);
        }

        internal PcmPlayback(byte[] wav, Action<PcmPlayback> completed)
        {
            int offset, count;
            var format = ReadFormat(wav, out offset, out count);
            try
            {
                ready = new AutoResetEvent(false);
                Check(waveOutOpen(out output, UInt32.MaxValue, ref format, ready.SafeWaitHandle.DangerousGetHandle(),
                                  IntPtr.Zero, 0x50000)); // CALLBACK_EVENT
                buffer = GCHandle.Alloc(wav, GCHandleType.Pinned);
                header[0].Data = IntPtr.Add(buffer.AddrOfPinnedObject(), offset);
                header[0].Bytes = count;
                pinned = GCHandle.Alloc(header, GCHandleType.Pinned);
                Check(waveOutPrepareHeader(output, pinned.AddrOfPinnedObject(), Size));
                prepared = true;
                wait = ThreadPool.RegisterWaitForSingleObject(ready, delegate
                {
                    if ((header[0].Flags & 1) != 0) completed(this); // WHDR_DONE
                }, null, Timeout.Infinite, false);
                Check(waveOutWrite(output, pinned.AddrOfPinnedObject(), Size));
            }
            catch { Dispose(); throw; }
        }

        public void SetPaused(bool hold) { Check(hold ? waveOutPause(output) : waveOutRestart(output)); }

        public void Dispose()
        {
            if (wait != null) { wait.Unregister(null); wait = null; }
            if (output != IntPtr.Zero)
            {
                waveOutReset(output);
                if (prepared) waveOutUnprepareHeader(output, pinned.AddrOfPinnedObject(), Size);
                waveOutClose(output);
                output = IntPtr.Zero;
            }
            if (pinned.IsAllocated) pinned.Free();
            if (buffer.IsAllocated) buffer.Free();
            if (ready != null) { ready.Dispose(); ready = null; }
        }
    }

    // The public surface is called from the window's dispatcher. Serialize SAPI
    // work off that thread. A new command invalidates callbacks from older work.
    internal sealed class Voice : IDisposable
    {
        private readonly Action<string> status, preview, finalText;
        private readonly Action<bool> recording;
        private readonly Action<SpeechSynthesizer> setOutput;
        private readonly Action<SpeechRecognitionEngine> setInput;
        private readonly Dispatcher ui;
        private readonly object gate = new object();
        private Task tail = Task.FromResult(0);
        private volatile int generation, finishRequested;
        private bool listening, disposed;
        private volatile bool paused;
        public bool Speaking { get; private set; }
        public bool Paused { get { return paused; } }
        public event Action StateChanged;
        public Func<string, string, int, byte[]> CustomWave { get; set; }

        // Only used inside the serialized work queue.
        private SpeechSynthesizer speaker;
        private SpeechRecognitionEngine recognizer;
        private Timer deadline;
        private Process renderer;
        private PcmPlayback player;
        private Action deferred;
        private readonly bool playAudio;
        internal Action<byte[]> WaveSink { get; set; }
        internal static readonly string VoiceFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "voice");
        internal static readonly string RendererPath = Path.Combine(VoiceFolder, "espeak-ng.exe");

        public Voice(Action<string> status, Action<string> preview,
                     Action<string> finalText, Action<bool> recording)
            : this(status, preview, finalText, recording,
                   synth => synth.SetOutputToDefaultAudioDevice(),
                   engine => engine.SetInputToDefaultAudioDevice()) { playAudio = true; }

        // Tests substitute in-memory WAV streams for both physical devices.
        internal Voice(Action<string> status, Action<string> preview,
                       Action<string> finalText, Action<bool> recording,
                       Action<SpeechSynthesizer> setOutput, Action<SpeechRecognitionEngine> setInput)
        {
            this.status = status;
            this.preview = preview;
            this.finalText = finalText;
            this.recording = recording;
            this.setOutput = setOutput;
            this.setInput = setInput;
            ui = Dispatcher.CurrentDispatcher;
        }

        private void Post(int id, Action work)
        {
            if (generation == id && !ui.HasShutdownStarted)
                ui.BeginInvoke(new Action(delegate { if (!disposed && generation == id) work(); }));
        }

        private void Run(int id, Action work)
        {
            lock (gate)
            {
                tail = tail.ContinueWith(delegate(Task prior)
                {
                    if (id != generation) return;
                    try { work(); }
                    catch (Exception error) { Finish(id, "语音服务不可用，请检查音频设备及语音包。 " + error.Message); }
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }

        private void Release()
        {
            deferred = null;
            if (renderer != null)
            {
                try { if (!renderer.HasExited) renderer.Kill(); } catch (Exception) { }
                renderer.Dispose();
                renderer = null;
            }
            if (player != null)
            {
                player.Dispose();
                player = null;
            }
            if (deadline != null) { deadline.Dispose(); deadline = null; }
            if (recognizer != null)
            {
                try { recognizer.RecognizeAsyncCancel(); } catch (Exception) { }
                try { recognizer.Dispose(); } catch (Exception) { }
                recognizer = null;
            }
            if (speaker != null)
            {
                try { speaker.SpeakAsyncCancelAll(); } catch (Exception) { }
                try { if (speaker.State == SynthesizerState.Paused) speaker.Resume(); } catch (Exception) { }
                try { speaker.Dispose(); } catch (Exception) { }
                speaker = null;
            }
        }

        private void SetSpeaking(bool active)
        {
            if (!active && !Speaking) return;
            Speaking = active;
            paused = false;
            var changed = StateChanged;
            if (changed != null) changed();
        }

        // Hold at most one chunk. A response arriving during a pause must
        // never start playback until explicitly resumed.
        private void WhenPlaying(Action action)
        {
            if (paused) deferred = action;
            else action();
        }

        public void TogglePause()
        {
            if (disposed || !Speaking) return;
            int id = generation;
            paused = !paused;
            Run(id, delegate
            {
                bool hold = paused;
                if (speaker != null)
                {
                    if (hold && deferred == null && speaker.State != SynthesizerState.Paused) speaker.Pause();
                    else if (!hold && speaker.State == SynthesizerState.Paused) speaker.Resume();
                }
                if (player != null) player.SetPaused(hold);
                if (!hold && deferred != null)
                {
                    var action = deferred;
                    deferred = null;
                    action();
                }
            });
            status(paused ? "已暂停朗读" : "正在朗读");
            var changed = StateChanged;
            if (changed != null) changed();
        }

        private void EndRecording()
        {
            if (!listening) return;
            listening = false;
            recording(false);
            preview("");
        }

        private void Finish(int id, string message, string text = null)
        {
            Release();
            Post(id, delegate
            {
                SetSpeaking(false);
                EndRecording();
                if (!String.IsNullOrWhiteSpace(text)) finalText(text.Trim());
                status(message);
            });
        }

        private static string Name(string language)
        {
            switch (language)
            {
                case "zh": return "中文";
                case "en": return "英语";
                case "es": return "西班牙语";
                case "fr": return "法语";
                default: return language;
            }
        }

        // Heuristic for external selections and auto mode only. Explicit
        // language selection always takes priority.
        internal static string GuessLanguage(string text)
        {
            var sample = text.Substring(0, Math.Min(text.Length, 1600)).ToLowerInvariant();
            if (Regex.IsMatch(sample, @"[\u3400-\u9FFF]")) return "zh";
            if (Regex.IsMatch(sample, @"[ñ¿¡]|\b(hola|gracias|usted|los|las|para|donde|buenos|buenas|español|está|cómo|una|por|soy|queremos|muy|del)\b")) return "es";
            if (Regex.IsMatch(sample, @"[çàâêèëîïôûœ]|\b(bonjour|merci|salut|vous|les|des|une|est|sont|nous|comment|avec|pour|votre|je|ceci|monde|dans|aux|oui)\b")) return "fr";
            if (Regex.IsMatch(sample, "[áíóú]")) return "es";
            return "en";
        }

        // Bound the amount submitted to SAPI so long texts remain interruptible.
        internal static IEnumerable<string> Chunks(string text)
        {
            const int size = 420;
            int start = 0;
            while (start < text.Length)
            {
                int end = Math.Min(text.Length, start + size);
                if (end < text.Length)
                {
                    for (int i = end - 1; i >= start + size / 2; --i)
                    {
                        if ("。！？；.!?;\n".IndexOf(text[i]) >= 0) { end = i + 1; break; }
                    }
                    if (Char.IsHighSurrogate(text[end - 1])) --end;
                }
                yield return text.Substring(start, end - start);
                start = end;
            }
        }

        private static bool Matches(string path, string expected)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var file = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") == expected;
        }

        // Keep punctuation for the selected Windows voice and give it subtle
        // timing cues. Text from other applications must never become SSML.
        private static readonly Regex Boundary = new Regex(
            @"[。？！!?…]+|\.{1,3}(?=\s|$)|[，,；;：:](?!\d)|(?:\r?\n)+");
        internal static string Prosody(string text, CultureInfo culture)
        {
            var ssml = new StringBuilder("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='")
                .Append(culture.Name).Append("'>");
            int start = 0;
            foreach (Match match in Boundary.Matches(text))
            {
                int end = match.Index + match.Length;
                string clause = SecurityElement.Escape(text.Substring(start, end - start));
                char mark = match.Value[0];
                bool question = mark == '?' || mark == '？';
                bool exclamation = mark == '!' || mark == '！';
                if (question) ssml.Append("<prosody pitch='+7%' rate='-4%'>").Append(clause).Append("</prosody>");
                else if (exclamation) ssml.Append("<emphasis level='moderate'>").Append(clause).Append("</emphasis>");
                else ssml.Append(clause);
                if (end < text.Length && text[end] != '\r' && text[end] != '\n')
                {
                    int ms = "\r\n…".IndexOf(mark) >= 0 ? 210 :
                             "，,".IndexOf(mark) >= 0 ? 45 :
                             "；;：:".IndexOf(mark) >= 0 ? 85 : 110;
                    ssml.Append("<break time='").Append(ms).Append("ms'/>");
                }
                start = end;
            }
            return ssml.Append(SecurityElement.Escape(text.Substring(start))).Append("</speak>").ToString();
        }

        // The optional speech provider and eSpeak share one in-memory path.
        private void PlayWave(int id, byte[] wav, Action next)
        {
            WhenPlaying(delegate
            {
                var sink = WaveSink;
                if (sink != null || !playAudio)
                {
                    PcmPlayback.Validate(wav);
                    if (sink != null) sink(wav);
                    Run(id, next);
                    return;
                }
                player = new PcmPlayback(wav, done => Run(id, delegate
                {
                    if (player != done) return;
                    player.Dispose();
                    player = null;
                    next();
                }));
            });
        }

        // Render one bounded piece at a time and never write audio to disk.
        private void RenderNext(int id, IEnumerator<string> parts, string language, int rate,
                                Func<string, string, int, byte[]> custom)
        {
            if (generation != id) return;
            if (!parts.MoveNext()) { Finish(id, "朗读完成"); return; }
            string part = parts.Current;
            WhenPlaying(delegate
            {
                Action next = () => RenderNext(id, parts, language, rate, custom);
                if (custom == null) { RenderLocal(id, part, language, rate, next); return; }
                Task.Run(delegate
                {
                    if (id != generation) return;
                    try
                    {
                        var data = custom(part, language, Math.Max(-5, Math.Min(5, rate)));
                        Run(id, () => PlayWave(id, data, next));
                    }
                    catch (Exception) { Run(id, () => Finish(id, "自定义语音服务不可用，请检查设置。")); }
                });
            });
        }

        // Optional, separate eSpeak NG program. Text goes over UTF-8 stdin.
        private void RenderLocal(int id, string part, string language, int rate, Action next)
        {
            string voice = language == "fr" ? "fr-fr" : "es";
            int speed = 165 + 15 * Math.Max(-5, Math.Min(5, rate));
            var command = new ProcessStartInfo(RendererPath,
                "--path=\"" + VoiceFolder + "\" -v " + voice + " -s " + speed + " -b 1 --stdin --stdout")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = VoiceFolder,
                RedirectStandardInput = true, RedirectStandardOutput = true
            };
            if (!Matches(RendererPath, "3080EC3822C1B266EF557C710BC79A97D20A7AB133A34BAC308B81AB0AFC733E")
                || !Matches(Path.Combine(VoiceFolder, "libespeak-ng.dll"),
                    "E737572DF0A35A32B7BD444537C661C1C916B13B0B91351030C7F1D531307BEB"))
            {
                Finish(id, "eSpeak NG 校验失败，请按文档重新解包 1.52.0 版。");
                return;
            }
            var job = renderer = Process.Start(command);
            Task.Run(delegate
            {
                try
                {
                    byte[] data = Encoding.UTF8.GetBytes(part);
                    job.StandardInput.BaseStream.Write(data, 0, data.Length);
                    job.StandardInput.Close();
                    byte[] wav;
                    using (var stream = new MemoryStream())
                    {
                        job.StandardOutput.BaseStream.CopyTo(stream);
                        wav = stream.ToArray();
                    }
                    job.WaitForExit();
                    if (job.ExitCode != 0 || wav.Length <= 44 ||
                        Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" ||
                        Encoding.ASCII.GetString(wav, 36, 4) != "data")
                        throw new IOException("语音包未返回音频");
                    // The streaming WAV header has placeholder sizes.
                    BitConverter.GetBytes(wav.Length - 8).CopyTo(wav, 4);
                    BitConverter.GetBytes(wav.Length - 44).CopyTo(wav, 40);
                    Run(id, delegate
                    {
                        job.Dispose();
                        renderer = null;
                        PlayWave(id, wav, next);
                    });
                }
                catch (Exception) { Run(id, () => Finish(id, "请检查本地 eSpeak NG 语音包。")); }
            });
        }

        public void Speak(string text, string lang, int rate)
        {
            if (disposed) return;
            if (String.IsNullOrWhiteSpace(text)) { status("请先输入或选中文字。"); return; }
            int id = ++generation;
            var custom = CustomWave;
            EndRecording();
            SetSpeaking(true);
            status("正在准备朗读…");
            Run(id, delegate
            {
                Release();
                string language = String.IsNullOrEmpty(lang) || lang == "auto" ? GuessLanguage(text) : lang;
                var parts = Chunks(text.Trim()).Where(t => !String.IsNullOrWhiteSpace(t)).GetEnumerator();
                if (custom != null)
                {
                    Post(id, delegate { if (!Paused) status("正在朗读 · " + Name(language) + " · WAV"); });
                    RenderNext(id, parts, language, rate, custom);
                    return;
                }
                speaker = new SpeechSynthesizer();
                var matching = speaker.GetInstalledVoices().FirstOrDefault(v =>
                    v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == language);
                if (matching == null)
                {
                    if ((language == "fr" || language == "es") && File.Exists(RendererPath)
                        && (playAudio || WaveSink != null))
                    {
                        speaker.Dispose();
                        speaker = null;
                        Post(id, delegate { if (!Paused) status("正在朗读 · " + Name(language) + " · eSpeak NG"); });
                        RenderNext(id, parts, language, rate, null);
                        return;
                    }
                    Finish(id, "未安装" + Name(language) + "朗读声音，请在 Windows 语言设置中添加对应的文本转语音包。");
                    return;
                }
                speaker.SelectVoice(matching.VoiceInfo.Name);
                speaker.Rate = Math.Min(5, Math.Max(-5, rate));
                if (id != generation) return;
                setOutput(speaker);
                bool markup = true;
                Action next = delegate
                {
                    if (speaker == null || id != generation) return;
                    if (parts.MoveNext()) WhenPlaying(delegate
                    {
                        if (markup)
                        {
                            try { speaker.SpeakSsmlAsync(Prosody(parts.Current, matching.VoiceInfo.Culture)); return; }
                            catch (ArgumentException) { markup = false; }
                            catch (FormatException) { markup = false; }
                            catch (NotSupportedException) { markup = false; }
                        }
                        speaker.SpeakAsync(parts.Current);
                    });
                    else Finish(id, "朗读完成");
                };
                speaker.SpeakCompleted += delegate(object sender, SpeakCompletedEventArgs e)
                {
                    Run(id, delegate
                    {
                        if (speaker == null) return;
                        if (e.Error != null && markup)
                        {
                            // Some third-party voices only accept plain text.
                            markup = false;
                            WhenPlaying(() => speaker.SpeakAsync(parts.Current));
                        }
                        else if (e.Error != null) Finish(id, "朗读出错，请检查输出设备。 " + e.Error.Message);
                        else if (e.Cancelled) Finish(id, "已停止朗读");
                        else next();
                    });
                };
                Post(id, delegate { if (!Paused) status("正在朗读 · " + Name(language)); });
                next();
            });
        }

        public void ToggleMic(string lang)
        {
            if (disposed) return;
            if (listening)
            {
                int current = generation;
                if (finishRequested == current) return;
                finishRequested = current;
                status("正在结束听写…");
                Run(current, delegate { if (recognizer != null) recognizer.RecognizeAsyncStop(); });
                return;
            }

            int id = ++generation;
            SetSpeaking(false);
            listening = true;
            recording(true);
            status("正在准备本地听写…");
            Run(id, delegate
            {
                Release();
                bool automatic = String.IsNullOrEmpty(lang) || lang == "auto";
                string preferred = automatic ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : lang;
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var match = installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == preferred);
                if (match == null && automatic) match = installed.FirstOrDefault();
                if (match == null)
                {
                    Finish(id, "未安装" + (automatic ? "" : Name(lang)) + "听写引擎，请在 Windows 语言设置中添加对应的语音识别包。");
                    return;
                }

                // Open Skydive desktop/speech.mjs uses a 550 ms normal endpoint
                // and separate draft/final messages. Only finals enter the editor.
                recognizer = new SpeechRecognitionEngine(match);
                recognizer.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
                recognizer.BabbleTimeout = TimeSpan.FromSeconds(5);
                recognizer.EndSilenceTimeout = TimeSpan.FromMilliseconds(550);
                recognizer.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(850);
                recognizer.LoadGrammar(new DictationGrammar());
                recognizer.SpeechHypothesized += delegate(object sender, SpeechHypothesizedEventArgs e)
                {
                    string draft = e.Result.Text;
                    Post(id, delegate { if (listening) preview(draft); });
                };
                recognizer.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e)
                {
                    Run(id, delegate
                    {
                        if (recognizer == null) return;
                        if (e.Error != null) Finish(id, "听写出错，请检查麦克风。 " + e.Error.Message);
                        else if (e.Cancelled || e.Result == null || String.IsNullOrWhiteSpace(e.Result.Text))
                            Finish(id, "没有听清，请重试。");
                        else Finish(id, "听写完成，请核对原文。", e.Result.Text);
                    });
                };
                if (id != generation) return;
                // An early second press can arrive while SAPI loads its grammar.
                // In that case never open the physical microphone.
                if (finishRequested == id) { Finish(id, "已停止听写"); return; }
                setInput(recognizer);
                if (id != generation) return;
                if (finishRequested == id) { Finish(id, "已停止听写"); return; }
                var label = Name(match.Culture.TwoLetterISOLanguageName);
                Post(id, delegate
                {
                    if (finishRequested != id) status("正在听写 · " + label + "，停顿后自动结束");
                });
                recognizer.RecognizeAsync(RecognizeMode.Single);
                deadline = new Timer(delegate
                {
                    Run(id, delegate { if (recognizer != null) Finish(id, "已到听写时限，请分成短句。"); });
                }, null, 30000, Timeout.Infinite);
            });
        }

        public void Stop()
        {
            if (disposed) return;
            int id = ++generation;
            SetSpeaking(false);
            EndRecording();
            Run(id, Release);
            status("已停止语音");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            int id = ++generation;
            SetSpeaking(false);
            EndRecording();
            Run(id, Release);
        }
    }
}
