using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>The RMS install log: one file per day, and its latest lines for the RMS tab.</summary>
    public sealed class RmsLog : IRmsLog
    {
        private const int KeptLines = 300;

        private readonly object _gate = new object();
        private readonly Queue<string> _recent = new Queue<string>();

        public RmsLog(string folder)
        {
            Folder = folder ?? string.Empty;

            // What happened earlier today is still of interest after a restart.
            try
            {
                string today = FileOf(DateTime.Now);
                if (File.Exists(today))
                {
                    foreach (string line in File.ReadAllLines(today, Encoding.UTF8))
                        Keep(line);
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RMS", "Log", "Could not read the RMS log: " + ex.Message, ex.ToString());
            }
        }

        public string Folder { get; }

        public event EventHandler Written;

        public IReadOnlyList<string> Recent
        {
            get
            {
                lock (_gate)
                {
                    return _recent.ToArray();
                }
            }
        }

        public void Write(string text)
        {
            DateTime now = DateTime.Now;
            string line = now.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture) + ", " + text;
            lock (_gate)
            {
                Keep(line);
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.AppendAllText(FileOf(now), line + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "RMS", "Log", "Could not write the RMS log: " + ex.Message, ex.ToString());
                }
            }

            Written?.Invoke(this, EventArgs.Empty);
        }

        private void Keep(string line)
        {
            _recent.Enqueue(line);
            while (_recent.Count > KeptLines)
                _recent.Dequeue();
        }

        private string FileOf(DateTime day)
        {
            return Path.Combine(Folder, "RMS_" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
        }
    }
}
