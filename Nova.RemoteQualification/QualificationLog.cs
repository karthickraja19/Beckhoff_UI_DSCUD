using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Teal.Library.Log;

namespace Nova.RemoteQualification
{
    /// <summary>
    /// Writes the log that is sent to ICT. Every line is a copy of one HIVE message (JSON text).
    ///
    ///   {HIVE log folder}\Remote Qualification\Machine Data\20261222\hour_09.txt    finished units
    ///   {HIVE log folder}\Remote Qualification\Machine Error\20261222\hour_09.txt   cleared alarms
    ///   {HIVE log folder}\Remote Qualification\Machine State\20261222.txt           HIVE state changes
    /// </summary>
    public static class QualificationLog
    {
        // ---------- Set once when the software starts (App.xaml.cs) ----------

        /// <summary>Is "Remote Qualification" ON? (Setting page, General tab)</summary>
        public static Func<bool> IsOn = () => false;

        /// <summary>The HIVE log folder.</summary>
        public static string Folder = "";

        /// <summary>This machine's HIVE sequence number. ICT wants the log of sequence 0 only.</summary>
        public static int Sequence;

        /// <summary>
        /// The file with the dummy values of the dry run (Data\DryRunDummyValues.json).
        /// Blank = no dummy values (App.config DryRunDummyValues is not "true").
        /// </summary>
        public static string DummyValuesFile = "";

        /// <summary>
        /// The blob file of a dry run unit (App.config DryRunBlobFile). {unit_sn} and {time} are
        /// filled in for each unit. Only the file name goes into the log. Blank = no blob.
        /// </summary>
        public static string BlobFile = "";

        // ---------- The keys ICT wants on every line. One missing key = rejected. ----------
        // They are written in this order (the order of the sample log); any other key comes after them.

        private static readonly string[] UnitKeys = { "unit_sn", "pass", "input_time", "output_time" };
        private static readonly string[] UnitSerialsKeys = { "station_id", "mac_addr", "machine_type", "failure_code" };
        private static readonly string[] UnitDataKeys =
        {
            "hive_state", "output_ct", "unit_ct", "sw_version", "limits_version", "fixture_id", "head_id", "sequence", "ver_dig",
        };

        private static readonly string[] StateKeys = { "machine_state", "state_change_time" };
        private static readonly string[] StateDataKeys =
        {
            "machine_type", "degraded_status", "degraded_sequence", "u_id", "previous_state", "sequence", "sw_version",
            "unique_machine_state_id", "MS_SHA1",
        };

        private static readonly string[] ErrorKeys = { "message", "code", "severity", "occurrence_time", "resolved_time" };
        private static readonly string[] ErrorDataKeys = { "hive_state", "error_detail" };

        private static readonly object OneAtATime = new object();

        // ---------- What the HIVE software calls ----------

        public static void SaveUnit(string hiveMessage, DateTime outputTime)
        {
            Save(HourFile("Machine Data", outputTime), hiveMessage, line =>
            {
                if (DryRun.IsOn)
                {
                    AddDummyValues(line);
                    AddBlobName(line, outputTime);
                }

                PutInOrder(line, UnitKeys);
                PutInOrder(Part(line, "serials"), UnitSerialsKeys);
                PutInOrder(Part(line, "data"), UnitDataKeys);
            });
        }

        public static void SaveState(string hiveMessage, DateTime changeTime)
        {
            string file = Path.Combine("Machine State", changeTime.ToString("yyyyMMdd") + ".txt");
            Save(file, hiveMessage, line =>
            {
                PutInOrder(line, StateKeys);
                PutInOrder(Part(line, "data"), StateDataKeys);
            });
        }

        public static void SaveError(string hiveMessage, DateTime resolvedTime, int hiveState)
        {
            Save(HourFile("Machine Error", resolvedTime), hiveMessage, line =>
            {
                Part(line, "data")["hive_state"] = hiveState;
                PutInOrder(line, ErrorKeys);
                PutInOrder(Part(line, "data"), ErrorDataKeys);
            });
        }

