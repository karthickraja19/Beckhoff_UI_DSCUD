using System;
using System.IO;
using Newtonsoft.Json;
using Teal.Library.Contracts.Models;
using Teal.Library.Log;

namespace Nova.Hive
{
    /// <summary>What has to be known of a downtime to carry on in it after the HMI was closed.</summary>
    public sealed class SavedDowntime
    {
        /// <summary>The code that put HIVE down, planned or not.</summary>
        public HiveError Error { get; set; }

        /// <summary>Debug units used so far (PD-17, or an unplanned code).</summary>
        public int DebugUnits { get; set; }

        /// <summary>True when the HMI raised the downtime itself and asks the PLC to stop.</summary>
        public bool HmiStop { get; set; }

        /// <summary>The audit run (PD-11, 13, 14), or null.</summary>
        public SavedAudit Audit { get; set; }
    }

    /// <summary>
    /// Keeps the downtime HIVE is in as HiveDowntime.json beside LatestHiveState.ini, which
    /// holds only the state number. Without the code a planned downtime would become an
    /// unplanned one when the HMI is started again: no PD-17, no unit limit, no audit keys.
    /// </summary>
    /// <remarks>
    /// Written on every change while HIVE is down, whether or not the gateway has answered yet,
    /// and deleted when HIVE leaves downtime. Read only when HIVE starts in downtime.
    /// </remarks>
    public sealed class HiveDowntimeFile
    {
        private readonly string _file;

        public HiveDowntimeFile(string stateFile)
        {
            string folder = string.IsNullOrWhiteSpace(stateFile) ? null : Path.GetDirectoryName(stateFile);
            _file = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "HiveDowntime.json");
        }

        /// <summary>The saved downtime, or null when there is none or it cannot be read.</summary>
        public SavedDowntime Read()
        {
            try
            {
                if (_file == null || !File.Exists(_file))
                    return null;

                var saved = JsonConvert.DeserializeObject<SavedDowntime>(File.ReadAllText(_file));
                return saved != null && saved.Error != null && !string.IsNullOrWhiteSpace(saved.Error.Code) ? saved : null;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "StateFile", "Could not read " + _file + ": " + ex.Message, ex.ToString());
                return null;
            }
        }

        /// <summary>Writes the downtime; null deletes the file.</summary>
        public void Save(SavedDowntime downtime)
        {
            if (_file == null)
                return;

            try
            {
                if (downtime == null)
                {
                    if (File.Exists(_file))
                        File.Delete(_file);
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllText(_file, JsonConvert.SerializeObject(downtime, Formatting.Indented));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "StateFile", "Could not write " + _file + ": " + ex.Message, ex.ToString());
            }
        }
    }
}
