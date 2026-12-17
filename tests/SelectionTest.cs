using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LinguaJet
{
    // No input injection. All automation queries are scoped to a test window
    // created by the fixture process. Nothing is placed on the clipboard.
    static class SelectionTest
    {
        const string Sample = "  今天天气很好。 Hello, merci, gracias. ";
        static int checks;

        [STAThread]
        public static int Main(string[] args)
        {
            try {
                if (args.Length > 0 && args[0] == "fixture") return Fixture();
                TestRegistration();
                TestPrompt();
                TestSelection();
                Console.WriteLine("SelectionReader: {0} checks passed", checks);
                return 0;
            } catch (Exception ex) {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            checks++;
        }

        static void TestRegistration()
        {
            // No message pump while registered, so no external input is handled.
            var reader = new SelectionReader(delegate { throw new InvalidOperationException(); });
            reader.Start();
            reader.Start();
            reader.Dispose();
            reader.Dispose();
            bool blocked = false;
            try { reader.Start(); } catch (ObjectDisposedException) { blocked = true; }
            Check(blocked, "disposed reader restarted");
        }

        static void TestPrompt()
        {
            string[] play = { "朗读", "Read", "Lire", "Leer" };
            string[] translate = { "翻译", "Translate", "Traduire", "Traducir" };
            string[] cancel = { "取消", "Cancel", "Annuler", "Cancelar" };
            for (int locale = -1; locale < 4; locale++) {
                int lang = Math.Max(0, locale);
                bool legacy = locale < 0;
                string spoken = null, translated = null;
                int cancelled = 0, consumed = 0;
                Action<string> say = text => spoken = text;
                using (var reader = legacy ? new SelectionReader(say)
                    : new SelectionReader(say, text => translated = text, locale)) {
                    var prompt = reader.CreatePrompt(() => { consumed++; return Sample; }, () => cancelled++);
                    prompt.Opacity = 0;
                    SelectionReader.Position(prompt, 16, 16);
                    prompt.UpdateLayout();
                    Check(prompt.IsVisible && !prompt.IsActive, "prompt took focus or failed to display");
                    var row = (StackPanel)((Border)prompt.Content).Child;
                    Check(!prompt.ShowActivated && !prompt.ShowInTaskbar, "active prompt");
                    Check(consumed == 0 && cancelled == 0, "unexpected automatic action");
                    Check(row.Children.Count == (legacy ? 3 : 4), "optional translation action");
                    Check(row.DesiredSize.Width <= prompt.Width - 2, "localized prompt clipped");
                    foreach (FrameworkElement element in row.Children) {
                        var center = new Point(element.ActualWidth / 2, element.ActualHeight / 2);
                        Check(SelectionReader.HitButton(prompt, element.PointToScreen(center)) == (element as Button),
                            "physical screen hit testing");
                    }
                    var dismiss = (Button)row.Children[row.Children.Count - 1];
                    Check((string)dismiss.Content == cancel[lang], "cancel label");
                    dismiss.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(consumed == 0 && cancelled == 1, "cancel action");
                    var read = (Button)row.Children[1];
                    Check((string)read.Content == play[lang], "read label");
                    read.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(spoken == Sample && translated == null && consumed == 1, "speak only");
                    if (!legacy) {
                        spoken = null;
                        var convert = (Button)row.Children[2];
                        Check((string)convert.Content == translate[lang], "translate label");
                        convert.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(spoken == null && translated == Sample && consumed == 2 && cancelled == 1,
                            "translation must receive exactly the unmodified selection");
                    }
                    prompt.Close();
                }
            }
        }

        static int Fixture()
        {
            var panel = new StackPanel();
            var selected = new TextBox { Text = Sample + "  Unselected", FontSize = 18 };
            var empty = new TextBox { Text = "Caret only" };
            var password = new PasswordBox { Password = "dummy" };
            var spaces = new TextBox { Text = "     " };
            var large = new TextBox { Text = new String('A', 65537) };
            foreach (Control item in new Control[] { selected, empty, password, spaces, large })
                panel.Children.Add(item);
            var view = new Window { Content = panel, Width = 500, Height = 210,
                Left = 10, Top = 10, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Opacity = 0 };
            view.Show();
            selected.Select(0, Sample.Length);
            empty.Select(1, 0);
            password.SelectAll();
            spaces.SelectAll();
            large.SelectAll();
            view.UpdateLayout();
            Console.WriteLine(new WindowInteropHelper(view).Handle.ToInt64());
            Console.Out.Flush();
            ThreadPool.QueueUserWorkItem(delegate {
                Console.ReadLine();
                view.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal);
            });
            Dispatcher.Run();
            return 0;
        }

        static void TestSelection()
        {
            var info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "fixture") {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardInput = true
            };
            using (var child = Process.Start(info)) {
                try {
                    var result = child.StandardOutput.ReadLineAsync();
                    Check(result.Wait(5000), "fixture stalled");
                    IntPtr handle = new IntPtr(Int64.Parse(result.Result));
                    Exception fault = null;
                    var test = new Thread(new ThreadStart(delegate {
                        try {
                            var root = AutomationElement.FromHandle(handle);
                            Check(root.Current.ProcessId == child.Id, "unexpected window");
                            var edits = root.FindAll(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                            Check(edits.Count == 5, "fixture edits missing");
                            int self = Process.GetCurrentProcess().Id;
                            var selected = edits[0];
                            var pattern = (TextPattern)selected.GetCurrentPattern(TextPattern.Pattern);
                            var rects = pattern.GetSelection()[0].GetBoundingRectangles();
                            Check(rects.Length > 0, "selected text must have a visible rectangle");
                            Rect r = rects[0];
                            Point inside = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
                            Point outside = new Point(r.Left, r.Bottom + 50);
                            Check(SelectionReader.ReadSelection(selected, inside, self) == Sample, "mixed-language selection");
                            Check(SelectionReader.ReadSelection(selected, outside, self) == null, "outside highlighted text");
                            Check(SelectionReader.ReadSelection(selected, inside, child.Id) == null, "own window");
                            for (int i = 1; i < 5; i++) {
                                Rect edit = edits[i].Current.BoundingRectangle;
                                var pt = new Point(edit.Left + 5, edit.Top + edit.Height / 2);
                                Check(SelectionReader.ReadSelection(edits[i], pt, self) == null,
                                    "caret, password, whitespace or oversized " + i);
                            }
                        } catch (Exception ex) { fault = ex; }
                    }));
                    test.IsBackground = true;
                    test.SetApartmentState(ApartmentState.MTA);
                    test.Start();
                    Check(test.Join(8000), "UIA query timeout");
                    if (fault != null) throw fault;
                } finally {
                    if (!child.HasExited) {
                        child.StandardInput.WriteLine("stop");
                        if (!child.WaitForExit(2000)) child.Kill();
                    }
                }
            }
        }
    }
}
