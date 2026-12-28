using System;
using System.Collections.Generic;
using System.IO;
using Teal.Library.Contracts.Models;
using Teal.Library.Log;

namespace Nova.Hive
{
    /// <summary>
    /// Keeps the last HIVE state in C:\Hive\LatestHiveState.ini, as the sequence logic
    /// document asks. The state is written only after the gateway has accepted it, so the
    /// file always matches what HIVE knows, and it is read at startup so the machine
    /// carries on in the state it was left in.
    /// </summary>
    /// <remarks>
    /// File format:
    /// <code>
    /// [machine_state]
    /// sequence_0=5
    /// sequence_21=5
    /// </code>
    /// One line per sequence (DFM v5.6 pp.12-13); saving one leaves the others as they are.
    /// </remarks>
    public sealed class LatestHiveStateFile
    {
        private readonly string _file;

        public LatestHiveStateFile(string file)
        {
            _file = file;
        }

        /// <summary>The state written last time, or <paramref name="defaultState"/> if there is none.</summary>
        public int Read(int sequence, int defaultState)
        {
            try
            {
                if (!File.Exists(_file))
                    return defaultState;

                string wanted = "sequence_" + sequence + "=";

                foreach (string line in File.ReadAllLines(_file))
                {
                    string text = line.Trim();
                    if (!text.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
                        continue;

                    int state;
                    if (int.TryParse(text.Substring(wanted.Length).Trim(), out state))
                        return state;
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "StateFile", "Could not read " + _file + ": " + ex.Message, ex.ToString());
            }

            return defaultState;
        }

        /// <summary>Writes the state the gateway has just accepted.</summary>
        public void Save(int sequence, int state)
        {
            try
            {
                string folder = Path.GetDirectoryName(_file);
                if (!string.IsNullOrEmpty(folder))
                    Directory.CreateDirectory(folder);

                string key = "sequence_" + sequence + "=";
                var lines = new List<string> { "[machine_state]", key + state };

                // The other sequences' lines are kept.
                if (File.Exists(_file))
                {
                    foreach (string line in File.ReadAllLines(_file))
                    {
                        string text = line.Trim();
                        if (text.StartsWith("sequence_", StringComparison.OrdinalIgnoreCase)
                            && !text.StartsWith(key, StringComparison.OrdinalIgnoreCase))
                            lines.Add(text);
                    }
                }

                File.WriteAllLines(_file, lines);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "StateFile", "Could not write " + _file + ": " + ex.Message, ex.ToString());
            }
        }
    }
}
