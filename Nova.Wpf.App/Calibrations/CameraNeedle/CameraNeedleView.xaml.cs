using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Nova.Abstractions.Machine.Enums;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    /// <summary>Says which tab this is: CalibrationView.xaml shows CameraNeedleView for it. It holds nothing.</summary>
    public sealed class CameraNeedleTab
    {
        public const string Title = "Camera Needle Calibration";
        public const string Icon = "Camera";
    }

    /// <summary>
    /// The Camera Needle tab. Everything is in this file: the buttons' Click methods, the PLC names and what
    /// is written on the screen. No view model, no PlcSymbols.json, no data file (by decision, 2026-12-29).
    ///
    /// The taught positions are the PLC's (GVL_CalTeach.aCameraNeedle, persistent). The run is the PLC's too:
    /// this tab only writes and reads the variables of GVL_CameraNeedle. The PLC developer maps them to the
    /// sequence; until then the tab says which of them the PLC does not have, and Start gets no answer.
    /// </summary>
    public partial class CameraNeedleView : UserControl
    {
        // ------------------------------------------------------------------
        //  PLC names
        // ------------------------------------------------------------------

        // The run, HMI -> PLC
        private const string PlcStation = "GVL_CameraNeedle.nStation";          // INT 1..4, written before bStart
        private const string PlcStart = "GVL_CameraNeedle.bStart";              // BOOL, rising edge (200 ms pulse)
        private const string PlcStop = "GVL_CameraNeedle.bStop";                // BOOL, rising edge (200 ms pulse)
        private const string PlcReset = "GVL_CameraNeedle.bReset";              // BOOL, rising edge (200 ms pulse)

        // The run, PLC -> HMI
        private const string PlcBusy = "GVL_CameraNeedle.bBusy";                // BOOL
        private const string PlcDone = "GVL_CameraNeedle.bDone";                // BOOL
        private const string PlcFailed = "GVL_CameraNeedle.bFailed";            // BOOL
        private const string PlcStep = "GVL_CameraNeedle.nStep";                // INT
        private const string PlcCurrentPoint = "GVL_CameraNeedle.nCurrentPoint"; // INT 1..9, the point being worked on
        private const string PlcPointsOk = "GVL_CameraNeedle.nPointsOk";        // INT 0..9, points finished OK
        private const string PlcState = "GVL_CameraNeedle.sState";              // STRING(80): what it is doing
        private const string PlcFailReason = "GVL_CameraNeedle.sFailReason";    // STRING(80): why it was refused or stopped

        private const string PlcRunMode = "MAIN.runmode.eMode";                 // E_RunMode

        // The taught positions, and storing them in the PLC
        private const string PlcTaught = "GVL_CalTeach.aCameraNeedle[{0}].";    // one station; its members are in Members
        private const string PlcSave = "GVL_CalTeach.bSave";                    // BOOL, the PLC clears it
        private const string PlcSaveDone = "GVL_CalTeach.bSaveDone";
        private const string PlcSaveError = "GVL_CalTeach.bSaveError";
        private const string PlcSaveErrorId = "GVL_CalTeach.nSaveErrId";

        private const string PlcIsTaught = "bTaught";                            // BOOL: the station's Taught tick
        private const int Points = 9;

        // LREAL, mm, point after point: Glue X, Glue Y, Vision X, Vision Y of point 1, then of point 2, ...
        private static readonly string[] Members = Enumerable.Range(1, Points).SelectMany(point => new[]
        {
            "aGlue[" + point + "].rX", "aGlue[" + point + "].rY", "aVision[" + point + "].rX", "aVision[" + point + "].rY"
        }).ToArray();

        // The same, for the messages
        private static readonly string[] Names = Enumerable.Range(1, Points).SelectMany(point => new[]
        {
            "Point " + point + " Glue X", "Point " + point + " Glue Y", "Point " + point + " Vision X", "Point " + point + " Vision Y"
        }).ToArray();

        private const int Stations = 4;
        private const short RunModeCalibration = 7;                             // E_RunMode.CALIBRATION
        private const int PulseMilliseconds = 200;
        private const int StartAnswerMilliseconds = 1500;
        private const int SaveAnswerMilliseconds = 15000;

        /// <summary>What the tab follows while it is on screen.</summary>
        private static readonly Dictionary<string, Type> Followed = new Dictionary<string, Type>
        {
            { PlcStation, typeof(short) },
            { PlcStart, typeof(bool) },
            { PlcStop, typeof(bool) },
            { PlcReset, typeof(bool) },
            { PlcBusy, typeof(bool) },
            { PlcDone, typeof(bool) },
            { PlcFailed, typeof(bool) },
            { PlcStep, typeof(short) },
            { PlcCurrentPoint, typeof(short) },
            { PlcPointsOk, typeof(short) },
            { PlcState, typeof(PlcString80) },
            { PlcFailReason, typeof(PlcString80) },
            { PlcRunMode, typeof(short) }
        };

        private readonly TextBox[] _boxes;  // one per entry of Members, in the same order
        private IDisposable _following;     // not null while the tab is on screen
        private bool _isEditing;
        private bool _isWorking;            // a button's work is going on
        private bool _hasPosition;          // the boxes show what the PLC holds
        private int _positionRequest;       // only the newest read is shown

        public CameraNeedleView()
        {
            InitializeComponent();
            _boxes = MakePointBoxes();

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

        /// <summary>Puts the nine rows of number boxes under the table's heading.</summary>
        private TextBox[] MakePointBoxes()
        {
            var boxes = new TextBox[Members.Length];
            for (int point = 1; point <= Points; point++)
            {
                PointsTable.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var label = new TextBlock { Text = point.ToString(CultureInfo.InvariantCulture), Style = (Style)FindResource("TableLabel") };
                Grid.SetRow(label, point);
                PointsTable.Children.Add(label);

                for (int column = 0; column < 4; column++)
                {
                    var box = new TextBox { Style = (Style)FindResource("NumberBox"), IsReadOnly = true };
                    Grid.SetRow(box, point);
                    Grid.SetColumn(box, column + 1);
                    PointsTable.Children.Add(box);
                    boxes[(point - 1) * 4 + column] = box;
                }
            }
            return boxes;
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

            _following = App.PlcLive.Follow(Followed);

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
            if (symbol != null && (symbol.StartsWith("GVL_CameraNeedle.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, PlcRunMode, StringComparison.OrdinalIgnoreCase)))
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
            _boxes[0].Focus();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _isEditing = false;
            ShowStatus();
            ReadPosition();
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            var values = new double[_boxes.Length];
            for (int i = 0; i < _boxes.Length; i++)
            {
                if (!ReadBox(_boxes[i], Names[i], out values[i]))
                    return;
            }

            int station = SelectedStation;
            bool isTaught = TaughtBox.IsChecked == true;
            await Work(() => SaveToPlc(station, isTaught, values), () =>
            {
                _isEditing = false;
                _hasPosition = true;
                App.Dialog.ShowInfo("Station " + station + " is saved in the PLC.", CameraNeedleTab.Title);
            });
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            int station = SelectedStation;
            double[] values = null;
            bool isTaught = false;

            // Ask with what the PLC holds now, not with what the boxes say.
            await Work(() =>
            {
                isTaught = ReadIsTaught(station);
                values = ReadTaught(station);
            }, null);
            if (values == null)
                return;

            if (!isTaught)
            {
                App.Dialog.ShowWarning("Station " + station + " is not taught yet. Press Edit, type the positions, tick Taught and Save.",
                    CameraNeedleTab.Title);
                return;
            }

            if (!App.Dialog.Confirm("Start the Camera Needle calibration on Station " + station + "?\n\n"
                + "Point 1: Glue X " + Text(values[0]) + ", Y " + Text(values[1])
                + ", Vision X " + Text(values[2]) + ", Y " + Text(values[3]) + " mm."
                + "\n\nThe machine will move.", CameraNeedleTab.Title))
                return;

            await Work(() =>
            {
                App.Plc.WriteSymbol(PlcStation, (short)station);
                Pulse(PlcStart);
                Logger.WriteLog(LogType.Info, "PLC", "CameraNeedle", "Start on station " + station + ".", string.Empty);
                WaitForStart();
            }, null);
        }

        /// <summary>Stop never waits for another button's work.</summary>
        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await Task.Run(() => Pulse(PlcStop));
                Logger.WriteLog(LogType.Info, "PLC", "CameraNeedle", "Stop pressed.", string.Empty);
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
            return Members.Select(member => Convert.ToDouble(App.Plc.ReadSymbol(taught + member))).ToArray();
        }

        private static bool ReadIsTaught(int station)
        {
            return Convert.ToBoolean(App.Plc.ReadSymbol(string.Format(CultureInfo.InvariantCulture, PlcTaught, station) + PlcIsTaught));
        }

        private static void SaveToPlc(int station, bool isTaught, double[] values)
        {
            string taught = string.Format(CultureInfo.InvariantCulture, PlcTaught, station);

            // Not taught while the 36 numbers are being written, so half a table is never used.
            App.Plc.WriteSymbol(taught + PlcIsTaught, false);
            for (int i = 0; i < Members.Length; i++)
                App.Plc.WriteSymbol(taught + Members[i], values[i]);
            App.Plc.WriteSymbol(taught + PlcIsTaught, isTaught);

            // Cleared first, so the answer of an older save is not taken for this one.
            App.Plc.WriteSymbol(PlcSaveDone, false);
            App.Plc.WriteSymbol(PlcSaveError, false);
            App.Plc.WriteSymbol(PlcSave, true);

            DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(SaveAnswerMilliseconds);
            while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcSaveDone)))
            {
                if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcSaveError)))
                    throw new InvalidOperationException("The positions are in the PLC, but it could not store them on disk (error "
                        + App.Plc.ReadSymbol(PlcSaveErrorId) + "): they are lost when the PLC restarts.");
                if (DateTime.UtcNow >= giveUpAt)
                    throw new InvalidOperationException("The positions are in the PLC, but the PLC did not say that it stored them on disk ("
                        + PlcSaveDone + "): they may be lost when the PLC restarts.");
                Thread.Sleep(100);
            }

            Logger.WriteLog(LogType.Info, "PLC", "CameraNeedle",
                "Station " + station + " saved: " + string.Join(", ", values.Select((value, i) => Names[i] + " " + Text(value))) + ".", string.Empty);
        }

        /// <summary>The PLC answers Start with busy or with failed. No answer is never taken for a start.</summary>
        private static void WaitForStart()
        {
            DateTime giveUpAt = DateTime.UtcNow.AddMilliseconds(StartAnswerMilliseconds);
            while (!Convert.ToBoolean(App.Plc.ReadSymbol(PlcBusy)))
            {
                if (Convert.ToBoolean(App.Plc.ReadSymbol(PlcFailed)))
                    throw new InvalidOperationException("The PLC did not run the calibration: " + App.Plc.ReadSymbol(PlcFailReason));
                if (DateTime.UtcNow >= giveUpAt)
                    throw new InvalidOperationException("The PLC did not answer Start (" + PlcBusy + " stayed FALSE). "
                        + "Check that the PLC program has mapped GVL_CameraNeedle to its sequence.");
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
            Logger.WriteLog(LogType.Error, "PLC", "CameraNeedle", ex.Message, ex.ToString());
            App.Dialog.ShowError(message, CameraNeedleTab.Title);
        }

        /// <summary>Shows the selected station's taught positions, read from the PLC.</summary>
        private async void ReadPosition()
        {
            if (_isEditing || _following == null)
                return;

            int request = ++_positionRequest;
            int station = SelectedStation;
            double[] values = null;
            bool isTaught = false;
            string problem = string.Empty;

            _hasPosition = false;
            foreach (TextBox box in _boxes)
                box.Text = string.Empty;
            TaughtBox.IsChecked = false;
            ShowStatus();

            if (App.PlcLive.IsLive)
            {
                try
                {
                    isTaught = await Task.Run(() => ReadIsTaught(station));
                    values = await Task.Run(() => ReadTaught(station));
                }
                catch (Exception ex)
                {
                    problem = "The taught positions could not be read from the PLC: " + ex.Message;
                }
            }

            if (request != _positionRequest || _isEditing)
                return;

            PositionProblemText.Text = problem;
            PositionProblemText.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (values != null)
            {
                for (int i = 0; i < _boxes.Length; i++)
                    _boxes[i].Text = Text(values[i]);
                TaughtBox.IsChecked = isTaught;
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

            bool isBusy;
            bool isConnected = App.PlcLive.IsLive;
            bool isMapped = App.PlcLive.TryGet(PlcBusy, out isBusy);
            bool isDone = App.PlcLive.Get<bool>(PlcDone);
            bool isFailed = App.PlcLive.Get<bool>(PlcFailed);
            bool isAuto = App.Machine != null && App.Machine.IsAutoRunning;
            bool isCalibration = App.PlcLive.Get<short>(PlcRunMode) == RunModeCalibration;
            string missing = string.Join(", ", Followed.Keys.Where(App.PlcLive.IsMissing));

            StatusText.Text = string.Empty;
            FailText.Text = string.Empty;
            if (isMapped)
            {
                string state = (App.PlcLive.Get<PlcString80>(PlcState).Text ?? string.Empty).Trim();
                if (state.Length == 0)
                    state = isBusy ? "Running" : isDone ? "Done" : "Ready";
                short pointsOk = App.PlcLive.Get<short>(PlcPointsOk);
                StatusText.Text = isBusy
                    ? "Point " + App.PlcLive.Get<short>(PlcCurrentPoint) + " of " + Points + ": " + state
                        + " (step " + App.PlcLive.Get<short>(PlcStep) + ")   |   " + pointsOk + " points OK"
                    : state + "   |   " + pointsOk + " / " + Points + " points OK";
                if (isFailed)
                    FailText.Text = "Failed: " + (App.PlcLive.Get<PlcString80>(PlcFailReason).Text ?? string.Empty).Trim();
            }

            if (!isConnected)
                FailText.Text = "PLC not connected: " + App.PlcLive.NotLiveReason;
            else if (missing.Length > 0)
                FailText.Text += (FailText.Text.Length > 0 ? "\n" : string.Empty) + "Not in the PLC program yet: " + missing;
            else if (!isMapped)
                StatusText.Text = "Waiting for the PLC";
            StatusText.Visibility = StatusText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            FailText.Visibility = FailText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            AutoHint.Visibility = isMapped && !isBusy && !(isAuto && isCalibration) ? Visibility.Visible : Visibility.Collapsed;

            // A run started before this tab was opened: show its station.
            short running = App.PlcLive.Get<short>(PlcStation);
            if (isBusy && !_isWorking && !_isEditing && running >= 1 && running <= Stations && running != SelectedStation)
                StationBox.SelectedIndex = running - 1;

            // Edit and Save only need the teach table, so they work before the PLC has the run's variables.
            bool isFree = isConnected && !isBusy && !_isWorking;
            EditButton.IsEnabled = isFree && !_isEditing && _hasPosition;
            CancelButton.IsEnabled = _isEditing && !_isWorking;
            SaveButton.IsEnabled = isFree && _isEditing;
            StartButton.IsEnabled = isFree && isMapped && missing.Length == 0 && !_isEditing && _hasPosition && isAuto && isCalibration;
            StopButton.IsEnabled = isConnected && !App.PlcLive.IsMissing(PlcStop);     // always, in case bBusy is not mapped right
            ResetButton.IsEnabled = isFree && isMapped && (isDone || isFailed);
            StationBox.IsEnabled = !_isEditing && !_isWorking && !isBusy;
            TaughtBox.IsEnabled = _isEditing && !_isWorking;
            foreach (TextBox box in _boxes)
                box.IsReadOnly = !_isEditing || _isWorking;
        }

        private static bool ReadBox(TextBox box, string name, out double value)
        {
            string text = box.Text.Trim();
            bool isNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
            if (isNumber && !double.IsNaN(value) && !double.IsInfinity(value))
                return true;

            App.Dialog.ShowWarning(name + " is not a number: \"" + text + "\". Nothing was saved.", CameraNeedleTab.Title);
            box.Focus();
            return false;
        }

        private static string Text(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
