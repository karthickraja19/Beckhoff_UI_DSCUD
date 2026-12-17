using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Shows a pop-up when a vibration sensor's warning or over-limit bit goes TRUE
    /// (symbol map ThirdPartyDevices.Vibration: VibrationWarning, OverJerk,
    /// TemperatureWarning, OverTemperature), whatever page is on screen.
    /// </summary>
    /// <remarks>
    /// The bits are ADS notifications <see cref="PlcSubscriptions.Watch(string, Type)"/>ed for
    /// the life of the HMI. The PLC decides what is a warning; this only tells the operator.
    /// A pop-up comes when a bit rises, and again every <see cref="RepeatEvery"/> for as long as a
    /// bit of that sensor stays TRUE (the limits are still not met); a bit that goes FALSE stops the
    /// reminders, and a new rise gives a pop-up at once. Bits that rise within <see cref="Gather"/>
    /// of each other share one pop-up. A bit already TRUE when the HMI starts is a rise.
    /// The pop-up is yellow when it holds only the vibration warning, red when anything else is in it.
    /// Nothing is written to the PLC.
    /// </remarks>
    public sealed class VibrationWarningMonitor : IDisposable
    {
        private static readonly TimeSpan Gather = TimeSpan.FromMilliseconds(500);

        /// <summary>How long a bit may stay TRUE before its pop-up comes again.</summary>
        private static readonly TimeSpan RepeatEvery = TimeSpan.FromMinutes(2);

        /// <summary>How often the monitor looks for a pop-up that is due again.</summary>
        private static readonly TimeSpan RepeatCheck = TimeSpan.FromSeconds(10);

        /// <summary>The map key of the one condition that is a caution (yellow); every other one is red.</summary>
        private const string CautionKey = "VibrationWarning";

        /// <summary>The map keys that raise the pop-up, with the words shown for them.</summary>
        private static readonly KeyValuePair<string, string>[] Conditions =
        {
            new KeyValuePair<string, string>("VibrationWarning", "Vibration warning"),
            new KeyValuePair<string, string>("OverJerk", "Over-jerk"),
            new KeyValuePair<string, string>("TemperatureWarning", "Temperature warning"),
            new KeyValuePair<string, string>("OverTemperature", "Over-temperature"),
        };

        private readonly PlcSubscriptions _subscriptions;
        private readonly IDialogService _dialog;
        private readonly Func<string> _station;
        private readonly Dictionary<string, Watched> _watched = new Dictionary<string, Watched>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, Type>> _names = new List<KeyValuePair<string, Type>>();

        /// <summary>
        /// Per sensor, the bits that must all be TRUE before a pop-up may come: Monitoring is on and
        /// the sensor answers with valid data. Without them the PLC's warning bits are old values.
        /// </summary>
        private static readonly string[] SignalKeys = { "Monitoring", "Connected", "DataValid" };

        private readonly Dictionary<int, List<string>> _signal = new Dictionary<int, List<string>>();
        private readonly Dictionary<string, int> _signalIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new object();
        private readonly List<Watched> _pending = new List<Watched>();
        private bool _flushScheduled;
        private bool _started;
        private System.Threading.Timer _repeat;

        public VibrationWarningMonitor(PlcSubscriptions subscriptions, DeviceBlockSymbols block, IDialogService dialog, Func<string> station = null)
        {
            _station = station;
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            _dialog = dialog ?? throw new ArgumentNullException(nameof(dialog));

            List<DeviceInstanceSymbol> instances = (block ?? new DeviceBlockSymbols()).MappedInstances.ToList();
            for (int n = 0; n < instances.Count; n++)
            {
                string sensor = string.IsNullOrWhiteSpace(instances[n].Name) ? "Vibration sensor " + (n + 1) : instances[n].Name.Trim();

                // The names stored in the PLC (config.sdevicename, config.sstationname), when the map has them.
                string namePath = NamePath(block, instances[n], "DeviceName", 50);
                string stationPath = NamePath(block, instances[n], "StationName", 80);

                _signal[n] = new List<string>();
                foreach (string key in SignalKeys)
                {
                    DeviceMemberSymbol gate = block.Member(key);
                    if (gate == null || !string.Equals((gate.Type ?? string.Empty).Trim(), "BOOL", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string gatePath = instances[n].Path.Trim() + "." + gate.Symbol.Trim();
                    _signal[n].Add(gatePath);
                    _signalIndex[gatePath] = n;
                }

                foreach (KeyValuePair<string, string> condition in Conditions)
                {
                    DeviceMemberSymbol member = block.Member(condition.Key);
                    if (member == null || !string.Equals((member.Type ?? string.Empty).Trim(), "BOOL", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string path = instances[n].Path.Trim() + "." + member.Symbol.Trim();
                    _watched[path] = new Watched(path, n, sensor, condition.Value, namePath, stationPath,
                        string.Equals(condition.Key, CautionKey, StringComparison.OrdinalIgnoreCase));
                }
            }
        }

        /// <summary>
        /// The full path of a name member (a STRING of the given length) of one sensor, remembered
        /// so it is watched too; null when the map does not name it or types it otherwise.
        /// </summary>
        private string NamePath(DeviceBlockSymbols block, DeviceInstanceSymbol instance, string key, int length)
        {
            DeviceMemberSymbol member = block.Member(key);
            if (member == null || !string.Equals((member.Type ?? string.Empty).Trim().Replace(" ", string.Empty),
                    "STRING(" + length + ")", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string path = instance.Path.Trim() + "." + member.Symbol.Trim();
            if (!_names.Any(n => string.Equals(n.Key, path, StringComparison.OrdinalIgnoreCase)))
                _names.Add(new KeyValuePair<string, Type>(path, length == 50 ? typeof(PlcString50) : typeof(PlcString80)));

            return path;
        }

        /// <summary>The text the PLC holds in a watched STRING; null when it is not mapped, not read yet or blank.</summary>
        private string NameOf(string path)
        {
            IPlcString text;
            if (path == null || !_subscriptions.TryGet(path, out text) || text == null)
                return null;

            string value = (text.Value ?? string.Empty).Trim();
            return value.Length > 0 ? value : null;
        }

        /// <summary>False when the map names none of the four bits: nothing is watched.</summary>
        public bool IsAvailable => _watched.Count > 0;

        public void Start()
        {
            if (_started || _watched.Count == 0)
                return;

            _started = true;
            _subscriptions.ValueChanged += OnValueChanged;
            foreach (Watched watched in _watched.Values)
                _subscriptions.Watch(watched.Path, typeof(bool));
            foreach (KeyValuePair<string, Type> name in _names)
                _subscriptions.Watch(name.Key, name.Value);
            foreach (string gate in _signalIndex.Keys)
                _subscriptions.Watch(gate, typeof(bool));

            // The reminders: a pop-up comes back while a bit stays TRUE.
            _repeat = new System.Threading.Timer(_ => CheckRepeat(), null, RepeatCheck, RepeatCheck);
        }

        public void Stop()
        {
            if (!_started)
                return;

            _started = false;
            _subscriptions.ValueChanged -= OnValueChanged;
            _repeat?.Dispose();
            _repeat = null;
        }

        /// <summary>
        /// A bit that has stayed TRUE for <see cref="RepeatEvery"/> since its last pop-up is due
        /// again; so is everything else that is TRUE on the same sensor, so one pop-up holds it all.
        /// Nothing is shown while the PLC is not live: the values held then are old.
        /// </summary>
        private void CheckRepeat()
        {
            if (!_started || !_subscriptions.IsLive)
                return;

            bool schedule = false;
            lock (_sync)
            {
                DateTime now = DateTime.UtcNow;
                var due = _watched.Values.Where(w => w.IsOn && now - w.LastShown >= RepeatEvery && SignalOk(w.Index))
                    .Select(w => w.Index).Distinct().ToList();
                foreach (Watched watched in _watched.Values.Where(w => w.IsOn && due.Contains(w.Index)))
                {
                    if (!_pending.Contains(watched))
                        _pending.Add(watched);
                }

                if (_pending.Count > 0 && !_flushScheduled)
                    _flushScheduled = schedule = true;
            }

            if (schedule)
                Task.Delay(Gather).ContinueWith(_ => Show(), TaskScheduler.Default);
        }

        public void Dispose()
        {
            Stop();
        }

        /// <summary>Runs on the ADS thread: nothing slow.</summary>
        private void OnValueChanged(object sender, string symbol)
        {
            int sensorIndex;
            if (_signalIndex.TryGetValue(symbol, out sensorIndex))
            {
                SignalChanged(sensorIndex);
                return;
            }

            Watched watched;
            bool on;
            if (!_watched.TryGetValue(symbol, out watched) || !_subscriptions.TryGet(symbol, out on))
                return;

            bool schedule = false;
            lock (_sync)
            {
                bool rose = on && !watched.IsOn;
                watched.IsOn = on;

                // No signal from the sensor (Monitoring off, or it does not answer): the bit is an old value.
                if (!rose || !SignalOk(watched.Index))
                    return;

                _pending.Add(watched);
                if (!_flushScheduled)
                    _flushScheduled = schedule = true;
            }

            if (schedule)
                Task.Delay(Gather).ContinueWith(_ => Show(), TaskScheduler.Default);
        }

        /// <summary>True when the sensor gives a signal: Monitoring is on and it answers with valid data.</summary>
        private bool SignalOk(int index)
        {
            List<string> gates;
            if (!_signal.TryGetValue(index, out gates))
                return true;

            foreach (string gate in gates)
            {
                bool on;
                if (!_subscriptions.TryGet(gate, out on) || !on)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Monitoring or the sensor's answer changed. A sensor that has lost its signal starts again
        /// when it comes back (a warning still on then gets its pop-up); one that has it now and has
        /// a warning on that was never shown gets it.
        /// </summary>
        private void SignalChanged(int index)
        {
            bool ok = SignalOk(index);
            bool schedule = false;
            lock (_sync)
            {
                foreach (Watched watched in _watched.Values.Where(w => w.Index == index))
                {
                    if (!ok)
                        watched.LastShown = DateTime.MinValue;
                    else if (watched.IsOn && watched.LastShown == DateTime.MinValue && !_pending.Contains(watched))
                        _pending.Add(watched);
                }

                if (_pending.Count > 0 && !_flushScheduled)
                    _flushScheduled = schedule = true;
            }

            if (schedule)
                Task.Delay(Gather).ContinueWith(_ => Show(), TaskScheduler.Default);
        }

        private void Show()
        {
            List<Watched> rose;
            lock (_sync)
            {
                rose = _pending.Distinct().ToList();
                _pending.Clear();
                _flushScheduled = false;

                // A bit that went FALSE while the pop-up waited is not warned about.
                // Nor is one whose sensor has no signal now.
                rose = rose.Where(w => w.IsOn && SignalOk(w.Index)).ToList();
                DateTime now = DateTime.UtcNow;
                foreach (Watched watched in rose)
                    watched.LastShown = now;
            }

            if (rose.Count == 0)
                return;

            string nl = Environment.NewLine;
            var blocks = new List<string>();
            var lines = new List<string>();
            foreach (var sensor in rose.GroupBy(w => w.Index).OrderBy(g => g.Key))
            {
                Watched first = sensor.First();

                // The names the PLC stores for this sensor; the map's name and the station
                // profile stand in for a name the PLC leaves blank.
                string device = NameOf(first.NamePath) ?? first.Sensor;
                string station = NameOf(first.StationPath) ?? Station();
                string conditions = string.Join(", ", sensor.Select(w => w.Condition));

                blocks.Add((station.Length > 0 ? "Station: " + station + nl : string.Empty)
                    + "Device: " + device + nl
                    + "Warning: " + conditions);
                lines.Add((station.Length > 0 ? station + " / " : string.Empty) + device + ": " + conditions);
            }

            string message = string.Join(nl + nl, blocks);

            try
            {
                Logger.WriteLog(LogType.Info, "Vibration", "Sensor", "[Error/Alert] " + string.Join("; ", lines), string.Empty);
                // Yellow when the pop-up holds only the vibration warning, red when anything else is in it.
                if (rose.All(w => w.IsCaution))
                    _dialog.ShowCaution(message, "Vibration sensor warning");
                else
                    _dialog.ShowError(message, "Vibration sensor warning");
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Vibration", "Sensor", "The vibration warning pop-up failed: " + ex.Message, ex.ToString());
            }
        }

        private string Station()
        {
            try
            {
                return (_station != null ? _station() : null)?.Trim() ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private sealed class Watched
        {
            public Watched(string path, int index, string sensor, string condition, string namePath, string stationPath, bool isCaution)
            {
                Path = path;
                Index = index;
                Sensor = sensor;
                Condition = condition;
                NamePath = namePath;
                StationPath = stationPath;
                IsCaution = isCaution;
            }

            /// <summary>True for the vibration warning (yellow); false for the others (red).</summary>
            public bool IsCaution { get; }

            /// <summary>When a pop-up last showed this bit (UTC); the reminder is due <see cref="RepeatEvery"/> later.</summary>
            public DateTime LastShown { get; set; }

            /// <summary>Where the PLC keeps this sensor's device name, or null.</summary>
            public string NamePath { get; }

            /// <summary>Where the PLC keeps this sensor's station name, or null.</summary>
            public string StationPath { get; }

            public string Path { get; }

            public int Index { get; }

            public string Sensor { get; }

            public string Condition { get; }

            /// <summary>The last value seen; changed under the monitor's lock.</summary>
            public bool IsOn { get; set; }
        }
    }
}
