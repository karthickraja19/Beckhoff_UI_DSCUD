using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Nova.Abstractions.Machine.Enums;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    /// <summary>Says which tab this is: CalibrationView.xaml shows NinePointView for it. It holds nothing.</summary>
    public sealed class NinePointTab
    {
        public const string Title = "9-Point Calibration";
        public const string Icon = "LayoutGrid";
    }

    /// <summary>
    /// The 9-Point tab. Everything is in this file: the buttons' Click methods, the PLC names and what
    /// is written on the screen. No view model, no PlcSymbols.json, no data file (by decision, 2026-12-29).
    ///
    /// The taught positions are the PLC's (GVL_CalTeach.aNinePoint, persistent). The run is the PLC's
    /// PROGRAM NinePoint, through GVL_NinePoint.
    /// </summary>
    public partial class NinePointView : UserControl
    {
        // ------------------------------------------------------------------
        //  PLC names
        // ------------------------------------------------------------------
        private const string PlcStation = "GVL_NinePoint.nStation";                 // INT 1..4
        private const string PlcStart = "GVL_NinePoint.bStart";                     // BOOL, rising edge
        private const string PlcStop = "GVL_NinePoint.bStop";                       // BOOL, rising edge
        private const string PlcReset = "GVL_NinePoint.bReset";                     // BOOL, rising edge
        private const string PlcStatus = "GVL_NinePoint.stStatus";                  // ST_NinePointStatus
        private const string PlcRunMode = "MAIN.runmode.eMode";                     // E_RunMode
        private const string PlcTaught = "GVL_CalTeach.aNinePoint[{0}].";           // rX, rY, rFovZ of one station
        private const string PlcSave = "GVL_CalTeach.bSave";                        // BOOL, the PLC clears it
        private const string PlcSaveDone = "GVL_CalTeach.bSaveDone";
        private const string PlcSaveError = "GVL_CalTeach.bSaveError";
        private const string PlcSaveErrorId = "GVL_CalTeach.nSaveErrId";

        private const int Stations = 4;
        private const short RunModeCalibration = 7;                                 // E_RunMode.CALIBRATION
        private const int PulseMilliseconds = 200;
        private const int StartAnswerMilliseconds = 1500;
        private const int SaveAnswerMilliseconds = 15000;

        private IDisposable _following;     // not null while the tab is on screen
        private bool _isEditing;
        private bool _isWorking;            // a button's work is going on
        private bool _hasPosition;          // the boxes show what the PLC holds
        private int _positionRequest;       // only the newest read is shown

        public NinePointView()
        {
            InitializeComponent();

            for (int station = 1; station <= Stations; station++)
                StationBox.Items.Add("Station " + station);
            StationBox.SelectedIndex = 0;
            StationBox.SelectionChanged += StationBox_SelectionChanged;

            Loaded += (sender, e) => ShowOrHide();
            Unloaded += (sender, e) => Hidden();
            IsVisibleChanged += (sender, e) => ShowOrHide();
        }

        private int SelectedStation
        {
            get { return StationBox.SelectedIndex + 1; }
        }


        // ------------------------------------------------------------------
        //  The tab comes on screen / goes off screen
        // ------------------------------------------------------------------

        private void ShowOrHide()
        {
            if (IsLoaded && IsVisible)
                Shown();
            else
                Hidden();
        }

        private void Shown()
        {
            if (_following != null || App.PlcLive == null)
                return;

            App.PlcLive.ValueChanged += PlcValueChanged;
            App.PlcLive.LiveChanged += PlcLiveChanged;
            if (App.Machine != null)
                App.Machine.OnMachineStatusChanged += MachineStatusChanged;

            _following = App.PlcLive.Follow(new Dictionary<string, Type>
            {
                { PlcStatus, typeof(ST_NinePointStatus) },
                { PlcStation, typeof(short) },
                { PlcRunMode, typeof(short) }
            });

            ShowStatus();
            KeepLooking();
            ReadPosition();
        }

        /// <summary>Leaving the tab throws an unsaved edit away. A run goes on in the PLC.</summary>
        private void Hidden()
        {
            if (_following == null)
                return;

            App.PlcLive.ValueChanged -= PlcValueChanged;
            App.PlcLive.LiveChanged -= PlcLiveChanged;
            if (App.Machine != null)
                App.Machine.OnMachineStatusChanged -= MachineStatusChanged;

            _following.Dispose();
            _following = null;
            _isEditing = false;
        }

        /// <summary>
        /// Nothing is reported for a variable the PLC does not have, so the first seconds the tab looks by itself.
        /// </summary>
        private async void KeepLooking()
        {
            for (int i = 0; i < 10 && _following != null; i++)
            {
                await Task.Delay(500);
                if (_following != null)
                    ShowStatus();
            }
        }

        // These three come from other threads: only hand over to the screen's thread.
        private void PlcValueChanged(object sender, string symbol)
        {
            if (string.Equals(symbol, PlcStatus, StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, PlcStation, StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, PlcRunMode, StringComparison.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(new Action(ShowStatus));
        }

        private void PlcLiveChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ShowStatus();
                if (App.PlcLive.IsLive)
                    ReadPosition();
            }));
        }

        private void MachineStatusChanged(MachineStatus status)
        {
            Dispatcher.BeginInvoke(new Action(ShowStatus));
        }


        // ------------------------------------------------------------------
        //  Buttons
        // ------------------------------------------------------------------

        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            _isEditing = true;
            ShowStatus();
            XBox.Focus();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _isEditing = false;
            ShowStatus();
            ReadPosition();
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            double x, y, z;
            if (!ReadBox(XBox, "X", out x) || !ReadBox(YBox, "Y", out y) || !ReadBox(ZBox, "Z", out z))
                return;

            int station = SelectedStation;
            await Work(() => SaveToPlc(station, x, y, z), () =>
            {
                _isEditing = false;
                _hasPosition = true;
                App.Dialog.ShowInfo("Station " + station + " is saved in the PLC.", NinePointTab.Title);
            });
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            int station = SelectedStation;
            double[] taught = null;

            // Ask with what the PLC holds now, not with what the boxes say.
            await Work(() => taught = ReadTaught(station), null);
            if (taught == null)
                return;

            if (!App.Dialog.Confirm("Start the 9-Point calibration on Station " + station + "?\n\n"
                + "First position: X " + Text(taught[0]) + ", Y " + Text(taught[1]) + ", Z " + Text(taught[2]) + " mm. "
                + "The other points are up to 10 mm further in X and Y.\n\nThe machine will move.", NinePointTab.Title))
                return;

            await Work(() =>
            {
                App.Plc.WriteSymbol(PlcStation, (short)station);
                Pulse(PlcStart);
                Logger.WriteLog(LogType.Info, "PLC", "NinePoint", "Start on station " + station + ".", string.Empty);
                WaitForStart();
            }, null);
        }

        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            await SendStop();
        }

        /// <summary>Stop never waits for another button's work.</summary>
        private static async Task SendStop()
        {
            try
            {
                await Task.Run(() => Pulse(PlcStop));
                Logger.WriteLog(LogType.Info, "PLC", "NinePoint", "Stop pressed.", string.Empty);
            }
            catch (Exception ex)
            {
                ShowError("Stop did not reach the PLC. Use the machine's STOP button or the E-stop.\n\n" + ex.Message, ex);
            }
        }

        private async void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            await Work(() => Pulse(PlcReset), null);
        }

        private void StationBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ReadPosition();
        }


        // ------------------------------------------------------------------
        //  What goes to and comes from the PLC (on a worker thread)
        // ------------------------------------------------------------------

        private static double[] ReadTaught(int station)
        {
            string taught = string.Format(CultureInfo.InvariantCulture, PlcTaught, station);
            return new[]
            {
                Convert.ToDouble(App.Plc.ReadSymbol(taught + "rX")),
                Convert.ToDouble(App.Plc.ReadSymbol(taught + "rY")),
                Convert.ToDouble(App.Plc.ReadSymbol(taught + "rFovZ"))
            };
        }

        private static void SaveToPlc(int station, double x, double y, double z)
        {
            string taught = string.Format(CultureInfo.InvariantCulture, PlcTaught, station);
            App.Plc.WriteSymbol(taught + "rX", x);
            App.Plc.WriteSymbol(taught + "rY", y);
            App.Plc.WriteSymbol(taught + "rFovZ", z);

            // Cleared first, so the answer of an older save is not taken for this one.
            App.Plc.WriteSymbol(PlcSaveDone, false);
            App.Plc.WriteSymbol(PlcSaveError, false);
            App.Plc.WriteSymbol(PlcSave, true);

            DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(SaveAnswerMilliseconds);
            while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcSaveDone)))
            {
                if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcSaveError)))
                    throw new InvalidOperationException("The position is in the PLC, but it could not store it on disk (error "
                        + App.Plc.ReadSymbol(PlcSaveErrorId) + "): it is lost when the PLC restarts.");
                if (DateTime.UtcNow >= giveUpAt)
                    throw new InvalidOperationException("The position is in the PLC, but the PLC did not say that it stored it on disk ("
                        + PlcSaveDone + "): it may be lost when the PLC restarts.");
                Thread.Sleep(100);
            }

            Logger.WriteLog(LogType.Info, "PLC", "NinePoint",
                "Station " + station + " saved: X " + Text(x) + ", Y " + Text(y) + ", Z " + Text(z) + ".", string.Empty);
        }

        /// <summary>The PLC answers Start with busy or with failed. No answer is never taken for a start.</summary>
        private static void WaitForStart()
        {
            DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(StartAnswerMilliseconds);
            while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcStatus + ".bBusy")))
            {
                if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcStatus + ".bFailed")))
                    throw new InvalidOperationException("The PLC did not run the calibration: "
                        + App.Plc.ReadSymbol(PlcStatus + ".sFailReason"));
                if (DateTime.UtcNow >= giveUpAt)
                    throw new InvalidOperationException("The PLC did not answer Start. Check that the PLC program calls NinePoint.");
                Thread.Sleep(50);
            }
        }

        private static void Pulse(string symbol)
        {
            App.Plc.WriteSymbol(symbol, true);
            try
            {
                Thread.Sleep(PulseMilliseconds);
            }
            finally
            {
                App.Plc.WriteSymbol(symbol, false);
            }
        }

        /// <summary>Does a button's work on a worker thread with the buttons off, and shows what went wrong.</summary>
        private async Task Work(Action work, Action whenDone)
        {
            if (_isWorking)
                return;

            _isWorking = true;
            ShowStatus();
            try
            {
                await Task.Run(work);
                if (whenDone != null)
                    whenDone();
            }
            catch (Exception ex)
            {
                ShowError(ex.Message, ex);
            }
            finally
            {
                _isWorking = false;
                ShowStatus();
            }
        }

        private static void ShowError(string message, Exception ex)
        {
            Logger.WriteLog(LogType.Error, "PLC", "NinePoint", ex.Message, ex.ToString());
            App.Dialog.ShowError(message, NinePointTab.Title);
        }

        /// <summary>Shows the selected station's taught position, read from the PLC.</summary>
        private async void ReadPosition()
        {
            if (_isEditing || _following == null)
                return;

            int request = ++_positionRequest;
            int station = SelectedStation;
            double[] taught = null;
            string problem = string.Empty;

            _hasPosition = false;
            XBox.Text = YBox.Text = ZBox.Text = string.Empty;
            ShowStatus();

            if (App.PlcLive.IsLive)
            {
                try
                {
                    taught = await Task.Run(() => ReadTaught(station));
                }
                catch (Exception ex)
                {
                    problem = "The taught position could not be read from the PLC: " + ex.Message;
                }
            }

            if (request != _positionRequest || _isEditing)
                return;

            PositionProblemText.Text = problem;
            PositionProblemText.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (taught != null)
            {
                XBox.Text = Text(taught[0]);
                YBox.Text = Text(taught[1]);
                ZBox.Text = Text(taught[2]);
                _hasPosition = true;
            }
            ShowStatus();
        }


        // ------------------------------------------------------------------
        //  What is on the screen
        // ------------------------------------------------------------------

        private void ShowStatus()
        {
            if (App.PlcLive == null)
                return;

            ST_NinePointStatus status;
            bool isLive = App.PlcLive.TryGet(PlcStatus, out status);
            bool isBusy = isLive && status.bBusy;
            bool isAuto = App.Machine != null && App.Machine.IsAutoRunning;
            bool isCalibration = App.PlcLive.Get<short>(PlcRunMode) == RunModeCalibration;

            if (isLive)
            {
                string state = string.IsNullOrWhiteSpace(status.sState) ? "Ready" : status.sState.Trim();
                StatusText.Text = isBusy
                    ? "Point " + status.nCurrentPoint + " of 9: " + state + " (step " + status.nStepNo + ")   |   " + status.nPointsOk + " points Vision OK"
                    : state + "   |   " + status.nPointsOk + " / 9 points Vision OK";
                FailText.Text = status.bFailed ? "Failed: " + (status.sFailReason ?? string.Empty).Trim() : string.Empty;
            }
            else
            {
                StatusText.Text = string.Empty;
                FailText.Text = !App.PlcLive.IsLive ? "PLC not connected: " + App.PlcLive.NotLiveReason
                    : App.PlcLive.IsMissing(PlcStatus) ? "The PLC program has no " + PlcStatus + " of this size: it does not match this HMI."
                    : "Waiting for the PLC";
            }
            FailText.Visibility = FailText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            AutoHint.Visibility = isLive && !isBusy && !(isAuto && isCalibration) ? Visibility.Visible : Visibility.Collapsed;

            // A run started before this tab was opened: show its station.
            short running = App.PlcLive.Get<short>(PlcStation);
            if (isBusy && !_isWorking && !_isEditing && running >= 1 && running <= Stations && running != SelectedStation)
                StationBox.SelectedIndex = running - 1;

            bool isFree = isLive && !isBusy && !_isWorking;
            EditButton.IsEnabled = isFree && !_isEditing && _hasPosition;
            CancelButton.IsEnabled = _isEditing && !_isWorking;
            SaveButton.IsEnabled = isFree && _isEditing;
            StartButton.IsEnabled = isFree && !_isEditing && _hasPosition && isAuto && isCalibration;
            StopButton.IsEnabled = isBusy;
            ResetButton.IsEnabled = isFree && (status.bDone || status.bFailed);
            StationBox.IsEnabled = !_isEditing && !_isWorking && !isBusy;
            XBox.IsReadOnly = YBox.IsReadOnly = ZBox.IsReadOnly = !_isEditing || _isWorking;
        }

        private static bool ReadBox(TextBox box, string name, out double value)
        {
            string text = box.Text.Trim();
            bool isNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
            if (isNumber && !double.IsNaN(value) && !double.IsInfinity(value))
                return true;

            App.Dialog.ShowWarning(name + " is not a number: \"" + text + "\". Nothing was saved.", NinePointTab.Title);
            box.Focus();
            return false;
        }

        private static string Text(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The PLC's ST_NinePointStatus, byte for byte (102 bytes): change both together.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Ansi)]
    public struct ST_NinePointStatus
    {
        public short nStepNo;
        public short nCurrentPoint;
        public short nPointsOk;
        [MarshalAs(UnmanagedType.I1)] public bool bBusy;
        [MarshalAs(UnmanagedType.I1)] public bool bDone;
        [MarshalAs(UnmanagedType.I1)] public bool bFailed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 41)] public string sState;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 51)] public string sFailReason;
    }
}
