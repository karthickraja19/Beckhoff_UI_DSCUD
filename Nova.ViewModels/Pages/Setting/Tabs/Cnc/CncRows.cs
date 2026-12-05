using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>An entry of a drop-down: what it shows and what it stands for.</summary>
    public sealed class CncOption<T>
    {
        public CncOption(T value, string name)
        {
            Value = value;
            Name = name;
        }

        public T Value { get; }

        public string Name { get; }

        public override string ToString() => Name;
    }

    /// <summary>
    /// One axis of the selected channel on the CNC tab's Axes view: what the PLC reports
    /// (ST_AxisStatusData) and the inputs of its single-axis move (ST_PLCOpenAxisCmd).
    /// </summary>
    public sealed partial class CncAxisRow : ObservableObject
    {
        public CncAxisRow(int index, string name)
        {
            Index = index;
            Name = name;
        }

        public int Index { get; }

        public string Name { get; }

        public string Title => Name + " (" + Index + ")";

        [ObservableProperty] private double _actualPositionAcs;
        [ObservableProperty] private double _commandPositionAcs;
        [ObservableProperty] private double _targetPositionAcs;
        [ObservableProperty] private double _actualPositionPcs;
        [ObservableProperty] private double _commandPositionPcs;
        [ObservableProperty] private double _targetPositionPcs;
        [ObservableProperty] private double _distanceToGo;
        [ObservableProperty] private double _actualVelocity;
        [ObservableProperty] private double _commandVelocity;
        [ObservableProperty] private double _followingError;
        [ObservableProperty] private string _stateText = "-";
        [ObservableProperty] private bool _enabled;
        [ObservableProperty] private bool _homingDone;
        [ObservableProperty] private bool _referenceDone;
        [ObservableProperty] private bool _inPosition;
        [ObservableProperty] private bool _inPositionWindow;
        [ObservableProperty] private bool _moving;
        [ObservableProperty] private bool _error;
        [ObservableProperty] private double _positionOffset;
        [ObservableProperty] private string _absoluteStatus = "-";
        [ObservableProperty] private string _relativeStatus = "-";

        // ---- Move inputs (typed by the operator; text so a half-typed number is not lost)
        [ObservableProperty] private string _movePosition = "0";
        [ObservableProperty] private string _moveVelocity = "10";
        [ObservableProperty] private string _moveAcceleration = "100";
        [ObservableProperty] private string _moveDeceleration = "100";
        [ObservableProperty] private string _moveJerk = "0";

        /// <summary>The last move's answer, or why it was not sent.</summary>
        [ObservableProperty] private string _lastResult = string.Empty;

        [ObservableProperty] private bool _isBusy;

        public void Update(CncAxisStatus s)
        {
            ActualPositionAcs = s.ActualPositionAcs;
            CommandPositionAcs = s.CommandPositionAcs;
            TargetPositionAcs = s.TargetPositionAcs;
            ActualPositionPcs = s.ActualPositionPcs;
            CommandPositionPcs = s.CommandPositionPcs;
            TargetPositionPcs = s.TargetPositionPcs;
            DistanceToGo = s.DistanceToGoPcs;
            ActualVelocity = s.ActualVelocity;
            CommandVelocity = s.CommandVelocity;
            FollowingError = s.FollowingError;
            StateText = StateName(s.State);
            Enabled = s.Enabled;
            HomingDone = s.HomingDone;
            ReferenceDone = s.ReferenceDone;
            InPosition = s.InPosition;
            InPositionWindow = s.InPositionWindow;
            Moving = s.Moving;
            Error = s.Error;
            PositionOffset = s.PositionOffset;
            AbsoluteStatus = CommandText(s.Absolute);
            RelativeStatus = CommandText(s.Relative);
        }

        public void Clear()
        {
            StateText = "-";
            AbsoluteStatus = "-";
            RelativeStatus = "-";
            Enabled = HomingDone = ReferenceDone = InPosition = InPositionWindow = Moving = Error = false;
        }

        /// <summary>HLI axis state: 1 ready, 3 active, 5 hold, 7 error.</summary>
        public static string StateName(int state)
        {
            switch (state)
            {
                case 1: return "Ready";
                case 3: return "Active";
                case 5: return "Hold";
                case 7: return "Error";
                default: return state.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static string CommandText(CncCommandStatus s)
        {
            if (s == null)
                return "-";
            if (s.Error)
                return "Error " + s.ErrorId.ToString(CultureInfo.InvariantCulture);
            if (s.Aborted)
                return "Aborted";
            if (s.Done)
                return "Done";
            return "-";
        }
    }

    /// <summary>One chip of the CNC tab's Device Status card: grey off, green on, red on for an alarm.</summary>
    public sealed partial class CncStatusChip : ObservableObject
    {
        public CncStatusChip(string label, bool isAlarm = false)
        {
            Label = label;
            IsAlarm = isAlarm;
        }

        public string Label { get; }

        public bool IsAlarm { get; }

        [ObservableProperty] private bool _isActive;
    }

    /// <summary>One M-code of the selected channel: on (the CNC waits for its acknowledge) or not.</summary>
    public sealed partial class CncMCodeRow : ObservableObject
    {
        public CncMCodeRow(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public string Name => "M" + Number.ToString(CultureInfo.InvariantCulture);

        [ObservableProperty] private bool _isOn;
    }

    /// <summary>One VE variable of the selected channel: the CNC's value and the value to write.</summary>
    public sealed partial class CncVeRow : ObservableObject
    {
        public CncVeRow(int index)
        {
            Index = index;
        }

        public int Index { get; }

        [ObservableProperty] private double _value;

        [ObservableProperty] private string _newValue = string.Empty;
    }
}
