using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace Nova.Hive.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class CaseAttribute : Attribute
    {
        public CaseAttribute(string id, string title) { Id = id; Title = title; }
        public string Id { get; }
        public string Title { get; }
    }

    /// <summary>What one test found. A check that fails does not stop the test, so all of them are reported.</summary>
    internal sealed class Result
    {
        public string Id, Title, Verdict = "Pass";
        public readonly List<string> Failed = new List<string>();
        public readonly List<string> Changed = new List<string>();
        public readonly List<string> Questions = new List<string>();
        public readonly List<string> Seen = new List<string>();
        public int Checks;

        public void Check(bool ok, string expected, object found = null)
        {
            Checks++;
            if (!ok) Failed.Add(expected + (found != null ? " - found: " + found : ""));
        }

        public void Equal(object expected, object found, string what)
        {
            Check(string.Equals(Convert.ToString(expected), Convert.ToString(found), StringComparison.Ordinal), what + " is " + expected, found ?? "(nothing)");
        }
    }

    /// <summary>
    /// Runs the cases of Docs\HIVE_Test_Cases.md against the real HIVE code. The windows open on a
    /// desktop of their own, not on the user's screen. "--show" runs them on the screen instead.
    /// Arguments: [--show] [--out results.md] [case id prefix ...]
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (!args.Contains("--inner") && !args.Contains("--show"))
                return RunOnHiddenDesktop(args);

            string log = Value(args, "--log");
            StreamWriter writer = log != null ? new StreamWriter(log, false, Encoding.UTF8) { AutoFlush = true } : null;
            if (writer != null) Console.SetOut(writer);

            int failed = 0;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var main = new Window { Width = 300, Height = 200, ShowInTaskbar = false, Title = "HIVE tests" };
            app.MainWindow = main;
            main.Show();
            Ui.Thread = app.Dispatcher;
            Ui.NativeThreadId = Ui.GetCurrentThreadId();

            var worker = new Thread(() =>
            {
                try { failed = RunAll(args); }
                catch (Exception ex) { Console.WriteLine("RUNNER FAILED: " + ex); failed = 99; }
                app.Dispatcher.BeginInvoke(new Action(() => app.Shutdown()));
            }) { IsBackground = true };
            worker.Start();
            app.Run();
            if (writer != null) writer.Dispose();
            return failed;
        }

        private static string Value(string[] args, string name)
        {
            int at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        private static int RunAll(string[] args)
        {
            string outFile = Value(args, "--out");
            List<string> wanted = args.Where(a => !a.StartsWith("--") && a != outFile && a != Value(args, "--log")).ToList();
            var cases = typeof(Tests).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Select(m => new { Method = m, Case = m.GetCustomAttribute<CaseAttribute>() })
                .Where(c => c.Case != null && (wanted.Count == 0 || wanted.Any(w => c.Case.Id.StartsWith(w, StringComparison.OrdinalIgnoreCase))))
                .ToList();

            var results = new List<Result>();
            foreach (var c in cases)
            {
                var result = new Result { Id = c.Case.Id, Title = c.Case.Title };
                Stopwatch clock = Stopwatch.StartNew();
                var run = new Thread(() =>
                {
                    try
                    {
                        using (var rig = new Rig())
                        {
                            try { c.Method.Invoke(null, new object[] { rig, result }); }
                            finally { Ui.CloseEverything(); }
                        }
                    }
                    catch (TargetInvocationException ex)
                    {
                        result.Failed.Add(ex.InnerException is TestError ? ex.InnerException.Message : "ERROR " + ex.InnerException);
                    }
                    catch (Exception ex) { result.Failed.Add("ERROR " + ex); }
                }) { IsBackground = true };
                run.Start();
                if (!run.Join(TimeSpan.FromSeconds(90)))
                {
                    result.Failed.Add("ERROR the test did not finish in 90 s. " + Ui.WhatIsOpen());
                    Ui.CloseEverything();
                }

                result.Verdict = result.Failed.Count > 0 ? "FAIL" : result.Questions.Count > 0 ? "Question"
                    : result.Changed.Count > 0 ? "Changed in v5.6" : result.Checks == 0 ? "NO CHECK" : "Pass";
                results.Add(result);

                Console.WriteLine(result.Verdict.PadRight(16) + result.Id.PadRight(9) + result.Title + "  (" + result.Checks + " checks, " + clock.ElapsedMilliseconds + " ms)");
                foreach (string line in result.Failed) Console.WriteLine("        FAILED   " + line);
                foreach (string line in result.Changed) Console.WriteLine("        v5.6     " + line);
                foreach (string line in result.Questions) Console.WriteLine("        QUESTION " + line);
                foreach (string line in result.Seen) Console.WriteLine("        seen     " + line);
            }

            Console.WriteLine();
            foreach (var group in results.GroupBy(r => r.Verdict).OrderBy(g => g.Key))
                Console.WriteLine(group.Key + ": " + group.Count());
            if (outFile != null) File.WriteAllText(outFile, Markdown(results), new UTF8Encoding(false));
            return results.Count(r => r.Verdict == "FAIL" || r.Verdict == "NO CHECK");
        }

        private static string Markdown(List<Result> results)
        {
            var text = new StringBuilder("| ID | Case | Result | Found |\n|---|---|---|---|\n");
            foreach (Result r in results)
            {
                string found = string.Join("<br>", r.Failed.Concat(r.Changed).Concat(r.Questions));
                text.Append("| " + r.Id + " | " + r.Title + " | " + (r.Verdict == "FAIL" ? "**Fail**" : r.Verdict) + " | "
                    + found.Replace("|", "/").Replace("\r", "").Replace("\n", " ") + " |\n");
            }
            return text.ToString();
        }

        // ---------- the hidden desktop ----------

        private static int RunOnHiddenDesktop(string[] args)
        {
            string log = Path.Combine(Path.GetTempPath(), "NovaHiveTests_" + Guid.NewGuid().ToString("N") + ".log");
            const string name = "NovaHiveTests";
            IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero) { Console.WriteLine("No hidden desktop: " + Marshal.GetLastWin32Error()); return 98; }

            var start = new STARTUPINFO { cb = Marshal.SizeOf(typeof(STARTUPINFO)), lpDesktop = name };
            PROCESS_INFORMATION info;
            var line = new StringBuilder("\"" + Assembly.GetExecutingAssembly().Location + "\" --inner --log \"" + log + "\" "
                + string.Join(" ", args.Select(a => "\"" + a + "\"")));
            if (!CreateProcess(null, line, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref start, out info))
            { Console.WriteLine("Could not start: " + Marshal.GetLastWin32Error()); return 97; }

            using (Process process = Process.GetProcessById(info.dwProcessId))
            {
                long shown = 0;
                bool ended;
                do
                {
                    ended = process.WaitForExit(500);
                    if (!File.Exists(log)) continue;
                    using (var file = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        file.Position = shown;
                        var reader = new StreamReader(file, Encoding.UTF8);
                        Console.Write(reader.ReadToEnd());
                        shown = file.Length;
                    }
                } while (!ended);
                uint code;
                GetExitCodeProcess(info.hProcess, out code);
                CloseDesktop(desktop);
                try { File.Delete(log); } catch (IOException) { }
                return (int)code;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcess(string app, StringBuilder line, IntPtr pa, IntPtr ta, bool inherit, uint flags,
            IntPtr environment, string folder, ref STARTUPINFO start, out PROCESS_INFORMATION info);
    }
}
