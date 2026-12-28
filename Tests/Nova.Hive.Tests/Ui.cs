using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nova.Hive.Tests
{
    /// <summary>
    /// Drives the real dialogs from the test thread: finds the open window, presses its buttons,
    /// and sends the keys a badge reader or SN scanner sends.
    /// </summary>
    internal static class Ui
    {
        public static Dispatcher Thread;
        public static uint NativeThreadId;

        public static T Get<T>(Func<T> read) { return Thread.Invoke(read); }
        public static void Do(Action action) { Thread.Invoke(action); }

        /// <summary>Starts something that opens a modal dialog; does not wait for it.</summary>
        public static void Post(Action action) { Thread.BeginInvoke(action); }

        /// <summary>Lets everything already queued on the screen thread finish.</summary>
        public static void Settle(int ms = 60)
        {
            System.Threading.Thread.Sleep(ms);
            Thread.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }

        public static bool Until(Func<bool> condition, int timeoutMs)
        {
            Stopwatch clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                if (condition())
                    return true;
                System.Threading.Thread.Sleep(20);
            }
            return condition();
        }

        public static List<T> Open<T>() where T : Window
        {
            return Get(() => Application.Current.Windows.OfType<T>().Where(w => w.IsLoaded && w.IsVisible).ToList());
        }

        public static T Wait<T>(int timeoutMs = 5000) where T : Window
        {
            T found = null;
            Until(() => (found = Open<T>().LastOrDefault()) != null, timeoutMs);
            if (found == null)
                throw new TestError("the window " + typeof(T).Name + " did not open. " + WhatIsOpen());
            Settle();
            return found;
        }

        public static void WaitClosed(Window window)
        {
            if (!Until(() => !Get(() => window.IsVisible), 5000))
                throw new TestError(window.GetType().Name + " did not close. " + WhatIsOpen());
            Settle(20);
        }

        public static string WhatIsOpen()
        {
            List<string> names = Get(() => Application.Current.Windows.OfType<Window>()
                .Where(w => w.IsVisible && w != Application.Current.MainWindow).Select(w => w.GetType().Name).ToList());
            string message = MessageText();
            if (message != null)
                names.Add("message \"" + message + "\"");
            return "Open now: " + (names.Count == 0 ? "nothing" : string.Join(", ", names));
        }

        public static FrameworkElement Named(Window window, string name)
        {
            var element = window.FindName(name) as FrameworkElement;
            if (element == null)
                throw new TestError(window.GetType().Name + " has no " + name);
            return element;
        }

        public static bool Enabled(Window window, string name) { return Get(() => Named(window, name).IsEnabled); }

        public static string Text(Window window, string name)
        {
            return Get(() =>
            {
                FrameworkElement element = Named(window, name);
                var block = element as TextBlock;
                return block != null ? block.Text : ((TextBox)element).Text;
            });
        }

        public static void Click(Window window, string name) { Click(Get(() => (ButtonBase)Named(window, name)), name); }

        private static void Click(ButtonBase button, string name)
        {
            if (!Get(() => button.IsEnabled && button.IsVisible))
                throw new TestError("the button " + name + " is disabled or hidden, an operator could not press it");
            Post(() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)));
            Settle();
        }

        /// <summary>Cancel has no name in some dialogs: it is the button that is neither OK nor To MES Check.</summary>
        public static void Cancel(Window window)
        {
            Button cancel = Get(() => All<Button>(window).First(b => b.IsVisible
                && b.Name != "OkButton" && b.Name != "CheckButton" && b.Name != "RunningButton" && b.Name != "PlannedButton"
                && b.Name != "ManualButton" && b.Name != "BackButton"));
            Click(cancel, "Cancel");
            WaitClosed(window);
        }

        public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                var match = child as T;
                if (match != null)
                    yield return match;
                foreach (T deeper in All<T>(child))
                    yield return deeper;
            }
        }

        // ---------- badge reader and scanner: characters, then Enter ----------

        public static void Scan(TextBox box, string text)
        {
            Do(() => { Characters(box, text); Enter(box); });
            Settle(80);
        }

        /// <summary>A person typing: 60 ms between keys.</summary>
        public static void TypeByHand(TextBox box, string text)
        {
            foreach (char c in text)
            {
                Do(() => Characters(box, c.ToString()));
                System.Threading.Thread.Sleep(60);
            }
            Do(() => Enter(box));
            Settle(80);
        }

        private static void Characters(TextBox box, string text)
        {
            box.RaiseEvent(new TextCompositionEventArgs(InputManager.Current.PrimaryKeyboardDevice,
                new TextComposition(InputManager.Current, box, text)) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
        }

        public static void Enter(TextBox box)
        {
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box), 0, Key.Enter)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }

        // ---------- rows of the procedure dialog ----------

        public static T Row<T>(ProcedureDialog dialog, string label) where T : FrameworkElement
        {
            return Get(() =>
            {
                var body = (Grid)Named(dialog, "Body");
                TextBlock text = body.Children.OfType<TextBlock>().FirstOrDefault(t => Grid.GetColumn(t) == 0 && t.Text == label);
                if (text == null)
                {
                    throw new TestError("no row \"" + label + "\"; the rows are: " + string.Join(" | ",
                        body.Children.OfType<TextBlock>().Where(t => Grid.GetColumn(t) == 0).Select(t => t.Text)));
                }
                return body.Children.OfType<T>().First(c => Grid.GetRow(c) == Grid.GetRow(text) && Grid.GetColumn(c) == 1);
            });
        }

        // ---------- MessageBox: a native window ----------

        public static string MessageText()
        {
            IntPtr box = MessageWindow();
            if (box == IntPtr.Zero)
                return null;
            var text = new StringBuilder(2000);
            GetWindowText(GetDlgItem(box, 0xFFFF), text, text.Capacity);
            return text.ToString();
        }

        public static string CloseMessage(int timeoutMs = 5000)
        {
            if (!Until(() => MessageWindow() != IntPtr.Zero, timeoutMs))
                throw new TestError("no message was shown. " + WhatIsOpen());
            string text = MessageText();
            IntPtr box = MessageWindow();
            PostMessage(box, 0x0010, IntPtr.Zero, IntPtr.Zero);   // WM_CLOSE = OK on a box with only OK
            Until(() => MessageWindow() != box, 3000);
            Settle();
            return text;
        }

        private static IntPtr MessageWindow()
        {
            IntPtr found = IntPtr.Zero;
            EnumThreadWindows(NativeThreadId, (handle, p) =>
            {
                var name = new StringBuilder(64);
                GetClassName(handle, name, name.Capacity);
                if (name.ToString() != "#32770" || !IsWindowVisible(handle))
                    return true;
                found = handle;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>After each test: nothing stays open for the next one.</summary>
        public static void CloseEverything()
        {
            for (int i = 0; i < 30; i++)
            {
                IntPtr box = MessageWindow();
                if (box != IntPtr.Zero)
                    PostMessage(box, 0x0010, IntPtr.Zero, IntPtr.Zero);
                bool any = Get(() =>
                {
                    Window top = Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsVisible && w != Application.Current.MainWindow);
                    if (top == null)
                        return false;
                    var alarm = top as AlarmPopup;
                    if (alarm != null)
                        alarm.Closable = true;
                    top.Close();
                    return true;
                });
                Settle(30);
                if (!any && box == IntPtr.Zero)
                    return;
            }
        }

        private delegate bool EnumProc(IntPtr handle, IntPtr p);
        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, EnumProc proc, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr h, int id);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    }
}
