using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Machine.Enums;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The Setting page's CNC tab, channel part, for the selected channel: the mode drop-down,
    /// each axis's own enable switch, the selected axis's Move (machine in Manual), Stop and
    /// Clear Error, feed override, program path, jog with its type, M-code acknowledges, VE
    /// variables, the moves and reference commands of the Axes view, and the Device Status chips.
    /// </summary>
    /// <remarks>
    /// The drop-down always shows the mode the PLC reports; choosing another asks the PLC for it.
    /// The status is followed only while the tab is on screen (<see cref="Activate"/>).
    /// </remarks>
    public sealed partial class CncChannelViewModel : ObservableObject
    {
        private static readonly TimeSpan ModeTimeout = TimeSpan.FromSeconds(3);

        /// <summary>A move is given at least this long, plus twice the time it should take at its speed.</summary>
        private static readonly TimeSpan MoveMinTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan MoveMaxTimeout = TimeSpan.FromMinutes(10);

        private readonly ICncChannelService _service;
        private readonly IDialogService _dialog;
        private readonly IMachineOrchestrator _orchestrator;
        private readonly SynchronizationContext _ui = SynchronizationContext.Current;
        private IDisposable _following;
        private int _updateQueued;
        private bool _showingPlcMode;
        private bool _jogging;
        private CancellationTokenSource _moveCancel;

        /// <summary>Why the status could not be followed or shown; empty while it can.</summary>
        private string _statusProblem = string.Empty;

        public CncChannelViewModel(ICncChannelService service, IDialogService dialog, IMachineOrchestrator orchestrator = null)
        {
            _service = service;
            _dialog = dialog;
            _orchestrator = orchestrator;

            ChipMachineManual = new CncStatusChip("Machine manual");
            ChipReady = new CncStatusChip("CNC ready");
            ChipAutoMode = new CncStatusChip("Auto mode");
            ChipRunning = new CncStatusChip("Program running");
            ChipAxisEnabled = new CncStatusChip("Axis enabled");
            ChipHomed = new CncStatusChip("Homed");
            ChipMoving = new CncStatusChip("Moving");
            ChipInPosition = new CncStatusChip("In position");
            ChipCncError = new CncStatusChip("CNC error", true);
            ChipAxisError = new CncStatusChip("Axis error", true);
            ChipAxisAlarm = new CncStatusChip("Axis alarm (machine RESET)", true);
            DeviceStatus = new[]
            {
                ChipMachineManual, ChipReady, ChipAutoMode, ChipRunning,
                ChipAxisEnabled, ChipHomed, ChipMoving, ChipInPosition, ChipCncError, ChipAxisError, ChipAxisAlarm,
            };

            if (_orchestrator != null)
                _orchestrator.OnMachineStatusChanged += OnMachineStatusChanged;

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
                _selectedAxis = Axes.FirstOrDefault();
                _service.StatusChanged += OnStatusChanged;
            }

            ShowMachineState();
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
                if (_statusProblem.Length > 0)
                    return "The CNC status could not be shown: " + _statusProblem;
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
            if (IsMoving)
            {
                _dialog?.ShowWarning("A Move is running: Stop it before changing the mode.", "CNC");
                ShowPlcMode();
                return;
            }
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
            StopMoveOnLeave();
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
            StopMoveOnLeave();
            _following?.Dispose();
            _following = null;
        }

        private void Follow()
        {
            IDisposable previous = _following;
            try
            {
                _following = Channel >= 1 ? _service.FollowStatus(Channel) : new NoFollow();
                ShowStatusProblem(string.Empty);
            }
            catch (Exception ex)
            {
                // Called while the tab is shown or its channel changed: thrown on, it would close the HMI.
                _following = new NoFollow();
                _service.LogScreenFault("The CNC status could not be followed", ex);
                ShowStatusProblem(ex.Message);
            }

            previous?.Dispose();
        }

        /// <summary>The value the HMI writes that the status does not report: the feed override.</summary>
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

        /// <summary>
        /// Shows the last status. It runs as a posted callback on the UI thread, up to ten times a
        /// second, where an exception closes the HMI: it is shown as the status text instead.
        /// </summary>
        private void Refresh()
        {
            Interlocked.Exchange(ref _updateQueued, 0);
            try
            {
                ShowStatus(Channel >= 1 && _service != null ? _service.ReadStatus(Channel) : null);
                if (!(_following is NoFollow))
                    ShowStatusProblem(string.Empty);
            }
            catch (Exception ex)
            {
                _service?.LogScreenFault("The CNC status could not be shown", ex);

                // No old values as if they were current.
                Status = null;
                ShowPlcMode();
                ShowChips();
                ShowStatusProblem(ex.Message);
            }
        }

        private void ShowStatusProblem(string problem)
        {
            if (_statusProblem == problem)
                return;

            _statusProblem = problem;
            OnPropertyChanged(nameof(StatusText));
        }

        private void ShowStatus(CncChannelStatus status)
        {
            Status = status;
            ShowPlcMode();

            if (status == null)
            {
                ShowChips();
                return;
            }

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

            ShowChips();
        }

        // ==================================================================
        // Device status (the chips), machine state
        // ==================================================================

        public IReadOnlyList<CncStatusChip> DeviceStatus { get; }

        public CncStatusChip ChipMachineManual { get; }
        public CncStatusChip ChipReady { get; }
        public CncStatusChip ChipAutoMode { get; }
        public CncStatusChip ChipRunning { get; }
        public CncStatusChip ChipAxisEnabled { get; }
        public CncStatusChip ChipHomed { get; }
        public CncStatusChip ChipMoving { get; }
        public CncStatusChip ChipInPosition { get; }
        public CncStatusChip ChipCncError { get; }
        public CncStatusChip ChipAxisError { get; }
        public CncStatusChip ChipAxisAlarm { get; }

        /// <summary>The PLC's machine state (E_MachineState) as the orchestrator reports it.</summary>
        [ObservableProperty]
        private string _machineStateText = "-";

        /// <summary>True while the PLC reports the machine in MANUAL: the only state a Move is sent in.</summary>
        public bool IsMachineManual => _orchestrator != null && _orchestrator.CurrentStatus == MachineStatus.Manual;

        private void OnMachineStatusChanged(MachineStatus status)
        {
            if (_ui == null)
                ShowMachineState();
            else
                _ui.Post(_ => ShowMachineState(), null);
        }

        private void ShowMachineState()
        {
            MachineStateText = _orchestrator == null ? "-" : _orchestrator.CurrentStatus.ToString();
            OnPropertyChanged(nameof(IsMachineManual));
            ShowChips();
        }

        private void ShowChips()
        {
            if (DeviceStatus == null)
                return;

            CncChannelStatus s = Status;
            CncAxisRow axis = s == null ? null : SelectedAxis;
            ChipMachineManual.IsActive = IsMachineManual;
            ChipReady.IsActive = s != null && s.Ready;
            ChipAutoMode.IsActive = s != null && s.AutoModeActive;
            ChipRunning.IsActive = s != null && s.CycleRunning;
            ChipCncError.IsActive = s != null && s.ErrorState;
            ChipAxisEnabled.IsActive = axis != null && axis.Enabled;
            ChipHomed.IsActive = axis != null && axis.HomingDone;
            ChipMoving.IsActive = axis != null && axis.Moving;
            ChipInPosition.IsActive = axis != null && axis.InPosition;
            ChipAxisError.IsActive = axis != null && axis.Error;
            ChipAxisAlarm.IsActive = axis != null && axis.AlarmActive;
        }

        partial void OnSelectedAxisChanged(CncAxisRow value)
        {
            ShowChips();
        }

        // ==================================================================
        // Move (through the axis's own block), Stop, Clear Error
        // ==================================================================

        /// <summary>Target of the selected axis, mm (deg for B and C), axis coordinates.</summary>
        [ObservableProperty]
        private string _movePosition = string.Empty;

        /// <summary>mm/min (deg/min for B and C).</summary>
        [ObservableProperty]
        private string _moveFeed = "1000";

        [ObservableProperty]
        private string _moveAcceleration = "100";

        [ObservableProperty]
        private string _moveDeceleration = "100";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanChangeAxis))]
        private bool _isMoving;

        /// <summary>The last Move's outcome, or why it was not sent.</summary>
        [ObservableProperty]
        private string _moveResult = string.Empty;

        /// <summary>The axis drop-down is locked while a move runs: one axis at a time.</summary>
        public bool CanChangeAxis => !IsMoving;

        /// <summary>Why no axis can be switched on, jogged or moved here at all; empty when they can.</summary>
        public string AxisControlUnavailableReason => _service == null ? UnavailableReason : _service.AxisControlUnavailableReason;

        /// <summary>Control view: the selected axis to the typed target. The machine must be in Manual.</summary>
        [RelayCommand]
        private async Task Move()
        {
            double target, feed, acceleration, deceleration;
            if (!Parse(MovePosition, out target))
            {
                _dialog?.ShowError("Please enter the target position.", "CNC");
                return;
            }

            if (!Parse(MoveFeed, out feed) || feed <= 0d)
            {
                _dialog?.ShowError("Please enter a feed above 0 mm/min.", "CNC");
                return;
            }

            if (!Parse(MoveAcceleration, out acceleration) || acceleration < 0d || !Parse(MoveDeceleration, out deceleration) || deceleration < 0d)
            {
                _dialog?.ShowError("Please enter an acceleration and a deceleration of 0 or more.", "CNC");
                return;
            }

            // The PLC takes mm/s.
            var move = new CncAxisMove { Position = target, Velocity = feed / 60d, Acceleration = acceleration, Deceleration = deceleration };
            await RunMoveAsync(SelectedAxis, false, move, "F" + Format(feed) + " mm/min", text => MoveResult = text);
        }

        /// <summary>
        /// One axis move, from the Control or the Axes view: checked, confirmed, run and its outcome
        /// shown. One at a time; Stop, leaving the tab or changing the channel stops it.
        /// </summary>
        private async Task RunMoveAsync(CncAxisRow axis, bool relative, CncAxisMove move, string speedText, Action<string> show)
        {
            if (_service == null || Channel < 1 || IsMoving)
                return;

            string refusal = MoveRefusal(axis);
            if (refusal != null)
            {
                show(refusal);
                _dialog?.ShowWarning(refusal, "CNC");
                return;
            }

            int channel = Channel;
            string what = "Move " + axis.Name + (relative ? " by " : " to ") + Format(move.Position) + " at " + speedText + " on CNC channel " + channel;
            if (_dialog != null && !_dialog.Confirm(what + "?", "CNC"))
                return;

            // Twice the time it should take at its speed (with the override as last written), within limits.
            double distance = relative ? Math.Abs(move.Position) : Math.Abs(move.Position - axis.ActualPositionAcs);
            double seconds = distance / (move.Velocity * Math.Max(1, FeedOverride) / 100d);
            TimeSpan timeout = TimeSpan.FromSeconds(Math.Min(MoveMaxTimeout.TotalSeconds, seconds * 2)) + MoveMinTimeout;

            var cancel = new CancellationTokenSource();
            _moveCancel = cancel;
            IsMoving = true;
            show("Moving " + axis.Name + "...");
            try
            {
                double target = await _service.MoveAxisToAsync(channel, axis.Index, relative, move, timeout, cancel.Token);
                show("Done: " + axis.Name + " at " + Format(target));
            }
            catch (OperationCanceledException)
            {
                show("Stopped");
            }
            catch (Exception ex)
            {
                show("Failed: " + ex.Message);
                _dialog?.ShowError(what + " failed: " + ex.Message, "CNC");
            }
            finally
            {
                if (ReferenceEquals(_moveCancel, cancel))
                    _moveCancel = null;
                cancel.Dispose();
                IsMoving = false;
            }
        }

        /// <summary>Why a move may not be sent now, or null. The service checks the axis itself again.</summary>
        private string MoveRefusal(CncAxisRow axis)
        {
            string reason = AxisControlUnavailableReason;
            if (!string.IsNullOrEmpty(reason))
                return reason;
            if (axis == null)
                return "Select the axis to move.";
            if (_orchestrator == null)
                return "The machine state is not known: a move needs the machine in Manual.";
            if (!IsMachineManual)
                return "The machine is " + MachineStateText + ": a move needs it in Manual (the PLC's MANUAL state).";
            if (_jogging)
                return "Let go of the jog key first.";
            if (Status == null)
                return "There is no status from CNC channel " + Channel + ".";
            if (Status.CycleRunning)
                return "A program is running on CNC channel " + Channel + ".";
            if (!axis.Enabled)
                return axis.Name + " is not enabled: switch it on first.";
            return null;
        }

        /// <summary>Stops the axes (a running move) and pulses Cycle Stop (a program on the channel): each is sent even if the other fails.</summary>
        [RelayCommand]
        private async Task Stop()
        {
            if (_service == null || Channel < 1)
                return;

            _moveCancel?.Cancel();
            Task axes = string.IsNullOrEmpty(AxisControlUnavailableReason)
                ? Run("Axis stop", () => _service.StopAxesAsync(Channel))
                : Task.CompletedTask;
            await Task.WhenAll(axes, Run("Cycle stop", () => _service.CycleStopAsync(Channel)));
        }

        /// <summary>
        /// The channel's Reset, then the selected axis's own. An alarm the axis's block raised stays
        /// until the machine's RESET.
        /// </summary>
        [RelayCommand]
        private async Task ClearError()
        {
            CncAxisRow axis = SelectedAxis;
            await Run("Reset", () => _service.ResetAsync(Channel));
            if (axis != null && string.IsNullOrEmpty(AxisControlUnavailableReason))
                await Run("Clear error of " + axis.Name, () => _service.ClearAxisErrorAsync(Channel, axis.Index));
        }

        private void StopMoveOnLeave()
        {
            if (_moveCancel == null)
                return;

            // Leaving the tab releases manual mode: the Move must not run on without a screen.
            _moveCancel.Cancel();
        }

        // ==================================================================
        // Axis enable
        // ==================================================================

        /// <summary>
        /// The switch of one axis was clicked: the other axes stay as they are. The switch always
        /// shows what the PLC reports, so it goes back when the PLC does not take it. One axis at a
        /// time: while the PLC has not answered, the command keeps every switch disabled.
        /// </summary>
        [RelayCommand]
        private async Task ToggleAxisEnable(CncAxisRow row)
        {
            if (row == null || _service == null || Channel < 1)
                return;

            bool wanted = !row.SwitchedOn;
            try
            {
                await _service.SetAxisEnabledAsync(Channel, row.Index, wanted);
            }
            catch (Exception ex)
            {
                _dialog?.ShowError(row.Name + " could not be " + (wanted ? "enabled" : "disabled") + ": " + ex.Message, "CNC");
            }
            finally
            {
                Refresh();
                row.ShowSwitch();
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
        private CncAxisRow _selectedAxis;

        /// <summary>mm/min (deg/min for B and C).</summary>
        [ObservableProperty]
        private string _jogSpeed = "600";

        public IReadOnlyList<CncOption<uint>> InchingSteps { get; }

        [ObservableProperty]
        private CncOption<uint> _selectedInchingStep;

        /// <summary>A jog key was pressed: the settings, then the axis's jog bit (TRUE until released).</summary>
        public async Task JogPressAsync(bool forward)
        {
            if (Channel < 1 || _jogging || IsMoving)
                return;

            if (SelectedAxis == null)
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

            CncAxisRow axis = SelectedAxis;
            _jogging = true;
            try
            {
                await _service.JogStartAsync(Channel, new CncJogRequest
                {
                    AxisIndex = axis.Index,
                    Forward = forward,
                    Type = SelectedJogType != null ? SelectedJogType.Value : CncJogType.UserSpeed,
                    SpeedMmPerMin = speed,
                    InchingValue = SelectedInchingStep != null ? SelectedInchingStep.Value : 10u,
                });
            }
            catch (Exception ex)
            {
                await ReleaseJogAsync();
                _dialog?.ShowError("Axis " + axis.Name + " could not be jogged: " + ex.Message, "CNC");
            }
        }

        /// <summary>The jog key was let go (or the pointer left it): jog bits off.</summary>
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
        // Axes view: the moves of a row, reference
        // ==================================================================

        [RelayCommand]
        private Task MoveAbsolute(CncAxisRow row) => MoveRowAsync(row, false);

        [RelayCommand]
        private Task MoveRelative(CncAxisRow row) => MoveRowAsync(row, true);

        private Task MoveRowAsync(CncAxisRow row, bool relative)
        {
            if (row == null)
                return Task.CompletedTask;
            if (IsMoving)
            {
                _dialog?.ShowWarning("A move is running: Stop it first.", "CNC");
                return Task.CompletedTask;
            }

            double position, velocity, acc, dec;
            if (!Parse(row.MovePosition, out position) || !Parse(row.MoveVelocity, out velocity) || velocity <= 0
                || !Parse(row.MoveAcceleration, out acc) || acc < 0 || !Parse(row.MoveDeceleration, out dec) || dec < 0)
            {
                _dialog?.ShowError("Please enter a valid position, a velocity above 0 and an acceleration and deceleration of 0 or more for " + row.Name + ".", "CNC");
                return Task.CompletedTask;
            }

            return RunMoveAsync(row, relative,
                new CncAxisMove { Position = position, Velocity = velocity, Acceleration = acc, Deceleration = dec },
                Format(velocity) + " mm/s", text => row.LastResult = text);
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
