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

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The Setting page's CNC tab, channel part, for the selected channel: the mode drop-down,
    /// the axes enable switch, feed override, program path, jog with its type, M-code
    /// acknowledges, VE variables, single-axis moves and the reference commands; of the
    /// channel's status the screen shows Ready and Error (and the axes' own status).
    /// </summary>
    /// <remarks>
    /// The drop-down always shows the mode the PLC reports; choosing another asks the PLC for it.
    /// The status is followed only while the tab is on screen (<see cref="Activate"/>).
    /// </remarks>
    public sealed partial class CncChannelViewModel : ObservableObject
    {
        private static readonly TimeSpan ModeTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan MoveTimeout = TimeSpan.FromSeconds(60);

        private readonly ICncChannelService _service;
        private readonly IDialogService _dialog;
        private readonly SynchronizationContext _ui = SynchronizationContext.Current;
        private IDisposable _following;
        private int _updateQueued;
        private bool _showingPlcMode;
        private bool _jogging;

        public CncChannelViewModel(ICncChannelService service, IDialogService dialog)
        {
            _service = service;
            _dialog = dialog;

            Modes = new[]
            {
                new CncOption<CncMode>(CncMode.Auto, "Auto"),
                new CncOption<CncMode>(CncMode.Mdi, "MDI"),
                new CncOption<CncMode>(CncMode.Jog, "Jog"),
                new CncOption<CncMode>(CncMode.Reference, "Reference"),
            };
            JogTypes = new[]
            {
                new CncOption<CncJogType>(CncJogType.Rapid, "Rapid"),
                new CncOption<CncJogType>(CncJogType.UserSpeed, "User speed"),
                new CncOption<CncJogType>(CncJogType.Inching, "Inching"),
            };
            InchingSteps = new[]
            {
                new CncOption<uint>(1, "0.001 mm"),
                new CncOption<uint>(10, "0.01 mm"),
                new CncOption<uint>(100, "0.1 mm"),
                new CncOption<uint>(1000, "1 mm"),
            };
            _selectedJogType = JogTypes[1];
            _selectedInchingStep = InchingSteps[1];

            if (_service != null)
            {
                foreach (KeyValuePair<int, string> axis in _service.AxisNames)
                    Axes.Add(new CncAxisRow(axis.Key, axis.Value));
                for (int m = _service.MCodeFirst; m <= _service.MCodeLast; m++)
                    MCodes.Add(new CncMCodeRow(m));
                for (int v = _service.VeFirst; v <= _service.VeLast; v++)
                    VeVariables.Add(new CncVeRow(v));
                _selectedJogAxis = Axes.FirstOrDefault();
                _service.StatusChanged += OnStatusChanged;
            }
        }

        public bool IsAvailable => _service != null && _service.IsAvailable;

        public string UnavailableReason => _service == null ? "There is no CNC channel service." : _service.UnavailableReason;

        /// <summary>The HMI channel shown (1 or 2); 0 = none.</summary>
        public int Channel { get; private set; }

        // ==================================================================
        // Status
        // ==================================================================

        /// <summary>The last status the PLC pushed; null while there is none.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasStatus), nameof(StatusText), nameof(ActiveModeText))]
        private CncChannelStatus _status;

        public bool HasStatus => Status != null;

        public string StatusText
        {
            get
            {
                if (!IsAvailable)
                    return UnavailableReason;
                if (Status == null)
                    return "No status from the PLC (not connected, not in Run, or the channel's status is not subscribed - see the error log).";
                if (Status.ErrorState) return "Error";
                if (Status.Resetting) return "Resetting";
                if (Status.CycleRunning) return "Running";
                if (Status.CycleHold) return "Hold";
                if (Status.Ready) return "Ready";
                return "Not ready";
            }
        }

        public string ActiveModeText => Status == null ? "-" : ModeName(Status.ActiveMode);

        public IReadOnlyList<CncOption<CncMode>> Modes { get; }

        /// <summary>The drop-down: shows the PLC's mode; set by the operator, it asks the PLC for that mode.</summary>
        [ObservableProperty]
        private CncOption<CncMode> _selectedMode;

        partial void OnSelectedModeChanged(CncOption<CncMode> value)
        {
            if (_showingPlcMode || value == null || Channel < 1)
                return;
            if (Status != null && Status.ActiveMode == value.Value)
                return;

            _ = RequestModeAsync(value.Value);
        }

        private async Task RequestModeAsync(CncMode mode)
        {
            try
            {
                await _service.SelectModeAsync(Channel, mode, ModeTimeout);
            }
            catch (Exception ex)
            {
                _dialog?.ShowError(ModeName(mode) + " mode could not be selected on channel " + Channel + ": " + ex.Message, "CNC");
            }
            finally
            {
                ShowPlcMode();
            }
        }

        private void ShowPlcMode()
        {
            _showingPlcMode = true;
            try
            {
                SelectedMode = Status == null ? null : Modes.FirstOrDefault(m => m.Value == Status.ActiveMode);
            }
            finally
            {
                _showingPlcMode = false;
            }
        }

        private static string ModeName(CncMode mode)
        {
            switch (mode)
            {
                case CncMode.Auto: return "Auto";
                case CncMode.Mdi: return "MDI";
                case CncMode.Jog: return "Jog";
                case CncMode.Reference: return "Reference";
                default: return "None";
            }
        }

        public ObservableCollection<CncAxisRow> Axes { get; } = new ObservableCollection<CncAxisRow>();

        public ObservableCollection<CncMCodeRow> MCodes { get; } = new ObservableCollection<CncMCodeRow>();

        public ObservableCollection<CncVeRow> VeVariables { get; } = new ObservableCollection<CncVeRow>();

        // ==================================================================
        // Showing a channel
        // ==================================================================

        /// <summary>Shows the channel; while active its status is followed.</summary>
        public void ShowChannel(int channel)
        {
            if (channel == Channel)
                return;

            ReleaseJog();
            Channel = channel;
            OnPropertyChanged(nameof(Channel));
            Status = null;
            foreach (CncAxisRow row in Axes)
                row.Clear();

            if (_following != null)
            {
                Follow();
                _ = ReadBackAsync();
            }
            Refresh();
        }

        public void Activate()
        {
            if (_following != null || !IsAvailable)
                return;

            Follow();
            _ = ReadBackAsync();
            Refresh();
        }

        public void Deactivate()
        {
            ReleaseJog();
            _following?.Dispose();
            _following = null;
        }

        private void Follow()
        {
            IDisposable previous = _following;
            _following = Channel >= 1 ? _service.FollowStatus(Channel) : new NoFollow();
            previous?.Dispose();
        }

        /// <summary>The values the HMI writes that the status does not report: feed override and axis enable.</summary>
        private async Task ReadBackAsync()
        {
            if (Channel < 1)
                return;

            try
            {
                FeedOverride = await _service.ReadFeedOverrideAsync(Channel);
            }
            catch (Exception)
            {
                // Not live yet: the slider keeps its value.
            }

            try
            {
                ShowAxesEnabled(await _service.ReadAxesEnabledAsync());
            }
            catch (Exception)
            {
            }
        }

        private void OnStatusChanged(object sender, int channel)
        {
            if (channel != Channel || _following == null)
                return;

            // The PLC pushes up to ten times a second: one update on the UI thread at a time.
            if (Interlocked.Exchange(ref _updateQueued, 1) == 1)
                return;

            if (_ui == null)
                Refresh();
            else
                _ui.Post(_ => Refresh(), null);
        }

        private void Refresh()
        {
            Interlocked.Exchange(ref _updateQueued, 0);
            CncChannelStatus status = Channel >= 1 && _service != null ? _service.ReadStatus(Channel) : null;
            Status = status;
            ShowPlcMode();

            if (status == null)
                return;

            foreach (CncAxisRow row in Axes)
            {
                if (row.Index >= 1 && row.Index <= status.Axes.Count)
                    row.Update(status.Axes[row.Index - 1]);
            }

            foreach (CncMCodeRow row in MCodes)
            {
                bool on;
                row.IsOn = status.MCodeOn.TryGetValue(row.Number, out on) && on;
            }

            foreach (CncVeRow row in VeVariables)
            {
                double value;
                row.Value = status.VeValues.TryGetValue(row.Index, out value) ? value : 0d;
            }
        }

        // ==================================================================
        // Axis enable
        // ==================================================================

        /// <summary>
        /// GVL_Channel_Interface.CNCData.bEnable: one switch for every CNC axis (the toggle). Set by
        /// the operator it is written to the PLC; a write that fails puts the switch back.
        /// </summary>
        [ObservableProperty]
        private bool _axesEnabled;

        /// <summary>True while the switch shows a value read from the PLC rather than one asked for.</summary>
        private bool _showingAxesEnabled;

        partial void OnAxesEnabledChanged(bool value)
        {
            if (!_showingAxesEnabled)
                _ = WriteAxesEnabledAsync(value);
        }

        private async Task WriteAxesEnabledAsync(bool wanted)
        {
            try
            {
                await _service.SetAxesEnabledAsync(wanted);
            }
            catch (Exception ex)
            {
                ShowAxesEnabled(!wanted);
                _dialog?.ShowError("The CNC axes could not be " + (wanted ? "enabled" : "disabled") + ": " + ex.Message, "CNC");
            }
        }

        private void ShowAxesEnabled(bool value)
        {
            _showingAxesEnabled = true;
            try
            {
                AxesEnabled = value;
            }
            finally
            {
                _showingAxesEnabled = false;
            }
        }

        // ==================================================================
        // Feed override, program path
        // ==================================================================

        /// <summary>0 to 100 %; written with <see cref="ApplyFeedOverrideCommand"/>.</summary>
        [ObservableProperty]
        private int _feedOverride = 100;

        [RelayCommand]
        private Task ApplyFeedOverride() => Run("Feed override", () => _service.SetFeedOverrideAsync(Channel, FeedOverride));

        [ObservableProperty]
        private string _programPath = string.Empty;

        [RelayCommand]
        private Task WriteProgramPath() => Run("Program path", () => _service.WriteProgramPathAsync(Channel, (ProgramPath ?? string.Empty).Trim()));

        // ==================================================================
        // Jog
        // ==================================================================

        public IReadOnlyList<CncOption<CncJogType>> JogTypes { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsInching), nameof(UsesSpeed))]
        private CncOption<CncJogType> _selectedJogType;

        public bool IsInching => SelectedJogType != null && SelectedJogType.Value == CncJogType.Inching;

        public bool UsesSpeed => SelectedJogType != null && SelectedJogType.Value != CncJogType.Rapid;

        [ObservableProperty]
        private CncAxisRow _selectedJogAxis;

        /// <summary>mm/min (deg/min for A and R).</summary>
        [ObservableProperty]
        private string _jogSpeed = "600";

        public IReadOnlyList<CncOption<uint>> InchingSteps { get; }

        [ObservableProperty]
        private CncOption<uint> _selectedInchingStep;

        /// <summary>A jog key was pressed: jog mode, the settings, then the key (held until released).</summary>
        public async Task JogPressAsync(bool forward)
        {
            if (Channel < 1 || _jogging)
                return;

            if (SelectedJogAxis == null)
            {
                _dialog?.ShowInfo("Select the axis to jog.", "CNC");
                return;
            }

            double speed = 0d;
            if (UsesSpeed && (!double.TryParse(JogSpeed, NumberStyles.Float, CultureInfo.InvariantCulture, out speed) || speed <= 0d || speed > ushort.MaxValue))
            {
                _dialog?.ShowError("Please enter a jog speed in mm/min, 1 to " + ushort.MaxValue + ".", "CNC");
                return;
            }

            _jogging = true;
            try
            {
                await _service.JogStartAsync(Channel, new CncJogRequest
                {
                    AxisIndex = SelectedJogAxis.Index,
                    Forward = forward,
                    Type = SelectedJogType != null ? SelectedJogType.Value : CncJogType.UserSpeed,
                    SpeedMmPerMin = speed,
                    InchingValue = SelectedInchingStep != null ? SelectedInchingStep.Value : 10u,
                });
            }
            catch (Exception ex)
            {
                await ReleaseJogAsync();
                _dialog?.ShowError("Axis " + SelectedJogAxis.Name + " could not be jogged: " + ex.Message, "CNC");
            }
        }

        /// <summary>The jog key was let go (or the pointer left it): keys off, Cycle Stop, Reset.</summary>
        public Task JogReleaseAsync() => ReleaseJogAsync();

        private async Task ReleaseJogAsync()
        {
            if (!_jogging || Channel < 1)
                return;

            _jogging = false;
            try
            {
                await _service.JogStopAsync(Channel);
            }
            catch (Exception ex)
            {
                _dialog?.ShowError("The jog could not be released - the axis may still be moving. Use the E-stop if it is: " + ex.Message, "CNC");
            }
        }

        private void ReleaseJog()
        {
            if (_jogging)
                _ = ReleaseJogAsync();
        }

        // ==================================================================
        // Single-axis moves, reference
        // ==================================================================

        [RelayCommand]
        private Task MoveAbsolute(CncAxisRow row) => MoveAsync(row, false);

        [RelayCommand]
        private Task MoveRelative(CncAxisRow row) => MoveAsync(row, true);

        private async Task MoveAsync(CncAxisRow row, bool relative)
        {
            if (row == null || Channel < 1 || row.IsBusy)
                return;

            double position, velocity, acc, dec, jerk;
            if (!Parse(row.MovePosition, out position) || !Parse(row.MoveVelocity, out velocity) || velocity <= 0
                || !Parse(row.MoveAcceleration, out acc) || acc < 0 || !Parse(row.MoveDeceleration, out dec) || dec < 0
                || !Parse(row.MoveJerk, out jerk) || jerk < 0)
            {
                _dialog?.ShowError("Please enter a valid position, a velocity above 0 and acceleration, deceleration and jerk of 0 or more for " + row.Name + ".", "CNC");
                return;
            }

            string what = relative ? "Move " + row.Name + " by " + Format(position) : "Move " + row.Name + " to " + Format(position);
            if (_dialog != null && !_dialog.Confirm(what + " at " + Format(velocity) + " on CNC channel " + Channel + "?", "CNC"))
                return;

            row.IsBusy = true;
            row.LastResult = "Moving...";
            try
            {
                CncCommandStatus result = await _service.MoveAxisAsync(Channel, row.Index, relative,
                    new CncAxisMove { Position = position, Velocity = velocity, Acceleration = acc, Deceleration = dec, Jerk = jerk },
                    MoveTimeout);
                row.LastResult = CncAxisRow.CommandText(result);
            }
            catch (Exception ex)
            {
                row.LastResult = "Failed";
                _dialog?.ShowError(what + " failed: " + ex.Message, "CNC");
            }
            finally
            {
                row.IsBusy = false;
            }
        }

        [RelayCommand]
        private Task SetReference(CncAxisRow row) => Reference(row, true);

        [RelayCommand]
        private Task ClearReference(CncAxisRow row) => Reference(row, false);

        private Task Reference(CncAxisRow row, bool set)
        {
            if (row == null)
                return Task.CompletedTask;

            if (Status != null && !Status.MdiModeActive)
            {
                _dialog?.ShowWarning("The PLC takes " + (set ? "Set" : "Clear") + " reference only in MDI mode: select MDI first.", "CNC");
                return Task.CompletedTask;
            }

            return Run((set ? "Set" : "Clear") + " reference of " + row.Name, () => _service.SetReferenceAsync(Channel, row.Index, set));
        }

        // ==================================================================
        // M-codes, VE variables
        // ==================================================================

        [RelayCommand]
        private Task AcknowledgeMCode(CncMCodeRow row)
        {
            if (row == null)
                return Task.CompletedTask;

            return Run(row.Name + " acknowledge", () => _service.AcknowledgeMCodeAsync(Channel, row.Number));
        }

        [RelayCommand]
        private async Task WriteVe(CncVeRow row)
        {
            if (row == null)
                return;

            double value;
            if (!Parse(row.NewValue, out value))
            {
                _dialog?.ShowError("Please enter a number for VE variable " + row.Index + ".", "CNC");
                return;
            }

            await Run("VE variable " + row.Index, () => _service.WriteVeVariableAsync(Channel, row.Index, value));
            row.NewValue = string.Empty;
        }

        // ==================================================================
        // Helpers
        // ==================================================================

        private async Task Run(string what, Func<Task> write)
        {
            if (_service == null || Channel < 1)
                return;

            try
            {
                await write();
            }
            catch (Exception ex)
            {
                _dialog?.ShowError(what + " could not be sent to CNC channel " + Channel + ": " + ex.Message, "CNC");
            }
        }

        private static bool Parse(string raw, out double value)
        {
            raw = (raw ?? string.Empty).Trim();
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private sealed class NoFollow : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }
}
