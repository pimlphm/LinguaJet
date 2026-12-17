using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace LinguaJet
{
    // A passive mouse listener. Never consumes the source app's menu, sends keys,
    // reads the clipboard, or accesses selected text on mouse movement.
    public sealed class SelectionReader : IDisposable
    {
        const int WM_INPUT = 0xFF, LeftDown = 1, LeftUp = 2, RightDown = 4, RightUp = 8;
        const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 1, RID_INPUT = 0x10000003;
        const int MaxChars = 65536;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Action<string> speak, translate;
        readonly int locale;
        readonly int self = Process.GetCurrentProcess().Id;
        readonly DispatcherTimer expiry = new DispatcherTimer();
        HwndSource listener;
        Window prompt;
        Gesture pending;
        Button pressed;
        bool disposed;
        int querying;

        sealed class Gesture
        {
            internal Pixel At;
            internal int ProcessId;
            internal bool Released;
            internal string Text;
            internal readonly Stopwatch Age = Stopwatch.StartNew();
        }

        public SelectionReader(Action<string> speak) : this(speak, null, 0) { }

        public SelectionReader(Action<string> speak, Action<string> translate, int locale = 0)
        {
            if (speak == null) throw new ArgumentNullException("speak");
            this.speak = speak;
            this.translate = translate;
            this.locale = locale >= 0 && locale < Labels.Length ? locale : 0;
            expiry.Tick += delegate { Dismiss(); };
        }

        public void Start()
        {
            ui.VerifyAccess();
            if (disposed) throw new ObjectDisposedException("SelectionReader");
            if (listener != null) return;
            listener = new HwndSource(new HwndSourceParameters("LinguaJet.Selection") {
                ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0
            });
            listener.AddHook(Receive);
            if (!RegisterMouse(listener.Handle, RIDEV_INPUTSINK)) {
                var error = new Win32Exception(Marshal.GetLastWin32Error());
                listener.Dispose();
                listener = null;
                throw error;
            }
        }

        public void Dispose()
        {
            ui.VerifyAccess();
            if (disposed) return;
            disposed = true;
            Dismiss();
            if (listener == null) return;
            RegisterMouse(IntPtr.Zero, RIDEV_REMOVE);
            listener.RemoveHook(Receive);
            listener.Dispose();
            listener = null;
        }

        static bool RegisterMouse(IntPtr target, uint flags)
        {
            var device = new RawDevice { Page = 1, Usage = 2, Flags = flags, Target = target };
            return RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf(typeof(RawDevice)));
        }

        IntPtr Receive(IntPtr window, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_INPUT || disposed) return IntPtr.Zero;
            // RAWINPUTHEADER is 16/24 bytes; RAWMOUSE.usButtonFlags is at offset 4.
            // The fixed-size blittable packet avoids allocations for cursor moves.
            RawPacket packet;
            uint size = 56;
            uint header = (uint)(8 + 2 * IntPtr.Size);
            uint copied = GetRawInputData(lParam, RID_INPUT, out packet, ref size, header);
            if (copied > 56 || copied < header + 6 || packet.Type != 0) return IntPtr.Zero;
            int flags = IntPtr.Size == 8 ? packet.Flags64 : packet.Flags32;
            if ((flags & RightDown) == 0 && (pending == null ||
                (flags & (LeftDown | LeftUp | RightUp)) == 0)) return IntPtr.Zero;
            Pixel point;
            if (!GetPhysicalCursorPos(out point)) return IntPtr.Zero;
            if ((flags & LeftDown) != 0 && pending != null) {
                if (prompt == null || WindowFromPhysicalPoint(point) != new WindowInteropHelper(prompt).Handle)
                    Dismiss();
                else
                    pressed = HitButton(prompt, new Point(point.X, point.Y));
            }
            if ((flags & LeftUp) != 0 && pressed != null) {
                // Some native menus capture the first click outside the menu.
                // Only finish a press that started and ended on the same button.
                Button start = pressed;
                pressed = null;
                if (prompt != null && WindowFromPhysicalPoint(point) == new WindowInteropHelper(prompt).Handle &&
                    start == HitButton(prompt, new Point(point.X, point.Y))) {
                    ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                        if (prompt != null && Window.GetWindow(start) == prompt)
                            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                }
            }
            if ((flags & RightDown) != 0) Begin(point);
            if ((flags & RightUp) != 0 && pending != null) {
                if (Math.Abs(point.X - pending.At.X) > 10 || Math.Abs(point.Y - pending.At.Y) > 10)
                    Dismiss();
                else {
                    pending.Released = true;
                    TryShow();
                }
            }
            return IntPtr.Zero; // Leave WM_INPUT cleanup to DefWindowProc.
        }

        internal static Button HitButton(Window view, Point screen)
        {
            if (!view.IsVisible || PresentationSource.FromVisual(view) == null) return null;
            var item = view.InputHitTest(view.PointFromScreen(screen)) as DependencyObject;
            while (item is Visual && !(item is Button)) item = VisualTreeHelper.GetParent(item);
            return item as Button;
        }

        void Begin(Pixel point)
        {
            Dismiss();
            int pid = ProcessAt(GetAncestor(WindowFromPhysicalPoint(point), 2)); // GA_ROOT
            if (pid == 0 || pid == self || Interlocked.CompareExchange(ref querying, 1, 0) != 0) return;
            var gesture = pending = new Gesture { At = point, ProcessId = pid };
            ExpireAfter(1800);
            // A slow or hung provider can occupy at most one worker. Capture on
            // button down, before the native context menu covers the selection.
            ThreadPool.QueueUserWorkItem(delegate {
                string text = null;
                try {
                    var hit = new Point(point.X, point.Y);
                    if (ProcessAt(GetAncestor(WindowFromPhysicalPoint(point), 2)) == pid)
                        text = ReadSelection(AutomationElement.FromPoint(hit), hit, self);
                }
                catch (Exception) { /* Inaccessible, stale or unsupported UIA provider. */ }
                finally { Interlocked.Exchange(ref querying, 0); }
                if (ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate {
                    if (pending != gesture || disposed) return;
                    if (text == null) { Dismiss(); return; }
                    gesture.Text = text;
                    TryShow();
                }));
            });
        }

        // Only read a single range whose visible text was actually right-clicked.
        internal static string ReadSelection(AutomationElement hit, Point point, int ownPid)
        {
            for (int depth = 0; hit != null && depth < 12; depth++) {
                var info = hit.Current;
                if (info.IsPassword || info.ProcessId == ownPid || info.ControlType == ControlType.Window)
                    return null;
                object provider;
                if (hit.TryGetCurrentPattern(TextPattern.Pattern, out provider)) {
                    var text = (TextPattern)provider;
                    if (text.SupportedTextSelection == SupportedTextSelection.None) return null;
                    var ranges = text.GetSelection();
                    if (ranges == null || ranges.Length != 1) return null;
                    TextPatternRange range = ranges[0];
                    if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) >= 0)
                        return null;
                    foreach (Rect area in range.GetBoundingRectangles()) {
                        if (area.Width <= 0 || area.Height <= 0 || !area.Contains(point)) continue;
                        string value = range.GetText(MaxChars + 1);
                        if (String.IsNullOrWhiteSpace(value) || value.Length > MaxChars) return null;
                        return value;
                    }
                    return null;
                }
                if (info.ControlType == ControlType.Edit || info.ControlType == ControlType.Menu ||
                    info.ControlType == ControlType.MenuItem) return null;
                hit = TreeWalker.RawViewWalker.GetParent(hit);
            }
            return null;
        }

        void TryShow()
        {
            var gesture = pending;
            if (gesture == null || !gesture.Released || gesture.Text == null || prompt != null) return;
            if (gesture.Age.ElapsedMilliseconds > 1800 || ProcessAt(GetForegroundWindow()) != gesture.ProcessId) {
                Dismiss();
                return;
            }
            prompt = CreatePrompt(delegate {
                if (pending != gesture) return null;
                if (ProcessAt(GetForegroundWindow()) != gesture.ProcessId) { Dismiss(); return null; }
                string value = gesture.Text;
                Dismiss();
                return value;
            }, Dismiss);
            Position(prompt, gesture.At.X, gesture.At.Y);
            ExpireAfter(7000);
        }

        void ExpireAfter(int milliseconds)
        {
            expiry.Stop();
            expiry.Interval = TimeSpan.FromMilliseconds(milliseconds);
            expiry.Start();
        }

        void Dismiss()
        {
            expiry.Stop();
            pressed = null;
            if (pending != null) pending.Text = null;
            pending = null;
            if (prompt == null) return;
            Window closing = prompt;
            prompt = null;
            closing.Close();
        }

        static readonly string[][] Labels = {
            new[] { "朗读这段文字？", "朗读", "翻译", "取消" },
            new[] { "Read this text aloud?", "Read", "Translate", "Cancel" },
            new[] { "Lire ce texte à voix haute ?", "Lire", "Traduire", "Annuler" },
            new[] { "¿Leer este texto en voz alta?", "Leer", "Traducir", "Cancelar" }
        };

        internal Window CreatePrompt(Func<string> takeSelection, Action cancel)
        {
            var labels = Labels[locale];
            var accent = new SolidColorBrush(Color.FromRgb(0, 105, 92));
            var muted = new SolidColorBrush(Color.FromRgb(66, 90, 86));
            var font = new FontFamily(locale == 0 ? "Microsoft YaHei UI" : "Segoe UI");
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock {
                Text = labels[0], Foreground = muted, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 9, 0), FontSize = 14, FontFamily = font
            });
            // Both actions consume the same guarded one-shot selection. Only
            // the button explicitly chosen by the user receives the text.
            Action<Action<string>> choose = callback => {
                string value = takeSelection();
                if (value != null) callback(value);
            };
            var play = new Button { Content = labels[1], Background = accent, Foreground = Brushes.White };
            var convert = new Button { Content = labels[2], Background = Brushes.White, Foreground = accent };
            var dismiss = new Button { Content = labels[3], Background = Brushes.White, Foreground = muted };
            foreach (Button button in new[] { play, convert, dismiss }) {
                if (button == convert && translate == null) continue;
                button.Style = null;
                button.BorderThickness = new Thickness(0);
                button.MinWidth = 52;
                button.Padding = new Thickness(10, 0, 10, 0);
                button.Height = 30;
                button.FontFamily = font;
                button.FontSize = 13;
                button.Focusable = false;
                button.Cursor = Cursors.Hand;
                row.Children.Add(button);
            }
            play.Click += delegate { choose(speak); };
            if (translate != null) convert.Click += delegate { choose(translate); };
            dismiss.Click += delegate { cancel(); };
            row.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            var view = new Window {
                Width = Math.Ceiling(row.DesiredSize.Width) + 10, Height = 48,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowActivated = false, ShowInTaskbar = false, Topmost = true, AllowsTransparency = true,
                FontFamily = font, Background = Brushes.Transparent,
                Content = new Border {
                    BorderBrush = accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                    Background = Brushes.White, Child = row
                }
            };
            view.SourceInitialized += delegate {
                HwndSource.FromHwnd(new WindowInteropHelper(view).Handle).AddHook(PreventActivation);
            };
            return view;
        }

        static IntPtr PreventActivation(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x21) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE, MA_NOACTIVATE
            return IntPtr.Zero;
        }

        internal static void Position(Window view, int px, int py)
        {
            var point = new Pixel { X = px, Y = py };
            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromPoint(point, 2), ref monitor)) return;
            // Native coordinates keep the hit target on screen at high DPI and
            // on monitors to the left of the primary desktop.
            IntPtr hwnd = new WindowInteropHelper(view).EnsureHandle();
            for (int pass = 0; pass < 2; pass++) {
                Bounds current;
                if (!GetWindowRect(hwnd, out current)) break;
                int width = current.Right - current.Left, height = current.Bottom - current.Top;
                int gap = Math.Max(8, height / 4);
                int x = point.X - width - gap, y = point.Y - height - gap;
                if (x < monitor.Work.Left) {
                    // In the top-left corner both ordinary positions coincide
                    // with most context menus. Leave a menu-width gap.
                    x = point.X + gap + (y < monitor.Work.Top ? width + 4 * gap : 0);
                }
                if (y < monitor.Work.Top) y = point.Y + gap;
                x = Math.Max(monitor.Work.Left, Math.Min(x, monitor.Work.Right - width));
                y = Math.Max(monitor.Work.Top, Math.Min(y, monitor.Work.Bottom - height));
                SetWindowPos(hwnd, new IntPtr(-1), x, y, 0, 0, 0x11); // no activation or resize
                if (pass == 0) view.Show();
            }
        }

        static int ProcessAt(IntPtr window)
        {
            int pid;
            return window != IntPtr.Zero && GetWindowThreadProcessId(window, out pid) != 0 ? pid : 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Explicit, Size = 56)]
        struct RawPacket {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(20)] public ushort Flags32;
            [FieldOffset(28)] public ushort Flags64;
        }
        [StructLayout(LayoutKind.Sequential)] struct Pixel { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Bounds Area, Work; public int Flags; }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(ref RawDevice device, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint cmd, out RawPacket data, ref uint size, uint header);
        [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Pixel point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Pixel point);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Pixel point, uint fallback);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
