using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Manual
{
    /// <summary>A status lamp: on, off, or unknown (no value from the PLC).</summary>
    public partial class DeviceIndicator : ObservableObject
    {
        public DeviceIndicator(string label, string key, bool onIsBad, bool onIsCaution = false)
        {
            Label = label;
            Key = key;
            OnIsBad = onIsBad;
            OnIsCaution = onIsCaution;
        }

        public string Label { get; }

        public string Key { get; }

        /// <summary>True for a fault lamp (red when on), false for a good-state lamp (green when on).</summary>
        public bool OnIsBad { get; }

        /// <summary>True for a lamp that is yellow when on (the vibration warning): a caution, not a fault.</summary>
        public bool OnIsCaution { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsOn), nameof(IsKnown), nameof(IsGood), nameof(IsBad), nameof(IsCaution))]
        private bool? _state;

        public bool IsKnown => State.HasValue;

        public bool IsOn => State == true;

        public bool IsGood => State == true && !OnIsBad && !OnIsCaution;

        public bool IsBad => State == true && OnIsBad;

        public bool IsCaution => State == true && OnIsCaution;
    }

    /// <summary>One line of a notes card: a short title (or none) and what to know about it.</summary>
    public sealed class DeviceNote
    {
        public DeviceNote(string label, string text)
        {
            Label = label;
            Text = text;
        }

        /// <summary>The input the note is about; null for a note that applies to the whole card.</summary>
        public string Label { get; }

        public string Text { get; }
    }

    /// <summary>A value the device reports, shown read only.</summary>
    public partial class DeviceReading : ObservableObject
    {
        public DeviceReading(string label, string key, string unit, int decimals, bool isText)
        {
            Label = label;
            Key = key;
            Unit = unit ?? string.Empty;
            Decimals = decimals;
            IsText = isText;
        }

        public string Label { get; }

        public string Key { get; }

        public string Unit { get; }

        public int Decimals { get; }

        public bool IsText { get; }

        /// <summary>A flag that must be TRUE for the value to be shown (the PLC keeps the last good one otherwise), or null.</summary>
        public string ShownWhileKey { get; set; }

        /// <summary>"-" until the PLC reports it.</summary>
        [ObservableProperty]
        private string _value = "-";
    }

    public sealed class DeviceReadingGroup
    {
        public DeviceReadingGroup(string title, IEnumerable<DeviceReading> items, bool isLeft = false)
        {
            Title = title;
            Items = items.ToList();
            IsLeft = isLeft;
        }

        /// <summary>True for a card in the left column (under the buttons), false for the right column.</summary>
        public bool IsLeft { get; }

        public string Title { get; }

        public IReadOnlyList<DeviceReading> Items { get; }
    }

    /// <summary>A value the operator enters and the PLC receives.</summary>
    public partial class DeviceSetting : ObservableObject
    {
        public DeviceSetting(string label, string key, string unit, double min, double max, int decimals,
            string readBackKey = null, string visibleWhenKey = null, bool visibleWhenValue = true)
        {
            Label = label;
            Key = key;
            Unit = unit ?? string.Empty;
            Min = min;
            Max = max;
            Decimals = decimals;
            ReadBackKey = string.IsNullOrEmpty(readBackKey) ? key : readBackKey;
            VisibleWhenKey = visibleWhenKey;
            VisibleWhenValue = visibleWhenValue;
        }

        public string Label { get; }

        public string Key { get; }

        public string Unit { get; }

        public double Min { get; }

        public double Max { get; }

        public int Decimals { get; }

        /// <summary>The key the value in use is read from (often the same one).</summary>
        public string ReadBackKey { get; }

        /// <summary>A flag that decides whether this setting applies (e.g. dual fluid), or null when it always does.</summary>
        public string VisibleWhenKey { get; }

        public bool VisibleWhenValue { get; }

        public string Range => Min.ToString("0.###", CultureInfo.InvariantCulture) + " to " + Max.ToString("0.###", CultureInfo.InvariantCulture)
                               + (Unit.Length > 0 ? " " + Unit : string.Empty);

        /// <summary>The hint shown in the entry box while it is empty ("Enter 0 to 1000"); blank shows none.</summary>
        public string Placeholder { get; set; } = string.Empty;

        /// <summary>True when the entry box stays empty (showing the placeholder) instead of starting from the value in use.</summary>
        public bool StartsEmpty { get; set; }

        /// <summary>What to know about this input (typical values, what the PLC does with it); shown in the card's notes. Blank shows none.</summary>
        public string Note { get; set; } = string.Empty;

        /// <summary>What the operator typed.</summary>
        [ObservableProperty]
        private string _text = string.Empty;

        /// <summary>The value in use, as the PLC reports it.</summary>
        [ObservableProperty]
        private string _current = "-";

        [ObservableProperty]
        private bool _isVisible = true;

        [ObservableProperty]
        private string _error;

        public bool TryParse(out double value)
        {
            return double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        /// <summary>The line under the label: what may be entered (the allowed range, unless a setting says more).</summary>
        public virtual string Caption => Range;

        /// <summary>Every PLC key the input reads or writes; each one must be in the symbol map, or the input is not offered.</summary>
        public virtual IEnumerable<string> Keys
        {
            get { yield return Key; }
        }

        /// <summary>Adds what is written to the PLC for the value the operator entered (in the HMI's units).</summary>
        public virtual void AddValues(IDictionary<string, double> values, double entered)
        {
            values[Key] = Math.Round(entered, Decimals);
        }

        /// <summary>A problem with the value that depends on other inputs (after the range check passed), or null when it is fine.</summary>
        public virtual string Validate(double entered)
        {
            return null;
        }

        /// <summary>The value in use as text, from what the PLC holds; "-" when it is not known.</summary>
        public virtual string ReadCurrent(Func<string, double?> numberOf)
        {
            double? value = numberOf(ReadBackKey);
            return value.HasValue ? FormatNumber(value.Value) : "-";
        }

        protected string FormatNumber(double value)
        {
            return value.ToString("F" + Math.Max(0, Decimals), CultureInfo.InvariantCulture) + (Unit.Length > 0 ? " " + Unit : string.Empty);
        }
    }

    /// <summary>
    /// The nominal value input of the weighing scale: it sets a minimum and a maximum in the PLC,
    /// the nominal value minus and plus the tolerance typed in the <see cref="ToleranceSetting"/>
    /// beside it. A reading inside that band, ends included, passes; outside it fails (the PLC
    /// judges it against the two limits). The value in use is read back from the two limits.
    /// </summary>
    public sealed class NominalSetting : DeviceSetting
    {
        private readonly string _minKey;
        private readonly string _maxKey;
        private readonly DeviceSetting _tolerance;

        public NominalSetting(string label, string minKey, string maxKey, string unit, double min, double max, int decimals,
            DeviceSetting tolerance)
            : base(label, minKey, unit, min, max, decimals)
        {
            _minKey = minKey;
            _maxKey = maxKey;
            _tolerance = tolerance;
        }

        public override IEnumerable<string> Keys
        {
            get
            {
                yield return _minKey;
                yield return _maxKey;
            }
        }

        /// <summary>The nominal value minus and plus the tolerance must stay inside what the PLC takes for a limit.</summary>
        public override string Validate(double entered)
        {
            double tolerance;
            if (!_tolerance.TryParse(out tolerance))
                return null;   // the tolerance box reports its own error

            if (entered - tolerance < Min)
                return "The nominal value minus the tolerance would be below " + FormatNumber(Min) + ".";
            if (entered + tolerance > Max)
                return "The nominal value plus the tolerance would be above " + FormatNumber(Max) + ".";

            return null;
        }

        public override void AddValues(IDictionary<string, double> values, double entered)
        {
            double tolerance;
            if (!_tolerance.TryParse(out tolerance))
                tolerance = 0;

            values[_minKey] = Math.Round(entered - tolerance, Decimals);
            values[_maxKey] = Math.Round(entered + tolerance, Decimals);
        }

        public override string ReadCurrent(Func<string, double?> numberOf)
        {
            double? min = numberOf(_minKey);
            double? max = numberOf(_maxKey);
            if (!min.HasValue || !max.HasValue)
                return "-";

            return FormatNumber((min.Value + max.Value) / 2) + " (" + FormatNumber(min.Value) + " to " + FormatNumber(max.Value) + ")";
        }
    }

    /// <summary>
    /// The tolerance input beside <see cref="NominalSetting"/>: the plus-minus value around the
    /// nominal value. It has no PLC value of its own; the nominal value writes the two limits
    /// from it. The value in use is half the gap between the PLC's two limits.
    /// </summary>
    public sealed class ToleranceSetting : DeviceSetting
    {
        private readonly string _minKey;
        private readonly string _maxKey;

        public ToleranceSetting(string label, string minKey, string maxKey, string unit, double min, double max, int decimals)
            : base(label, minKey, unit, min, max, decimals)
        {
            _minKey = minKey;
            _maxKey = maxKey;
        }

        public override string Caption => Range + ", plus and minus around the nominal value";

        public override IEnumerable<string> Keys
        {
            get
            {
                yield return _minKey;
                yield return _maxKey;
            }
        }

        public override void AddValues(IDictionary<string, double> values, double entered)
        {
            // Nothing of its own: the nominal value writes both limits, using this value.
        }

        public override string ReadCurrent(Func<string, double?> numberOf)
        {
            double? min = numberOf(_minKey);
            double? max = numberOf(_maxKey);
            return min.HasValue && max.HasValue ? FormatNumber((max.Value - min.Value) / 2) : "-";
        }
    }

    /// <summary>A maximum that must be above the minimum entered beside it.</summary>
    public sealed class UpperLimitSetting : DeviceSetting
    {
        private readonly DeviceSetting _lower;

        public UpperLimitSetting(string label, string key, string unit, double min, double max, int decimals, DeviceSetting lower)
            : base(label, key, unit, min, max, decimals)
        {
            _lower = lower;
        }

        public override string Validate(double entered)
        {
            double lower;
            if (!_lower.TryParse(out lower))
                return null;   // the minimum box reports its own error

            return Math.Round(entered, Decimals) > Math.Round(lower, _lower.Decimals) ? null : "Must be above the minimum.";
        }
    }

    /// <summary>Settings written together, optionally followed by a command that sends them on to the device.</summary>
    public sealed class DeviceSettingGroup
    {
        public DeviceSettingGroup(string title, string applyLabel, string applyKey, IEnumerable<DeviceSetting> items)
        {
            Title = title;
            ApplyLabel = applyLabel;
            ApplyKey = applyKey;
            Items = items.ToList();
        }

        public string Title { get; }

        public string ApplyLabel { get; }

        /// <summary>A command pressed after the values are written (the dispenser's Save), or null.</summary>
        public string ApplyKey { get; }

        public IReadOnlyList<DeviceSetting> Items { get; }

        public IRelayCommand ApplyCommand { get; internal set; }

        /// <summary>True when the card has a Reset button that sets its values in the PLC to 0.</summary>
        public bool CanClear { get; internal set; }

        /// <summary>Writes 0 to every value of the card in the PLC and empties the entry boxes.</summary>
        public IRelayCommand ClearCommand { get; internal set; }

        /// <summary>The notes shown in a card of their own to the right of this one: the card's general notes, then one per input.</summary>
        public List<DeviceNote> Notes { get; } = new List<DeviceNote>();

        public bool HasNotes => Notes.Count > 0;
    }

    /// <summary>A button: a one-shot command the PLC acts on.</summary>
    public sealed class DeviceCommand
    {
        public DeviceCommand(string label, string key, string icon, bool isPrimary = false)
        {
            Label = label;
            Key = key;
            Icon = icon;
            IsPrimary = isPrimary;
        }

        public string Label { get; }

        public string Key { get; }

        /// <summary>A Lucide icon kind.</summary>
        public string Icon { get; }

        public bool IsPrimary { get; }

        public IRelayCommand Command { get; internal set; }
    }

    /// <summary>A switch the HMI holds on or off (continuous reading, monitoring).</summary>
    public partial class DeviceSwitch : ObservableObject
    {
        public DeviceSwitch(string label, string key, string description)
        {
            Label = label;
            Key = key;
            Description = description;
        }

        public string Label { get; }

        public string Key { get; }

        public string Description { get; }

        /// <summary>What the PLC reports the switch as; null until it does.</summary>
        [ObservableProperty]
        private bool? _isOn;

        public IRelayCommand ToggleCommand { get; internal set; }
    }

    /// <summary>
    /// The Manual tab of one kind of third-party device the PLC drives (dispenser, weighing
    /// scale, vibration sensor). The device kind's page says which values it shows, which
    /// settings it takes and which buttons it has, by logical key; <see cref="IPlcDeviceService"/>
    /// maps each key to the PLC. Everything shown is what the PLC reports - nothing is
    /// assumed after a button press.
    /// </summary>
    public abstract partial class PlcDevicePanelViewModel : ObservableObject, IActivatableTab
    {
        private readonly IPlcDeviceService _service;
        private readonly IDialogService _dialog;
        private readonly SynchronizationContext _ui;
        private IDisposable _following;
        private bool _isActive;
        private bool _isSending;
        private readonly List<AlarmCondition> _alarmConditions = new List<AlarmCondition>();

        private sealed class AlarmCondition
        {
            public AlarmCondition(string key, string text, bool isCaution)
            {
                Key = key;
                Text = text;
                IsCaution = isCaution;
            }

            public string Key { get; }

            public string Text { get; }

            public bool IsCaution { get; }
        }

        protected PlcDevicePanelViewModel(IPlcDeviceService service, IDialogService dialog)
        {
            _service = service;
            _dialog = dialog;
            _ui = SynchronizationContext.Current;
            Devices = service != null ? service.Devices : new string[0];
            _selectedDeviceIndex = Devices.Count > 0 ? 0 : -1;

            if (_service != null)
                _service.Changed += (sender, e) => OnUi(Refresh);
        }

        /// <summary>The caption above the device selector, e.g. "Select dispenser".</summary>
        public abstract string SelectorCaption { get; }

        /// <summary>What the PLC must hold for the HMI's buttons to be taken, for the notice.</summary>
        protected virtual string AutoModeNotice =>
            "The PLC's sequence controls this device (auto). Manual buttons and settings are taken only in manual.";

        public IReadOnlyList<string> Devices { get; }

        [ObservableProperty]
        private int _selectedDeviceIndex;

        partial void OnSelectedDeviceIndexChanged(int value)
        {
            if (_isActive)
            {
                _following?.Dispose();
                _following = _service?.Follow(value);
            }

            LoadSettingTexts();
            Refresh();
        }

        public bool IsAvailable => _service != null && _service.IsAvailable;

        public string UnavailableText => _service == null
            ? "This device is not part of this build."
            : _service.UnavailableReason;

        public ObservableCollection<DeviceIndicator> Indicators { get; } = new ObservableCollection<DeviceIndicator>();

        public ObservableCollection<DeviceReadingGroup> ReadingGroups { get; } = new ObservableCollection<DeviceReadingGroup>();

        /// <summary>The reading cards of the left column and of the right column (all of them are in <see cref="ReadingGroups"/>).</summary>
        public ObservableCollection<DeviceReadingGroup> LeftReadingGroups { get; } = new ObservableCollection<DeviceReadingGroup>();

        public ObservableCollection<DeviceReadingGroup> RightReadingGroups { get; } = new ObservableCollection<DeviceReadingGroup>();

        public ObservableCollection<DeviceSettingGroup> SettingGroups { get; } = new ObservableCollection<DeviceSettingGroup>();

        /// <summary>The settings cards without notes: in the left column, under the buttons.</summary>
        public ObservableCollection<DeviceSettingGroup> PlainSettingGroups { get; } = new ObservableCollection<DeviceSettingGroup>();

        /// <summary>The settings cards with notes: in a row of their own, with the notes card to their right.</summary>
        public ObservableCollection<DeviceSettingGroup> NotedSettingGroups { get; } = new ObservableCollection<DeviceSettingGroup>();

        public ObservableCollection<DeviceCommand> Commands { get; } = new ObservableCollection<DeviceCommand>();

        public ObservableCollection<DeviceSwitch> Switches { get; } = new ObservableCollection<DeviceSwitch>();

        /// <summary>The key of the link-OK flag; its state is the header chip.</summary>
        protected string ConnectedKey { get; set; }

        /// <summary>The key of the PLC's auto flag: TRUE means the sequence owns the device.</summary>
        protected string AutoModeKey { get; set; }

        /// <summary>The key of the flag that shows the red warning banner while it is TRUE.</summary>
        protected string AlarmActiveKey { get; set; }

        /// <summary>First words of the banner, for a device whose PLC block has no alarm text (e.g. "Communication error").</summary>
        protected string AlarmTitle { get; set; }

        protected string AlarmCodeKey { get; set; }

        protected string AlarmTextKey { get; set; }

        /// <summary>A second alarm text (the weighing scale has an operation and a detail text).</summary>
        protected string AlarmDetailKey { get; set; }

        /// <summary>
        /// TRUE for a set time after a command that must not be interrupted was sent (the
        /// scale's calibration): no button or setting is taken until it runs out.
        /// </summary>
        [ObservableProperty]
        private bool _isLocked;

        /// <summary>The notice shown while <see cref="IsLocked"/>, with the seconds left.</summary>
        [ObservableProperty]
        private string _lockNotice = string.Empty;

        private int _lockVersion;

        /// <summary>Locks every button and setting for <paramref name="seconds"/>, counting down on the notice.</summary>
        private async Task LockForAsync(string what, int seconds)
        {
            int version = ++_lockVersion;
            IsLocked = true;
            UpdateCommands();
            for (int left = seconds; left > 0; left--)
            {
                LockNotice = what + " running: the buttons are locked for " + left + " s.";
                await Task.Delay(1000);
                if (version != _lockVersion)
                    return;
            }

            IsLocked = false;
            LockNotice = string.Empty;
            UpdateCommands();
        }

        [ObservableProperty]
        private string _linkText = string.Empty;

        [ObservableProperty]
        private bool _isConnected;

        [ObservableProperty]
        private bool _isAutoMode;

        public string AutoModeText => AutoModeNotice;

        [ObservableProperty]
        private bool _hasAlarm;

        /// <summary>The banner is yellow (a caution) instead of red: every line in it is a caution.</summary>
        [ObservableProperty]
        private bool _isAlarmCaution;

        [ObservableProperty]
        private string _alarmText = string.Empty;

        /// <summary>The last action's result, for the line under the buttons.</summary>
        [ObservableProperty]
        private string _actionText = string.Empty;

        [ObservableProperty]
        private bool _actionFailed;

        /// <summary>Buttons and settings are taken: the PLC is live, the device is in manual, nothing is being sent.</summary>
        public bool CanOperate => IsAvailable && _service.IsLive && !IsAutoMode && !IsLocked && !_isSending && SelectedDeviceIndex >= 0;

        // ==================================================================
        // Building the page (subclasses)
        // ==================================================================

        /// <param name="onIsCaution">A lamp that turns yellow, not red, when on (the vibration warning).</param>
        protected void AddIndicator(string label, string key, bool onIsBad = false, bool onIsCaution = false)
        {
            if (_service != null && _service.Has(key))
                Indicators.Add(new DeviceIndicator(label, key, onIsBad, onIsCaution));
        }

        /// <summary>
        /// A flag that puts its text in the banner while it is TRUE, next to the banner's own alarm.
        /// The banner is red, and yellow only when every line in it is a caution.
        /// </summary>
        protected void AddAlarmCondition(string key, string text, bool isCaution = false)
        {
            if (_service != null && _service.Has(key))
                _alarmConditions.Add(new AlarmCondition(key, text, isCaution));
        }

        protected void AddReadings(string title, params DeviceReading[] readings)
        {
            AddReadings(title, false, readings);
        }

        /// <param name="left">Puts the card in the left column, under the buttons, instead of the right column (shorter page, less scrolling).</param>
        protected void AddReadings(string title, bool left, params DeviceReading[] readings)
        {
            List<DeviceReading> mapped = readings.Where(r => _service != null && _service.Has(r.Key)).ToList();
            if (mapped.Count == 0)
                return;

            var group = new DeviceReadingGroup(title, mapped, left);
            ReadingGroups.Add(group);
            (left ? LeftReadingGroups : RightReadingGroups).Add(group);
        }

        protected static DeviceReading Number(string label, string key, string unit = "", int decimals = 2)
        {
            return new DeviceReading(label, key, unit, decimals, false);
        }

        /// <summary>A number shown only while <paramref name="shownWhileKey"/> is TRUE; "-" otherwise, never an old value.</summary>
        protected static DeviceReading NumberWhile(string shownWhileKey, string label, string key, string unit = "", int decimals = 2)
        {
            return new DeviceReading(label, key, unit, decimals, false) { ShownWhileKey = shownWhileKey };
        }

        protected static DeviceReading Text(string label, string key)
        {
            return new DeviceReading(label, key, string.Empty, 0, true);
        }

        /// <summary>A setting whose entry box shows a hint while it is empty: <paramref name="placeholder"/>, else the allowed range.</summary>
        protected static DeviceSetting Limit(string label, string key, string unit, double min, double max, int decimals,
            string placeholder = null, string note = null)
        {
            var setting = new DeviceSetting(label, key, unit, min, max, decimals);
            setting.Placeholder = string.IsNullOrEmpty(placeholder) ? "Enter " + setting.Range : placeholder;
            setting.StartsEmpty = true;
            setting.Note = note ?? string.Empty;
            return setting;
        }

        /// <summary>A note about a whole settings card, shown first in the card's notes (not tied to one input).</summary>
        protected void AddGroupNote(string groupTitle, string text, string label = null)
        {
            DeviceSettingGroup group = SettingGroups.FirstOrDefault(g => g.Title == groupTitle);
            if (group != null)
                group.Notes.Add(new DeviceNote(label, text));
        }

        protected void AddSettings(string title, string applyLabel, string applyKey, params DeviceSetting[] settings)
        {
            AddSettings(title, applyLabel, applyKey, false, settings);
        }

        /// <param name="canClear">Adds a Reset button that writes 0 to every value of the card in the PLC.</param>
        protected void AddSettings(string title, string applyLabel, string applyKey, bool canClear, params DeviceSetting[] settings)
        {
            List<DeviceSetting> mapped = settings.Where(s => _service != null && s.Keys.All(_service.Has)).ToList();
            if (mapped.Count == 0)
                return;

            var group = new DeviceSettingGroup(title, applyLabel,
                applyKey != null && _service.Has(applyKey) ? applyKey : null, mapped);
            group.ApplyCommand = new AsyncRelayCommand(() => ApplyAsync(group), () => CanOperate);
            group.CanClear = canClear;
            group.ClearCommand = new AsyncRelayCommand(() => ClearGroupAsync(group), () => CanOperate);
            SettingGroups.Add(group);
        }

        /// <param name="confirm">A question asked before the command is sent (e.g. "Is the pan empty?"), or null to send at once.</param>
        /// <param name="lockSeconds">When above 0, every button and setting is locked for this long once the command was sent.</param>
        /// <param name="requiredKey">A flag that must be TRUE when the button is pressed, or null: the PLC would drop the command otherwise.</param>
        /// <param name="requiredText">Why the command is not sent while that flag is not TRUE.</param>
        protected void AddCommand(string label, string key, string icon, bool isPrimary = false, string confirm = null,
            int lockSeconds = 0, string requiredKey = null, string requiredText = null)
        {
            if (_service == null || !_service.Has(key))
                return;

            var command = new DeviceCommand(label, key, icon, isPrimary);
            command.Command = new AsyncRelayCommand(async () =>
                {
                    if (!IsRequirementMet(label, requiredKey, requiredText))
                        return;

                    if (confirm != null && _dialog != null && SelectedDeviceIndex >= 0
                        && !_dialog.Confirm(confirm, label))
                    {
                        return;
                    }

                    // It may have changed while the question was open.
                    if (!IsRequirementMet(label, requiredKey, requiredText))
                        return;

                    bool sent = await SendAsync(label, service => service.PulseAsync(SelectedDeviceIndex, key));
                    if (sent && lockSeconds > 0)
                        await LockForAsync(label, lockSeconds);
                },
                () => CanOperate);
            Commands.Add(command);
        }

        private bool IsRequirementMet(string label, string requiredKey, string requiredText)
        {
            bool met;
            if (requiredKey == null || (_service.TryGetFlag(SelectedDeviceIndex, requiredKey, out met) && met))
                return true;

            SetAction(label + " was not sent: " + requiredText + ".", true);
            return false;
        }

        /// <summary>
        /// A button that opens a pop-up: first what is wrong now (the banner's text, with the error
        /// number), then <paramref name="reference"/>, a fixed list the tab gives (every error number
        /// and what it means). It sends nothing to the PLC, so it works while the PLC is not connected.
        /// </summary>
        protected void AddDetailsButton(string label, string icon, string title, string reference)
        {
            var command = new DeviceCommand(label, "details:" + label, icon);
            command.Command = new RelayCommand(() => ShowDetails(title, reference));
            Commands.Add(command);
        }

        private void ShowDetails(string title, string reference)
        {
            if (_dialog == null)
                return;

            string nl = Environment.NewLine;
            string now = !IsAvailable || !_service.IsLive
                ? "The PLC is not connected, so the current error is not known."
                : HasAlarm ? AlarmText : "No error at the moment.";

            string message = "Current error" + nl + now + nl + nl + reference;
            if (HasAlarm)
                _dialog.ShowError(message, title);
            else
                _dialog.ShowInfo(message, title);
        }

        protected void AddSwitch(string label, string key, string description)
        {
            if (_service == null || !_service.Has(key))
                return;

            var toggle = new DeviceSwitch(label, key, description);
            toggle.ToggleCommand = new AsyncRelayCommand(() =>
            {
                bool on = toggle.IsOn != true;
                return SendAsync(label + (on ? " on" : " off"), service => service.SetFlagAsync(SelectedDeviceIndex, key, on));
            }, () => CanOperate);
            Switches.Add(toggle);
        }

        /// <summary>Call at the end of the subclass constructor, once the page is built.</summary>
        protected void Complete()
        {
            // A card with notes gets a notes card to its right, in a row of its own; one per input,
            // after the card's general notes.
            foreach (DeviceSettingGroup group in SettingGroups)
            {
                foreach (DeviceSetting setting in group.Items.Where(s => !string.IsNullOrWhiteSpace(s.Note)))
                    group.Notes.Add(new DeviceNote(setting.Label, setting.Note));

                (group.HasNotes ? NotedSettingGroups : PlainSettingGroups).Add(group);
            }

            LoadSettingTexts();
            Refresh();
        }

        // ==================================================================
        // Sending
        // ==================================================================

        /// <returns>True when it was sent.</returns>
        private async Task<bool> SendAsync(string what, Func<IPlcDeviceService, Task> send)
        {
            if (!CanOperate)
                return false;

            _isSending = true;
            UpdateCommands();
            try
            {
                await send(_service);
                SetAction(what + " sent to " + Devices[SelectedDeviceIndex] + ".", false);
                return true;
            }
            catch (Exception ex)
            {
                SetAction(what + " could not be sent: " + ex.Message, true);
                return false;
            }
            finally
            {
                _isSending = false;
                UpdateCommands();
            }
        }

        private async Task ApplyAsync(DeviceSettingGroup group)
        {
            var values = new Dictionary<string, double>();
            bool valid = true;
            foreach (DeviceSetting setting in group.Items.Where(s => s.IsVisible))
            {
                double value;
                if (!setting.TryParse(out value))
                {
                    setting.Error = "Enter a number.";
                    valid = false;
                }
                else if (value < setting.Min || value > setting.Max)
                {
                    setting.Error = "Allowed: " + setting.Range + ".";
                    valid = false;
                }
                else
                {
                    string problem = setting.Validate(value);
                    setting.Error = problem;
                    if (problem != null)
                        valid = false;
                    else
                        setting.AddValues(values, value);
                }
            }

            if (!valid)
            {
                SetAction(group.Title + ": correct the marked values first.", true);
                return;
            }

            if (_dialog != null && !_dialog.Confirm("Send these " + group.Title.ToLowerInvariant() + " to "
                    + Devices[SelectedDeviceIndex] + "?", group.Title))
            {
                return;
            }

            string applyKey = group.ApplyKey;
            await SendAsync(group.Title, async service =>
            {
                await service.WriteAsync(SelectedDeviceIndex, values);
                if (applyKey != null)
                    await service.PulseAsync(SelectedDeviceIndex, applyKey);
            });
        }

        /// <summary>
        /// Sets every value of the card to 0 in the PLC (written and read back like any other
        /// write) and empties the entry boxes and their error marks.
        /// </summary>
        private async Task ClearGroupAsync(DeviceSettingGroup group)
        {
            if (!CanOperate || !group.CanClear)
                return;

            foreach (DeviceSetting setting in group.Items)
            {
                setting.Text = string.Empty;
                setting.Error = null;
            }

            var zeros = new Dictionary<string, double>();
            foreach (DeviceSetting setting in group.Items)
            {
                foreach (string key in setting.Keys)
                    zeros[key] = 0;
            }

            await SendAsync("Reset " + group.Title.ToLowerInvariant(), service => service.WriteAsync(SelectedDeviceIndex, zeros));
        }

        private void SetAction(string text, bool failed)
        {
            ActionText = text;
            ActionFailed = failed;
        }

        // ==================================================================
        // Showing what the PLC reports
        // ==================================================================

        private void Refresh()
        {
            int device = SelectedDeviceIndex;
            bool live = IsAvailable && _service.IsLive && device >= 0;

            bool flag;
            IsConnected = live && ConnectedKey != null && _service.TryGetFlag(device, ConnectedKey, out flag) && flag;
            LinkText = !IsAvailable
                ? UnavailableText
                : !_service.IsLive
                    ? "PLC: " + _service.NotLiveReason
                    : ConnectedKey == null || !_service.Has(ConnectedKey)
                        ? "Link state not reported"
                        : IsConnected ? "Device answers" : "Device does not answer";

            IsAutoMode = live && AutoModeKey != null && _service.TryGetFlag(device, AutoModeKey, out flag) && flag;
            OnPropertyChanged(nameof(AutoModeText));
            foreach (DeviceIndicator indicator in Indicators)
                indicator.State = live && _service.TryGetFlag(device, indicator.Key, out flag) ? flag : (bool?)null;

            foreach (DeviceReading reading in ReadingGroups.SelectMany(g => g.Items))
                reading.Value = live && (reading.ShownWhileKey == null || (_service.TryGetFlag(device, reading.ShownWhileKey, out flag) && flag))
                    ? Format(device, reading.Key, reading.IsText, reading.Decimals, reading.Unit)
                    : "-";

            foreach (DeviceSetting setting in SettingGroups.SelectMany(g => g.Items))
            {
                setting.Current = live
                    ? setting.ReadCurrent(key => { double number; return _service.TryGetNumber(device, key, out number) ? number : (double?)null; })
                    : "-";
                setting.IsVisible = setting.VisibleWhenKey == null
                    || !live
                    || !_service.TryGetFlag(device, setting.VisibleWhenKey, out flag)
                    || flag == setting.VisibleWhenValue;
            }

            foreach (DeviceSwitch toggle in Switches)
                toggle.IsOn = live && _service.TryGetFlag(device, toggle.Key, out flag) ? flag : (bool?)null;

            // The banner: the device's own alarm (red), then every extra condition that is TRUE.
            // It is yellow only when nothing in it is red.
            bool alarm = live && AlarmActiveKey != null && _service.TryGetFlag(device, AlarmActiveKey, out flag) && flag;
            var active = new List<AlarmCondition>();
            if (live)
            {
                foreach (AlarmCondition condition in _alarmConditions)
                {
                    if (_service.TryGetFlag(device, condition.Key, out flag) && flag)
                        active.Add(condition);
                }
            }

            var lines = new List<string>();
            if (alarm)
                lines.Add(AlarmDescription(device));
            lines.AddRange(active.Select(c => c.Text));

            HasAlarm = lines.Count > 0;
            IsAlarmCaution = !alarm && active.Count > 0 && active.All(c => c.IsCaution);
            AlarmText = string.Join(Environment.NewLine, lines);

            UpdateCommands();
        }

        private string AlarmDescription(int device)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(AlarmTitle))
                parts.Add(AlarmTitle);

            double code;
            if (AlarmCodeKey != null && _service.TryGetNumber(device, AlarmCodeKey, out code) && code != 0)
                parts.Add("Code " + code.ToString("0", CultureInfo.InvariantCulture));

            string text;
            if (AlarmTextKey != null && _service.TryGetText(device, AlarmTextKey, out text) && !string.IsNullOrWhiteSpace(text))
                parts.Add(text);
            if (AlarmDetailKey != null && _service.TryGetText(device, AlarmDetailKey, out text) && !string.IsNullOrWhiteSpace(text))
                parts.Add(text);

            return parts.Count > 0 ? string.Join(" - ", parts) : "Alarm active (no text from the PLC).";
        }

        private string Format(int device, string key, bool isText, int decimals, string unit)
        {
            if (isText)
            {
                string text;
                return _service.TryGetText(device, key, out text) && !string.IsNullOrWhiteSpace(text) ? text : "-";
            }

            double value;
            if (!_service.TryGetNumber(device, key, out value))
                return "-";

            string number = value.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture);
            return unit.Length > 0 ? number + " " + unit : number;
        }

        /// <summary>The entry boxes start from the values in use, so an edit starts from what the device has.</summary>
        private void LoadSettingTexts()
        {
            int device = SelectedDeviceIndex;
            foreach (DeviceSetting setting in SettingGroups.SelectMany(g => g.Items))
            {
                double value;
                setting.Error = null;
                if (setting.StartsEmpty)
                {
                    setting.Text = string.Empty;
                    continue;
                }

                setting.Text = IsAvailable && device >= 0 && _service.TryGetNumber(device, setting.ReadBackKey, out value)
                    ? value.ToString("F" + Math.Max(0, setting.Decimals), CultureInfo.InvariantCulture)
                    : string.Empty;
            }
        }

        private void UpdateCommands()
        {
            OnPropertyChanged(nameof(CanOperate));
            foreach (DeviceCommand command in Commands)
                command.Command.NotifyCanExecuteChanged();
            foreach (DeviceSwitch toggle in Switches)
                toggle.ToggleCommand.NotifyCanExecuteChanged();
            foreach (DeviceSettingGroup group in SettingGroups)
            {
                group.ApplyCommand.NotifyCanExecuteChanged();
                group.ClearCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>The tab came on screen: the device's values are followed.</summary>
        public void Activate()
        {
            if (_isActive)
                return;

            _isActive = true;
            _following = _service?.Follow(SelectedDeviceIndex);

            // The first values arrive with the subscription; fill the entry boxes from them.
            Task.Delay(600).ContinueWith(_ => OnUi(() =>
            {
                if (SettingGroups.SelectMany(g => g.Items).All(s => string.IsNullOrEmpty(s.Text)))
                    LoadSettingTexts();
            }));
            Refresh();
        }

        /// <summary>The tab left the screen: nothing is followed.</summary>
        public void Deactivate()
        {
            if (!_isActive)
                return;

            _isActive = false;
            _following?.Dispose();
            _following = null;        }

        private void OnUi(Action action)
        {
            if (_ui != null)
                _ui.Post(_ => action(), null);
            else
                action();
        }
    }
}
