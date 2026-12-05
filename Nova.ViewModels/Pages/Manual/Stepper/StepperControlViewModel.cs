using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;
using Nova.ViewModels.Common;

namespace Nova.ViewModels.Pages.Manual
{
    /// <summary>
    /// ViewModel backing the "Stepper" tab of the Manual screen: motor select, an Enable
    /// switch (the PLC's HMI enable, without which it takes no jog), Forward/Reverse/Stop, and
    /// the stepper's status (drive ready, enabled, running, direction, alarm): commands
    /// delegate to the selected <see cref="IStepper"/> via
    /// <see cref="IStepperService"/>, and live read-back arrives through
    /// <see cref="IAxisMonitorService"/> events (steppers share the axis snapshot) - for
    /// the selected motor only, and only while the tab is on screen.
    /// </summary>
    public partial class StepperControlViewModel : ViewModelBase, IActivatableTab
    {
        private readonly IStepperService _stepperService;
        private readonly IAxisMonitorService _monitor;
        private readonly IDialogService _dialog;

        private bool _isActive;

        /// <summary>The selected motor's live status, followed while the tab is on screen.</summary>
        private IDisposable _following;

        // ---- Stepper selection --------------------------------------------
        public ObservableCollection<string> Motors { get; }

        [ObservableProperty]
        private string _selectedMotor;

        // ---- Motion parameters --------------------------------------------
        // The manual jog velocity, % of the drive's speed range (the PLC's par.fMvelocity).
        // Filled from the PLC when a motor is shown; written to it on Forward / Reverse.
        [ObservableProperty]
        private string _speed;

        /// <summary>Highest velocity the selected motor takes (100 % for an IO stepper).</summary>
        [ObservableProperty]
        private double _maxSpeed = 100;

        // ---- Live read-back values ----------------------------------------
        [ObservableProperty]
        private double _actualSpeed;

        // Short, human-readable rollup of the device state ("Alarm" / "Running" / "Enabled" / "Disabled").
        [ObservableProperty]
        private string _statusText = UnknownState;

        private const string UnknownState = "-";

        // ---- Enable switch ------------------------------------------------
        // The PLC's HMI enable (FB_StepperSD takes jog, stop and reset only while it is on).
        // Shows what the PLC reports; a click commands it, then the switch is put back to what
        // the PLC reports, as the Axis tab's Enable does.
        [ObservableProperty]
        private bool _isEnabled;

        /// <summary>True while the switch is set from read-back, so it does not send a command.</summary>
        private bool _syncingFromHardware;

        private const int EnableConfirmMs = 1000;

        // ---- Device status (data-driven indicator list) -------------------
        public ObservableCollection<AxisStatusItem> DeviceStatus { get; }

        // What the PLC reports for an I/O stepper (stepperdata[n].status).
        private readonly AxisStatusItem _readyStatus;
        private readonly AxisStatusItem _enableStatus;
        private readonly AxisStatusItem _runningStatus;
        private readonly AxisStatusItem _forwardStatus;
        private readonly AxisStatusItem _reverseStatus;
        private readonly AxisStatusItem _alarmStatus;

        public StepperControlViewModel(IStepperService stepperService, IAxisMonitorService monitor,
            IDialogService dialog = null)
        {
            _stepperService = stepperService;
            _monitor = monitor;
            _dialog = dialog;

            Motors = new ObservableCollection<string>();
            // IO steppers only, from Data\Steppers.json. Axis-based steppers drive a real
            // IAxis and are listed on the Axis screen instead, where position, homing and
            // jog actually apply; this screen offers Forward/Reverse/Stop, which is all an
            // IO stepper has. The list is empty when every stepper is axis-based.
            var all = _stepperService?.GetAllSteppers();
            if (all != null)
            {
                foreach (var stepper in all.Where(s => !s.IsAxisBased))
                    Motors.Add(stepper.ComponentId);
            }

            _selectedMotor = Motors.Count > 0 ? Motors[0] : null;

            _readyStatus = new AxisStatusItem("Drive Ready");
            _enableStatus = new AxisStatusItem("Enabled");
            _runningStatus = new AxisStatusItem("Running");
            _forwardStatus = new AxisStatusItem("Forward");
            _reverseStatus = new AxisStatusItem("Reverse");
            _alarmStatus = new AxisStatusItem("In Alarm", isAlarm: true);

            DeviceStatus = new ObservableCollection<AxisStatusItem>
            {
                _readyStatus,
                _enableStatus,
                _runningStatus,
                _forwardStatus,
                _reverseStatus,
                _alarmStatus,
            };

            if (_monitor != null)
                _monitor.AxisStatusUpdated += OnStatusUpdated;
        }

