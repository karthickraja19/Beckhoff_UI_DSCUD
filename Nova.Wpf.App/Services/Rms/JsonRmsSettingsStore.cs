using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>The RMS tab's settings, in <c>Data\Settings\RmsSettings.json</c>.</summary>
    public sealed class JsonRmsSettingsStore : IRmsSettingsStore
    {
        private readonly string _path;
        private readonly object _gate = new object();
        private RmsSettings _current;

        /// <param name="initial">Used until the tab has been saved once.</param>
        public JsonRmsSettingsStore(string dataDirectory, RmsSettings initial)
        {
            _path = Path.Combine(dataDirectory ?? string.Empty, "Settings", "RmsSettings.json");
            _current = Read() ?? initial ?? new RmsSettings();
        }

        public RmsSettings Current
        {
            get
            {
                lock (_gate)
                {
                    return _current.Clone();
                }
            }
        }

        public bool Save(RmsSettings settings, out string error)
        {
            error = null;
            lock (_gate)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path));
                    string temporary = _path + ".tmp";
                    File.WriteAllText(temporary, JsonConvert.SerializeObject(settings, Formatting.Indented), Encoding.UTF8);
                    if (File.Exists(_path))
                        File.Replace(temporary, _path, null);
                    else
                        File.Move(temporary, _path);

                    _current = settings.Clone();
                    return true;
                }
                catch (Exception ex)
                {
                    error = "The RMS settings could not be saved: " + ex.Message;
                    return false;
                }
            }
        }

        private RmsSettings Read()
        {
            try
            {
                return File.Exists(_path) ? JsonConvert.DeserializeObject<RmsSettings>(File.ReadAllText(_path, Encoding.UTF8)) : null;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RMS", "Settings", "Could not read " + _path + ": " + ex.Message, ex.ToString());
                return null;
            }
        }
    }
}
