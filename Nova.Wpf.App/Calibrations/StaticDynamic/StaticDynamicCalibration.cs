using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Machine.Enums;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.ViewModels.Common;
using Nova.Wpf.App.Services.Twincat;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    // ======================================================================================
    //  STATIC & DYNAMIC (CCD verification)
    //
    //  Everything the Static & Dynamic tab does is in this one file:
    //
    //    Off / Static / Dynamic -> written to GVL_StaticDynamic.nMode straight away.
    //    Choose Camera          -> written to GVL_StaticDynamic.nCcd straight away.
    //    Iteration              -> written to GVL_StaticDynamic.nIteration straight away.
    //    Start button           -> writes the three settings, then presses bStart.
    //    End button             -> presses bEnd (finish after the vision command now running).
    //    Stop button            -> presses bStop (abort now).
    //
    //  The PLC's Static_Seq / Dynamic_Seq do the whole test: the camera goes to the PLC's
    //  own recipe position, the vision command is sent "Iteration" times, every answer is
    //  logged. This screen only sends the settings and the buttons and shows what the PLC
    //  reports. A run needs the machine in AUTO.
    //
    //  IMPORTANT: the main sequence reads nMode for EVERY unit. While it is Static or
    //  Dynamic the machine does not dispense. So the screen always shows the mode the PLC
    //  holds, asks before leaving Off, and Off gives the machine back to production.
    //
    //  Every PLC variable name comes from Data\PlcSymbols.json (Calibration.StaticDynamic).
    //  A blank name means the PLC does not have that variable yet: the tab then says so.
    //
    //  The screen for this class is StaticDynamicView.xaml in the same folder.
    // ======================================================================================

    /// <summary>The PLC's GVL_StaticDynamic.nMode.</summary>
    public enum StaticDynamicMode
    {
        /// <summary>The machine dispenses as normal.</summary>
        Off = 0,

        /// <summary>Static_Seq: the camera goes to its recipe position and the vision command is sent Iteration times.</summary>
        Static = 1,

        /// <summary>Dynamic_Seq: as Static, but the camera X moves away and back between two vision commands.</summary>
        Dynamic = 2
    }

    /// <summary>One camera in the Choose Camera box (a radio button).</summary>
    public sealed class StaticDynamicCameraChoice : ObservableObject
    {
        private readonly Action<StaticDynamicCameraChoice> _whenPicked;
        private bool _isSelected;

        public StaticDynamicCameraChoice(int number, Action<StaticDynamicCameraChoice> whenPicked)
        {
            Number = number;
            _whenPicked = whenPicked;
        }

        public int Number { get; }

        public string Name => "CCD " + Number;

        /// <summary>The radio button. When the operator picks it, the tab is told.</summary>
        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (!SetProperty(ref _isSelected, value))
                    return;

                if (value && _whenPicked != null)
                    _whenPicked(this);
            }
        }

        /// <summary>Ticks or unticks the radio button without telling the tab (the tab itself is setting it).</summary>
        public void ShowSelected(bool selected)
        {
            SetProperty(ref _isSelected, selected, nameof(IsSelected));
        }
    }

    /// <summary>The Static &amp; Dynamic tab of Config &gt; Calibration: its settings, buttons and PLC talk.</summary>
    public sealed class StaticDynamicCalibration : ObservableObject, IActivatableTab
    {
        // ------------------------------------------------------------------
        //  Fixed facts
        // ------------------------------------------------------------------

        public const string Title = "Static & Dynamic";
        public const string Icon = "Play";

        /// <summary>How long a button bit is held TRUE in the PLC.</summary>
        private const int ButtonPulseMilliseconds = 200;


        // ------------------------------------------------------------------
        //  What this class works with
        // ------------------------------------------------------------------

        private readonly TwincatPlcConnection _plc;              // reads / writes PLC variables
        private readonly PlcSubscriptions _plcValues;            // values the PLC pushes to us
        private readonly StaticDynamicSymbols _names;            // PLC names: GVL_StaticDynamic
        private readonly IDialogService _dialog;                 // message boxes
        private readonly IMachineOrchestrator _machine;          // the machine state, for the AUTO hint

        private volatile IDisposable _followingPlcStatus;        // not null while the tab is on screen
        private readonly object _readStatusLock = new object();

        private bool _showingPlcValues;     // true while the screen copies the PLC's settings: nothing is written back
        private bool _settingsTakenFromPlc; // the camera and iteration were copied from the PLC since the tab came into view
        private int _plcCamera = 1;         // the camera the PLC holds (to put back a pick that was not allowed)

        public StaticDynamicCalibration(
            TwincatPlcConnection plc,
            PlcSubscriptions plcValues,
            CalibrationSymbols plcNames,
            IDialogService dialog,
            IMachineOrchestrator machine)
        {
            _plc = plc;
            _plcValues = plcValues;
            _names = plcNames != null && plcNames.StaticDynamic != null ? plcNames.StaticDynamic : new StaticDynamicSymbols();
            _dialog = dialog;
            _machine = machine;

            // One radio button per camera the PLC serves.
            int cameraCount = Math.Max(1, _names.Cameras);
            for (int number = 1; number <= cameraCount; number++)
                Cameras.Add(new StaticDynamicCameraChoice(number, WhenCameraIsPicked));
            Cameras[0].ShowSelected(true);

            // The buttons. Each one calls the method of the same name further down.
            StartButton = new AsyncRelayCommand(StartButtonPressed);
            EndButton = new AsyncRelayCommand(EndButtonPressed);
            StopButton = new AsyncRelayCommand(StopButtonPressed);

            // When the PLC sends a new value, or the PLC connection comes or goes, read the status again.
            _plcValues.ValueChanged += WhenPlcValueChanges;
            _plcValues.LiveChanged += WhenPlcConnectionChanges;

            if (_machine != null)
                _machine.OnMachineStatusChanged += WhenMachineStateChanges;

            ShowStatus(new RunStatus { NotLiveReason = "Waiting for the PLC." });
        }


        // ==================================================================
        //  What the screen shows
        // ==================================================================

        public ObservableCollection<StaticDynamicCameraChoice> Cameras { get; } = new ObservableCollection<StaticDynamicCameraChoice>();

        public StaticDynamicCameraChoice SelectedCamera => Cameras.FirstOrDefault(c => c.IsSelected);

        private StaticDynamicMode _mode = StaticDynamicMode.Off;

        // The three radio buttons. Setting one to true picks that mode.
        public bool IsOff
        {
            get { return _mode == StaticDynamicMode.Off; }
            set { if (value) WhenModeIsPicked(StaticDynamicMode.Off); }
        }

        public bool IsStatic
        {
            get { return _mode == StaticDynamicMode.Static; }
            set { if (value) WhenModeIsPicked(StaticDynamicMode.Static); }
        }

        public bool IsDynamic
        {
            get { return _mode == StaticDynamicMode.Dynamic; }
            set { if (value) WhenModeIsPicked(StaticDynamicMode.Dynamic); }
        }

        /// <summary>The mode is Static or Dynamic: the machine does not dispense until it is Off.</summary>
        public bool ProductionSuspended => _mode != StaticDynamicMode.Off;

        /// <summary>What the PLC will run, in words, under the radio buttons.</summary>
        public string ModeText
        {
            get
            {
                if (_mode == StaticDynamicMode.Static)
                    return "Static is on in the PLC: the machine does not dispense. Select Off for production.";
                if (_mode == StaticDynamicMode.Dynamic)
                    return "Dynamic is on in the PLC: the machine does not dispense. Select Off for production.";
                return "Off: the machine dispenses as normal.";
            }
        }

        private string _iteration = "1";

        /// <summary>How many vision commands per run, as typed. Written to the PLC as soon as it is a valid number.</summary>
        public string Iteration
        {
            get { return _iteration; }
            set
            {
                if (!SetProperty(ref _iteration, value))
                    return;

                RefreshButtons();
                if (_showingPlcValues)
                    return;

                int count;
                if (CanChangeSettings && TryReadIteration(out count))
                    WriteSettingsInBackground();
            }
        }

        private string _statusText = string.Empty;
        private string _statusColour = "Offline";
        private string _progressText = string.Empty;
        private string _visionX = "-";
        private string _visionY = "-";
        private string _visionZ = "-";

        /// <summary>CURRENT STATUS: the PLC's text, or why there is none.</summary>
        public string StatusText
        {
            get { return _statusText; }
            private set { SetProperty(ref _statusText, value); }
        }

        /// <summary>"Offline", "Idle", "Running", "Done" or "Error": the screen picks the text colour from it.</summary>
        public string StatusColour
        {
            get { return _statusColour; }
            private set { SetProperty(ref _statusColour, value); }
        }

        /// <summary>"2 of 5 vision commands".</summary>
        public string ProgressText
        {
            get { return _progressText; }
            private set { SetProperty(ref _progressText, value); }
        }

        /// <summary>The last X / Y / Z the vision answered, mm.</summary>
        public string VisionX
        {
            get { return _visionX; }
            private set { SetProperty(ref _visionX, value); }
        }

        public string VisionY
        {
            get { return _visionY; }
            private set { SetProperty(ref _visionY, value); }
        }

        public string VisionZ
        {
            get { return _visionZ; }
            private set { SetProperty(ref _visionZ, value); }
        }

        /// <summary>The machine is not in AUTO, which a run needs (the PLC also says so).</summary>
        public bool NeedsAuto => _machine != null && !_machine.IsAutoRunning && !_isBusy;

        public string AutoHint => _machine == null
            ? string.Empty
            : "Machine: " + _machine.CurrentStatus + ". A run needs AUTO - turn Manual mode off and press START on the indicator bar.";

        // What the PLC last reported (set by ShowStatus).
        private bool _plcIsLive;
        private bool _isBusy;


        // ==================================================================
        //  The buttons, and when each one can be pressed
        // ==================================================================

        public IAsyncRelayCommand StartButton { get; }
        public IAsyncRelayCommand EndButton { get; }
        public IAsyncRelayCommand StopButton { get; }

        /// <summary>Mode, camera and iteration can be changed: the PLC is there and no run is active.</summary>
        public bool CanChangeSettings => _names.CanRun && _plcIsLive && !_isBusy;

        /// <summary>Start: the PLC is there, nothing runs, the mode is Static or Dynamic and the iteration is a valid number.</summary>
        public bool CanPressStart
        {
            get
            {
                int count;
                return _names.CanRun && _plcIsLive && !_isBusy && _mode != StaticDynamicMode.Off && TryReadIteration(out count);
            }
        }

        /// <summary>End and Stop: only while a run is active.</summary>
        public bool CanPressEndOrStop => _plcIsLive && _isBusy;

        /// <summary>Tells the screen to look at every Can... property again.</summary>
        private void RefreshButtons()
        {
            OnPropertyChanged(nameof(CanChangeSettings));
            OnPropertyChanged(nameof(CanPressStart));
            OnPropertyChanged(nameof(CanPressEndOrStop));
            OnPropertyChanged(nameof(NeedsAuto));
            OnPropertyChanged(nameof(AutoHint));
        }


        // ==================================================================
        //  Off / Static / Dynamic picked
        // ==================================================================

        private void WhenModeIsPicked(StaticDynamicMode mode)
        {
            if (mode == _mode)
                return;

            // Copying the PLC's mode onto the screen: just show it.
            if (_showingPlcValues)
            {
                ShowMode(mode);
                return;
            }

            // Asking the operator (or putting the radio buttons back) is done just after the click,
            // not in the middle of it.
            RunLaterOnScreenThread(() => ApplyPickedMode(mode));
        }

        private void ApplyPickedMode(StaticDynamicMode mode)
        {
            if (mode == _mode)
                return;

            if (!CanChangeSettings)
            {
                ShowRadioButtons();   // put them back as they were
                return;
            }

            if (_mode == StaticDynamicMode.Off
                && !_dialog.Confirm("Selecting " + mode + " makes the machine skip dispensing for every unit until the mode is set back to Off. Continue?", Title))
            {
                ShowRadioButtons();
                return;
            }

            ShowMode(mode);
            WriteSettingsInBackground();
        }

        private void ShowMode(StaticDynamicMode mode)
        {
            _mode = mode;
            ShowRadioButtons();
            OnPropertyChanged(nameof(ProductionSuspended));
            OnPropertyChanged(nameof(ModeText));
            RefreshButtons();
        }

        private void ShowRadioButtons()
        {
            OnPropertyChanged(nameof(IsOff));
            OnPropertyChanged(nameof(IsStatic));
            OnPropertyChanged(nameof(IsDynamic));
        }


        // ==================================================================
        //  A camera picked
        // ==================================================================

        private void WhenCameraIsPicked(StaticDynamicCameraChoice picked)
        {
            // Only one radio button is ticked at a time.
            foreach (StaticDynamicCameraChoice camera in Cameras)
            {
                if (!ReferenceEquals(camera, picked))
                    camera.ShowSelected(false);
            }

            if (_showingPlcValues)
                return;

            if (!CanChangeSettings)
            {
                // Not allowed now: put the PLC's camera back, just after this click.
                int plcCamera = _plcCamera;
                RunLaterOnScreenThread(() => ShowCamera(plcCamera));
                return;
            }

            WriteSettingsInBackground();
        }

        private void ShowCamera(int number)
        {
            StaticDynamicCameraChoice target = Cameras.FirstOrDefault(c => c.Number == number) ?? Cameras[0];
            foreach (StaticDynamicCameraChoice camera in Cameras)
                camera.ShowSelected(ReferenceEquals(camera, target));
        }


        // ==================================================================
        //  Writing the three settings (nCcd, nIteration, nMode)
        // ==================================================================

        private async void WriteSettingsInBackground()
        {
            StaticDynamicCameraChoice camera = SelectedCamera;
            int count;
            if (camera == null || !TryReadIteration(out count))
                return;

            StaticDynamicMode mode = _mode;
            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    WriteSettingsToPlc(mode, camera.Number, count);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The settings could not be written to the PLC: " + ex.Message, Title);
            }
        }

        /// <summary>The camera and the count first: the mode is what makes the main sequence act on them. Runs on a worker thread.</summary>
        private void WriteSettingsToPlc(StaticDynamicMode mode, int camera, int iteration)
        {
            if (!_names.CanRun)
                throw new InvalidOperationException(NotAvailableText());

            _plc.WriteSymbol(_names.Ccd.Trim(), (short)camera);
            _plc.WriteSymbol(_names.Iteration.Trim(), (short)iteration);
            _plc.WriteSymbol(_names.Mode.Trim(), (short)mode);
        }


        // ==================================================================
        //  START button
        // ==================================================================

        private async Task StartButtonPressed()
        {
            StaticDynamicCameraChoice camera = SelectedCamera;
            int count;
            if (!CanPressStart || camera == null || !TryReadIteration(out count))
                return;

            StaticDynamicMode mode = _mode;
            if (!_dialog.Confirm("Start the " + mode + " test on " + camera.Name + ", " + count + " time(s)? The machine will move.", Title))
                return;

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    WriteSettingsToPlc(mode, camera.Number, count);
                    PulsePlcBit(_names.Start);
                    Logger.WriteLog(LogType.Info, "PLC", "StaticDynamic",
                        "Start " + mode + " on CCD " + camera.Number + ", iteration " + count + ".", string.Empty);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }
        }


        // ==================================================================
        //  END button
        // ==================================================================

        private async Task EndButtonPressed()
        {
            if (!PlcSymbolMap.Has(_names.End))
            {
                _dialog.ShowError("Calibration.StaticDynamic.End is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_names.End);
                    Logger.WriteLog(LogType.Info, "PLC", "StaticDynamic", "End pressed.", string.Empty);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }
        }


        // ==================================================================
        //  STOP button
        // ==================================================================

        private async Task StopButtonPressed()
        {
            if (!PlcSymbolMap.Has(_names.Stop))
            {
                _dialog.ShowError("Calibration.StaticDynamic.Stop is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_names.Stop);
                    Logger.WriteLog(LogType.Info, "PLC", "StaticDynamic", "Stop pressed.", string.Empty);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }
        }


        // ==================================================================
        //  The tab comes into view / goes out of view
        //  (called by the Calibration page)
        // ==================================================================

        /// <summary>The tab is now on screen: ask the PLC to send its Static / Dynamic values to us.</summary>
        public void Activate()
        {
            _settingsTakenFromPlc = false;

            if (_followingPlcStatus == null && _names.CanRun)
            {
                var symbols = new List<KeyValuePair<string, Type>>
                {
                    new KeyValuePair<string, Type>(Trimmed(_names.Busy), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Done), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Error), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Mode), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Ccd), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Iteration), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Step), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_names.Count), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_names.VisionX), typeof(double)),
                    new KeyValuePair<string, Type>(Trimmed(_names.VisionY), typeof(double)),
                    new KeyValuePair<string, Type>(Trimmed(_names.VisionZ), typeof(double)),
                };

                // Blank names are skipped by Follow.
                _followingPlcStatus = _plcValues.Follow(symbols);
            }

            ReadStatusInBackground();
        }

        /// <summary>The tab is no longer on screen: stop following.</summary>
        public void Deactivate()
        {
            IDisposable following = _followingPlcStatus;
            _followingPlcStatus = null;
            if (following != null)
                following.Dispose();
        }


        // ==================================================================
        //  What the PLC reports (GVL_StaticDynamic)
        // ==================================================================

        /// <summary>What the PLC reports, read from the PLC.</summary>
        private sealed class RunStatus
        {
            public bool IsLive;
            public string NotLiveReason = string.Empty;
            public StaticDynamicMode Mode;
            public int Ccd;
            public int Iteration;
            public bool IsBusy;
            public bool IsDone;
            public bool IsError;
            public int Count;                   // vision commands answered so far in this run
            public string Message = string.Empty;
            public double VisionX;
            public double VisionY;
            public double VisionZ;
        }

        /// <summary>Called by the PLC connection on its own thread: only start a read, never wait here.</summary>
        private void WhenPlcValueChanges(object sender, string symbol)
        {
            if (_followingPlcStatus == null)
                return;

            foreach (string name in new[]
                     {
                         _names.Busy, _names.Done, _names.Error, _names.Mode, _names.Ccd, _names.Iteration, _names.Step,
                         _names.Count, _names.VisionX, _names.VisionY, _names.VisionZ
                     })
            {
                if (PlcSymbolMap.Has(name) && string.Equals(symbol, name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    ReadStatusInBackground();
                    return;
                }
            }
        }

        private void WhenPlcConnectionChanges(object sender, EventArgs e)
        {
            ReadStatusInBackground();
        }

        private void WhenMachineStateChanges(MachineStatus state)
        {
            RunOnScreenThread(RefreshButtons);
        }

        private void ReadStatusInBackground()
        {
            Task.Run(() =>
            {
                try
                {
                    RunStatus status;
                    lock (_readStatusLock)
                    {
                        status = ReadStatusFromPlc();
                    }

                    RunOnScreenThread(() => ShowStatus(status));
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "PLC", "StaticDynamic", "The Static / Dynamic status could not be read: " + ex.Message, ex.ToString());
                }
            });
        }

        /// <summary>Reads what the PLC reports. Runs on a worker thread.</summary>
        private RunStatus ReadStatusFromPlc()
        {
            if (_followingPlcStatus == null)
                return new RunStatus { NotLiveReason = "Waiting for the PLC." };

            if (!_plcValues.IsLive)
                return new RunStatus { NotLiveReason = _plcValues.NotLiveReason ?? "PLC not connected" };

            var status = new RunStatus();
            status.IsLive = true;

            short mode = _plcValues.Get<short>(Trimmed(_names.Mode));
            if (mode == (short)StaticDynamicMode.Static) status.Mode = StaticDynamicMode.Static;
            else if (mode == (short)StaticDynamicMode.Dynamic) status.Mode = StaticDynamicMode.Dynamic;
            else status.Mode = StaticDynamicMode.Off;

            status.Ccd = _plcValues.Get<short>(Trimmed(_names.Ccd));
            status.Iteration = _plcValues.Get<short>(Trimmed(_names.Iteration));
            status.IsBusy = _plcValues.Get<bool>(Trimmed(_names.Busy));
            status.IsDone = _plcValues.Get<bool>(Trimmed(_names.Done));
            status.IsError = _plcValues.Get<bool>(Trimmed(_names.Error));
            status.Count = _plcValues.Get<short>(Trimmed(_names.Count));
            status.VisionX = _plcValues.Get<double>(Trimmed(_names.VisionX));
            status.VisionY = _plcValues.Get<double>(Trimmed(_names.VisionY));
            status.VisionZ = _plcValues.Get<double>(Trimmed(_names.VisionZ));

            // The CURRENT STATUS text is a STRING, so it is read once each time the status changes.
            if (PlcSymbolMap.Has(_names.Status))
            {
                try
                {
                    status.Message = (Convert.ToString(_plc.ReadSymbol(_names.Status.Trim())) ?? string.Empty).Trim();
                }
                catch (Exception)
                {
                    status.Message = string.Empty;
                }
            }

            return status;
        }

        /// <summary>Puts the status on screen. Runs on the screen thread.</summary>
        private void ShowStatus(RunStatus status)
        {
            if (!_names.CanRun)
            {
                _plcIsLive = false;
                _isBusy = false;
                StatusColour = "Offline";
                StatusText = NotAvailableText();
                ProgressText = string.Empty;
                RefreshButtons();
                return;
            }

            _plcIsLive = status.IsLive;
            _isBusy = status.IsLive && status.IsBusy;

            if (!status.IsLive)
            {
                StatusColour = "Offline";
                StatusText = status.NotLiveReason.Length > 0 ? status.NotLiveReason : "Waiting for the PLC.";
                ProgressText = string.Empty;
                VisionX = "-";
                VisionY = "-";
                VisionZ = "-";
                _settingsTakenFromPlc = false;
                RefreshButtons();
                return;
            }

            CopyPlcSettingsToScreen(status);

            if (status.IsBusy) StatusColour = "Running";
            else if (status.IsError) StatusColour = "Error";
            else if (status.IsDone) StatusColour = "Done";
            else StatusColour = "Idle";

            StatusText = status.Message.Length > 0 ? status.Message : "Ready";

            int wanted;
            if (!TryReadIteration(out wanted))
                wanted = status.Iteration;
            ProgressText = (status.IsBusy || status.IsDone || status.IsError) && status.Count > 0
                ? status.Count + " of " + wanted + " vision commands"
                : string.Empty;

            // No answer yet in this run: nothing to show.
            VisionX = status.Count > 0 ? status.VisionX.ToString("0.000", CultureInfo.InvariantCulture) : "-";
            VisionY = status.Count > 0 ? status.VisionY.ToString("0.000", CultureInfo.InvariantCulture) : "-";
            VisionZ = status.Count > 0 ? status.VisionZ.ToString("0.000", CultureInfo.InvariantCulture) : "-";

            RefreshButtons();
        }

        /// <summary>
        /// The mode always follows the PLC. The camera and the iteration are copied from it once
        /// each time the tab comes into view, so a half-typed iteration is not overwritten.
        /// </summary>
        private void CopyPlcSettingsToScreen(RunStatus status)
        {
            if (status.Ccd >= 1)
                _plcCamera = status.Ccd;

            _showingPlcValues = true;
            try
            {
                if (status.Mode != _mode)
                    ShowMode(status.Mode);

                if (!_settingsTakenFromPlc)
                {
                    _settingsTakenFromPlc = true;
                    if (status.Ccd >= 1)
                        ShowCamera(status.Ccd);
                    if (status.Iteration >= 1)
                        Iteration = status.Iteration.ToString(CultureInfo.InvariantCulture);
                }
            }
            finally
            {
                _showingPlcValues = false;
            }
        }


        // ==================================================================
        //  Small helpers
        // ==================================================================

        private string NotAvailableText()
        {
            return "Calibration.StaticDynamic (Mode, Ccd, Iteration, Start, End, Stop) is blank in Data\\" + PlcSymbolMap.FileName
                + ": the PLC has no Static / Dynamic interface.";
        }

        /// <summary>The iteration as a whole number from 1 to 32767.</summary>
        private bool TryReadIteration(out int count)
        {
            return int.TryParse((Iteration ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
                && count >= 1 && count <= short.MaxValue;
        }

        private void CheckPlcIsConnected()
        {
            if (!_plc.IsConnected)
                throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");
        }

        /// <summary>Sets a PLC bit TRUE for 200 ms, then FALSE again: the PLC acts on the change to TRUE.</summary>
        private void PulsePlcBit(string symbol)
        {
            _plc.WriteSymbol(symbol.Trim(), true);
            try
            {
                Thread.Sleep(ButtonPulseMilliseconds);
            }
            finally
            {
                _plc.WriteSymbol(symbol.Trim(), false);
            }
        }

        private static string Trimmed(string symbol)
        {
            return (symbol ?? string.Empty).Trim();
        }

        private static void RunOnScreenThread(Action action)
        {
            Application app = Application.Current;
            if (app == null || app.Dispatcher.CheckAccess())
                action();
            else
                app.Dispatcher.BeginInvoke(action);
        }

        /// <summary>Runs the action on the screen thread after what it is doing now (e.g. after a click has finished).</summary>
        private static void RunLaterOnScreenThread(Action action)
        {
            Application app = Application.Current;
            if (app == null)
                action();
            else
                app.Dispatcher.BeginInvoke(action);
        }
    }
}