        private IStepper CurrentStepper => _stepperService?.GetStepper(SelectedMotor);

        // Raised on the monitor's background thread: scalar INPC setters only here
        // (WPF marshals those); the DeviceStatus collection itself is never mutated.
        //
        // Every indicator now comes straight off the snapshot, so they refresh on the
        // monitor's 250 ms tick for as long as the conveyor runs. They used to be set
        // once from the button handler and then never updated for an IO stepper, because
        // MasterStepperAdapter had nothing to report; the adapter now latches the
        // commanded direction and speed and reports them, so there is one source of
        // truth here whichever kind of stepper is selected.
        private void OnStatusUpdated(object sender, AxisStatusSnapshot s) => ShowStatus(s);

        private void ShowStatus(AxisStatusSnapshot s)
        {
            if (s == null || s.ComponentId != SelectedMotor)
                return;

            ActualSpeed = s.ActualSpeed;

            _syncingFromHardware = true;
            IsEnabled = s.IsEnabled;
            _syncingFromHardware = false;

            _readyStatus.IsActive = s.IsDriveReady;
            _enableStatus.IsActive = s.IsEnabled;
            _runningStatus.IsActive = s.IsMoving;
            _forwardStatus.IsActive = s.DirectionForward;
            _reverseStatus.IsActive = s.DirectionReverse;
            _alarmStatus.IsActive = s.IsInError;

            StatusText = s.IsInError ? "Alarm"
                : s.IsMoving ? "Running"
                : s.IsEnabled ? "Enabled"
                : "Disabled";
        }

        /// <summary>Blanks the readouts on a motor change so the previous motor's state
        /// is not shown against the new one before it reports. Never commands anything.</summary>
        private void ClearMotionIndicators()
        {
            foreach (var item in DeviceStatus)
                item.IsActive = false;

            _syncingFromHardware = true;
            IsEnabled = false;
            _syncingFromHardware = false;

            ActualSpeed = 0;
            StatusText = UnknownState;
        }

        /// <summary>Enable switch: commands the stepper unless the change came from read-back.</summary>
        partial void OnIsEnabledChanged(bool value)
        {
            if (_syncingFromHardware)
                return;

            var stepper = CurrentStepper;
            if (stepper == null)
                return;

            _ = CommandEnableAsync(stepper, value);
        }

        /// <summary>
        /// Sends Enable or Disable, then puts the switch and the lamps back to what the PLC
        /// reports: it only pushes a status that changed, so a command that could not be sent
        /// would otherwise leave the switch showing what was clicked.
        /// </summary>
        private async Task CommandEnableAsync(IStepper stepper, bool enable)
        {
            bool sent = await (enable ? stepper.EnableAsync() : stepper.DisableAsync());
            if (sent)
                await Task.Delay(EnableConfirmMs);
            else
                _dialog?.ShowError(enable
                        ? "The stepper was not enabled: the PLC is not connected, or the symbol map has no enable for it."
                        : "The stepper was not disabled: the PLC is not connected, or the symbol map has no disable for it.",
                    "Manual Screen");

            ShowStatus(stepper.ReadStatus());
        }

        partial void OnSelectedMotorChanged(string value)
        {
            ClearMotionIndicators();
            FollowSelectedMotor();
        }

        public void Activate()
        {
            if (_isActive)
                return;

            _isActive = true;
            ClearMotionIndicators();
            FollowSelectedMotor();
        }

        public void Deactivate()
        {
            if (!_isActive)
                return;

            _isActive = false;
            _following?.Dispose();
            _following = null;
        }

        /// <summary>
        /// Follows the live status of the selected motor, and lets go of the one selected
        /// before. Its values arrive through the monitor once the PLC sends them.
        /// </summary>
        private void FollowSelectedMotor()
        {
            if (!_isActive)
                return;

            IDisposable previous = _following;
            _following = (CurrentStepper as ILiveStatus)?.FollowStatus();
            previous?.Dispose();

            _ = LoadSpeedAsync();
        }

