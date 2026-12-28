using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Nova.Abstractions.Services;

namespace Nova.Core.Services
{
    /// <summary>
    /// Persists local RMS version/hash metadata in <c>Data\Settings\RmsState.json</c>
    /// using atomic replace semantics.
    /// </summary>
    public sealed class JsonRmsStateStore : IRmsStateStore
    {
        private const string FileName = "RmsState.json";

        private readonly string _path;
        private readonly object _gate = new object();
        private RmsLocalState _current;

        public JsonRmsStateStore(string dataDirectory)
        {
            _path = Path.Combine(dataDirectory ?? string.Empty, "Settings", FileName);
            _current = Read();
        }

        public RmsLocalState Current
        {
            get
            {
                lock (_gate)
                {
                    return Clone(_current);
                }
            }
        }

        public bool Save(RmsLocalState state, out string error)
        {
            error = null;
            if (state == null)
            {
                error = "RMS state cannot be null.";
                return false;
            }

            lock (_gate)
            {
                RmsLocalState next = Clone(state);
                if (!Write(next, out error))
                    return false;

                _current = next;
                return true;
            }
        }

        private RmsLocalState Read()
        {
            try
            {
                if (File.Exists(_path))
                {
                    var loaded = JsonConvert.DeserializeObject<RmsLocalState>(File.ReadAllText(_path, Encoding.UTF8));
                    if (loaded != null)
                        return loaded;
                }
            }
            catch (Exception)
            {
                // Unreadable state falls back to a clean default rather than blocking startup.
            }

            return new RmsLocalState();
        }

        private bool Write(RmsLocalState state, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                string temporary = _path + ".tmp";
                File.WriteAllText(temporary, JsonConvert.SerializeObject(state, Formatting.Indented), Encoding.UTF8);
                if (File.Exists(_path))
                    File.Replace(temporary, _path, null);
                else
                    File.Move(temporary, _path);
                return true;
            }
            catch (Exception ex)
            {
                error = "The RMS state could not be saved: " + ex.Message;
                return false;
            }
        }

        private static RmsLocalState Clone(RmsLocalState source)
        {
            return new RmsLocalState
            {
                CurrentVersion = source.CurrentVersion ?? string.Empty,
                CurrentHash = source.CurrentHash ?? string.Empty,
                LastSyncedUtc = source.LastSyncedUtc,
                LastStatus = source.LastStatus,
                LastError = source.LastError ?? string.Empty,
                BackupDirectory = source.BackupDirectory ?? string.Empty,
            };
        }
    }
}