        // ---------- Dummy values: only in this log, only in the dry run, never sent to HIVE ----------

        private static JObject _dummyValues = new JObject();

        /// <summary>Reads the dummy values file. Called each time the dry run is switched on.</summary>
        public static void ReadDummyValues()
        {
            _dummyValues = new JObject();
            if (string.IsNullOrWhiteSpace(DummyValuesFile))
                return;

            try
            {
                var asText = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };
                _dummyValues = JsonConvert.DeserializeObject<JObject>(File.ReadAllText(DummyValuesFile), asText) ?? new JObject();
                Logger.WriteLog(LogType.Info, "RemoteQualification", "Log",
                    "DUMMY VALUES are ON: a parameter the machine does not give is written from " + DummyValuesFile, "");
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RemoteQualification", "Log",
                    "[Error/Alert] The dummy values could not be read, so none are written: " + ex.Message, ex.ToString());
            }
        }

        /// <summary>Adds each dummy value whose key the machine gave no value for. A real value is never replaced.</summary>
        private static void AddDummyValues(JObject line)
        {
            foreach (string name in new[] { "serials", "data" })
            {
                if (!(_dummyValues[name] is JObject dummies))
                    continue;

                JObject part = Part(line, name);
                foreach (JProperty dummy in dummies.Properties())
                {
                    if (string.IsNullOrEmpty((string)part[dummy.Name]))
                        part[dummy.Name] = dummy.Value.DeepClone();
                }
            }
        }

        /// <summary>Writes the blob file name, when the unit has no real blob. The file itself is not opened or sent.</summary>
        private static void AddBlobName(JObject line, DateTime outputTime)
        {
            bool hasRealBlob = line["blobs"] is JArray blobs && blobs.Count > 0;
            if (hasRealBlob || string.IsNullOrWhiteSpace(BlobFile))
                return;

            string file = BlobFile
                .Replace("{unit_sn}", (string)line["unit_sn"])
                .Replace("{time}", outputTime.ToString("yyyyMMddHHmmss"));

            line["blobs"] = new JArray(new JObject { ["file_name"] = Path.GetFileName(file) });
        }

        // ---------- How a line is written ----------

        private static void Save(string file, string hiveMessage, Action<JObject> complete)
        {
            try
            {
                if (!IsOn() || Sequence != 0)
                    return;

                // Keep the times as the text they are.
                var asText = new JsonSerializerSettings { DateParseHandling = DateParseHandling.None };
                JObject line = JsonConvert.DeserializeObject<JObject>(hiveMessage, asText);

                complete(line);
                ReplaceNulls(line);

                string path = Path.Combine(Folder, "Remote Qualification", file);
                lock (OneAtATime)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.AppendAllText(path, line.ToString(Formatting.None) + Environment.NewLine);
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RemoteQualification", "Log",
                    "Could not write the remote qualification log: " + ex.Message, ex.ToString());
            }
        }

        private static string HourFile(string folder, DateTime time)
        {
            return Path.Combine(folder, time.ToString("yyyyMMdd"), "hour_" + time.ToString("HH") + ".txt");
        }

        /// <summary>
        /// Puts these keys first, in this order. A key the machine has no value for is written
        /// as "" - ICT wants to see the key.
        /// </summary>
        private static void PutInOrder(JObject part, string[] keys)
        {
            // Last key first: each one is put in front of the ones before it.
            foreach (string key in keys.Reverse())
            {
                JToken value = part[key] ?? "";
                part.Remove(key);
                part.AddFirst(new JProperty(key, value));
            }
        }

        /// <summary>ICT does not accept null, only "".</summary>
        private static void ReplaceNulls(JObject line)
        {
            foreach (JValue value in line.Descendants().OfType<JValue>().ToList())
            {
                if (value.Type == JTokenType.Null)
                    value.Replace("");
            }
        }

        private static JObject Part(JObject line, string name)
        {
            if (!(line[name] is JObject))
                line[name] = new JObject();

            return (JObject)line[name];
        }
    }
}