        /// <summary>
        /// Shows the velocity the PLC has for the selected motor, so the box starts from what
        /// the stepper actually runs at. Left blank when it cannot be read.
        /// </summary>
        private async Task LoadSpeedAsync()
        {
            var stepper = CurrentStepper;
            string motor = SelectedMotor;
            if (stepper == null)
            {
                Speed = null;
                return;
            }

            MaxSpeed = stepper.MaxSpeed;

            double? velocity = null;
            try
            {
                velocity = await stepper.ReadSpeedAsync();
            }
            catch (Exception)
            {
                // Left blank: Forward / Reverse then keep the PLC's velocity.
            }

            // The selection may have moved on while the PLC was read.
            if (motor != SelectedMotor || !_isActive)
                return;

            Speed = velocity.HasValue
                ? Math.Round(velocity.Value, 2).ToString(CultureInfo.InvariantCulture)
                : null;
        }

        // ---- Commands -----------------------------------------------------

        [RelayCommand]
        private async Task Forward()
        {
            var stepper = CurrentStepper;
            if (stepper == null) return;
            if (!CheckEnabled(stepper)) return;
            if (!TryReadSpeed(stepper, out double speed)) return;
            ReportIfNotStarted(await stepper.ForwardAsync(speed), speed);
        }

        [RelayCommand]
        private async Task Reverse()
        {
            var stepper = CurrentStepper;
            if (stepper == null) return;
            if (!CheckEnabled(stepper)) return;
            if (!TryReadSpeed(stepper, out double speed)) return;
            ReportIfNotStarted(await stepper.ReverseAsync(speed), speed);
        }

        /// <summary>
        /// The PLC ignores a jog while the stepper is disabled but keeps the key, and starts the
        /// stepper the moment it is enabled - so nothing is written until the PLC reports it enabled.
        /// </summary>
        private bool CheckEnabled(IStepper stepper)
        {
            if (stepper.ReadStatus().IsEnabled)
                return true;

            _dialog?.ShowError("Enable the stepper first (the Enable switch).", "Manual Screen");
            return false;
        }

        private void ReportIfNotStarted(bool started, double speed)
        {
            if (started || _dialog == null)
                return;

            _dialog.ShowError(speed > 0
                    ? "The stepper was not started: the PLC did not take the velocity (is it connected?)."
                    : "The stepper was not started: the PLC is not connected.",
                "Manual Screen");
        }

        [RelayCommand]
        private async Task Stop()
        {
            var stepper = CurrentStepper;
            if (stepper == null) return;
            await stepper.StopAsync();
            // The lamps follow the PLC; blanking them here would hide the Enabled lamp until
            // something else in the status changes.
        }

        /// <summary>
        /// A blank velocity box means "keep the velocity the PLC has" (-1), which is what
        /// IStepper documents. Anything typed must be a number above 0 and up to the motor's
        /// maximum (100 %) — letters used to fall through TryParse as 0 and then be turned
        /// into -1, so a typo ran the conveyor at its default speed with no warning.
        /// </summary>
        private bool TryReadSpeed(IStepper stepper, out double speed)
        {
            speed = -1;
            if (string.IsNullOrWhiteSpace(Speed))
                return true;

            double max = stepper.MaxSpeed;
            double entered;
            bool parsed = double.TryParse(Speed, NumberStyles.Float, CultureInfo.InvariantCulture, out entered)
                || double.TryParse(Speed, NumberStyles.Float, CultureInfo.CurrentCulture, out entered);

            if (!parsed || entered <= 0 || entered > max)
            {
                if (_dialog != null)
                    _dialog.ShowError(
                        "Please enter a velocity greater than 0 and up to " + max.ToString(CultureInfo.InvariantCulture)
                        + " %, or leave it blank to keep the PLC's velocity.", "Manual Screen");
                return false;
            }

            speed = entered;
            return true;
        }

        [RelayCommand]
        private async Task ResetAlarm()
        {
            var stepper = CurrentStepper;
            if (stepper == null) return;
            await stepper.ResetAlarmAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (_monitor != null)
                    _monitor.AxisStatusUpdated -= OnStatusUpdated;
                Deactivate();
            }
            base.Dispose(disposing);
        }
    }
}
