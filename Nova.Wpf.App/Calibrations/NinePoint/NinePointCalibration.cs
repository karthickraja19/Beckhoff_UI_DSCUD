using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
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
    //  9-POINT CALIBRATION
    //
    //  Everything the 9-Point tab does is in this one file:
    //
    //    Edit button   -> unlocks the station's start position so it can be typed.
    //    Cancel button -> throws away what was typed and shows the file again.
    //    Save button   -> writes every station to Data\Calibration\NinePoint.csv,
    //                     then into the PLC's teach table (GVL_CalTeach.aNinePoint).
    //    Start button  -> writes the station to GVL_NinePoint.nStation and presses bStart.
    //    Stop button   -> presses GVL_NinePoint.bStop (ends the run now).
    //    Reset button  -> presses GVL_NinePoint.bReset (clears the last result).
    //
    //  The PLC's NinePoint_Calibration does the whole calibration: its checks, the moves
    //  (Z to the FOV height, X / Y to the start position, then the other eight points),
    //  the vision triggers and the result. This screen only sends the buttons and shows
    //  the 9 points as dots: grey = not reached, outlined = now, green = vision OK,
    //  red = vision NG. A run needs the run mode CALIBRATION and the machine in AUTO.
    //
    //  Where each dot sits: the PLC moves point n by xMove[n] grid steps in X and yMove[n]
    //  in Y from point n-1 (GVL_NinePoint.xMove / yMove). Those two tables are read once
    //  when the tab is shown, and the running sums give each point its column / row.
    //  Under the dots: the PLC's own state text (stStatus.sState) and, in red, its fail
    //  reason (stStatus.sFailReason: a refused Start, an alarm, or Stop).
    //
    //  Every PLC variable name comes from Data\PlcSymbols.json (Calibration.NinePoint
    //  and Calibration.Teach). A blank name means the PLC does not have that variable
    //  yet: the button then says so instead of pretending it worked.
    //
    //  The screen for this class is NinePointView.xaml in the same folder.
    // ======================================================================================

    /// <summary>One station on screen: its start position, as typed.</summary>
    public sealed class NinePointStationOnScreen
    {
        public int Station { get; set; }

        public string Name => "Station " + Station;

        // Kept as text, exactly as typed, so a wrong entry can be reported on Save.
        public string X { get; set; } = "0";

        public string Y { get; set; } = "0";

        public string XChannel { get; set; } = "0";

        public string YChannel { get; set; } = "0";

        public string FovZ { get; set; } = "0";
    }

    /// <summary>One station as it is stored in NinePoint.csv (the PLC's ST_TeachNinePoint; also the shape of the old NinePoint.json).</summary>
    public sealed class NinePointFileStation
    {
        public int Station { get; set; }

        /// <summary>Start position = point 1 of the grid, mm.</summary>
        public double X { get; set; }

        public double Y { get; set; }

        /// <summary>CNC channel of the X axis; 0 = not taught, the PLC refuses Start.</summary>
        public int XChannel { get; set; }

        /// <summary>CNC channel of the Y axis; 0 = not taught.</summary>
        public int YChannel { get; set; }

        /// <summary>The camera Z (focus) height for all nine points, mm.</summary>
        public double FovZ { get; set; }
    }

    /// <summary>The whole old NinePoint.json file: { "Stations": [ ... ] }, read once to make the CSV.</summary>
    public sealed class NinePointFile
    {
        public List<NinePointFileStation> Stations { get; set; } = new List<NinePointFileStation>();
    }

    /// <summary>One dot of the 3 x 3 picture: one point of the PLC's run.</summary>
    public sealed class NinePointDot : ObservableObject
    {
        public NinePointDot(int number, int gridRow, int gridColumn)
        {
            Number = number;
            _gridRow = gridRow;
            _gridColumn = gridColumn;
            _label = number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The PLC's point number, 1..9 (the order the sequence runs them).</summary>
        public int Number { get; }

        private int _gridRow;
        private int _gridColumn;

        /// <summary>0-based row / column of the dot in the picture (from the PLC's xMove / yMove).</summary>
        public int GridRow
        {
            get { return _gridRow; }
            set { SetProperty(ref _gridRow, value); }
        }

        public int GridColumn
        {
            get { return _gridColumn; }
            set { SetProperty(ref _gridColumn, value); }
        }

        private string _label;
        private string _state = "Idle";
        private string _details = string.Empty;

        /// <summary>The PLC's point number, shown in the dot.</summary>
        public string Label
        {
            get { return _label; }
            set { SetProperty(ref _label, value); }
        }

        /// <summary>"Idle", "Current", "OK" or "NG": the screen colours the dot with it.</summary>
        public string State
        {
            get { return _state; }
            set { SetProperty(ref _state, value); }
        }

        /// <summary>Grid place, actual position, offset from point 1 and vision reply, shown when the mouse is over the dot.</summary>
        public string Details
        {
            get { return _details; }
            set { SetProperty(ref _details, value); }
        }
    }

    /// <summary>The 9-Point tab of Config &gt; Calibration: its buttons and its PLC talk.</summary>
    public sealed class NinePointCalibration : ObservableObject, IEditableTab, IActivatableTab
    {
        // ------------------------------------------------------------------
        //  Fixed facts about this calibration
        // ------------------------------------------------------------------

        public const string Title = "9-Point Calibration";
        public const string Icon = "LayoutGrid";

        private const string FileName = "NinePoint.csv";

        /// <summary>What older installs have: read once when there is no CSV, then the CSV is written from it.</summary>
        private const string LegacyFileName = "NinePoint.json";

        /// <summary>Stations shown when the file does not exist yet.</summary>
        private const int StationsWhenNoFile = 4;

        private const int PointCount = 9;

        /// <summary>
        /// Size of one station in the PLC (ST_TeachNinePoint, pack_mode 1, no bTaught):
        /// rX, rY = 8 bytes each, XchannelNo, YchannelNo = 2 bytes each, rFovZ = 8 bytes.
        /// 8 + 8 + 2 + 2 + 8 = 28.
        /// </summary>
        private const int PlcRecordSize = 28;

        /// <summary>How long a button bit is held TRUE in the PLC.</summary>
        private const int ButtonPulseMilliseconds = 200;

        /// <summary>How long to wait for the PLC to confirm it stored the teach table.</summary>
        private const int PlcStoreTimeoutSeconds = 15;


        // ------------------------------------------------------------------
        //  What this class works with
        // ------------------------------------------------------------------

        private readonly TwincatPlcConnection _plc;              // reads / writes PLC variables
        private readonly PlcSubscriptions _plcValues;            // values the PLC pushes to us
        private readonly NinePointSymbols _ninePoint;            // PLC names: GVL_NinePoint
        private readonly CalibrationTeachSymbols _teach;         // PLC names: GVL_CalTeach
        private readonly IDialogService _dialog;                 // message boxes
        private readonly IMachineOrchestrator _machine;          // the machine state, for the AUTO hint
        private readonly string _filePath;                       // ...\Data\Calibration\NinePoint.csv
        private readonly string _legacyFilePath;                 // ...\Data\Calibration\NinePoint.json (older installs)

        private volatile IDisposable _followingPlcStatus;        // not null while the tab is on screen
        private readonly object _readStatusLock = new object();

        // Where each point sits in the 3 x 3 picture, from the PLC's xMove / yMove (read once).
        private volatile GridLayout _layout;                     // null until it has been read

        public NinePointCalibration(
            TwincatPlcConnection plc,
            PlcSubscriptions plcValues,
            CalibrationSymbols plcNames,
            string dataDirectory,
            IDialogService dialog,
            IMachineOrchestrator machine)
        {
            _plc = plc;
            _plcValues = plcValues;
            _ninePoint = plcNames != null && plcNames.NinePoint != null ? plcNames.NinePoint : new NinePointSymbols();
            _teach = plcNames != null && plcNames.Teach != null ? plcNames.Teach : new CalibrationTeachSymbols();
            _dialog = dialog;
            _machine = machine;
            _filePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", FileName);
            _legacyFilePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", LegacyFileName);

            // The nine dots, point 1 .. 9. Until the PLC's grid path is read they stand in point order.
            for (int number = 1; number <= PointCount; number++)
                Dots.Add(new NinePointDot(number, (number - 1) / 3, (number - 1) % 3));

            // The buttons. Each one calls the method of the same name further down.
            EditButton = new RelayCommand(EditButtonPressed);
            CancelButton = new RelayCommand(CancelButtonPressed);
            SaveButton = new AsyncRelayCommand(SaveButtonPressed);
            StartButton = new AsyncRelayCommand(StartButtonPressed);
            StopButton = new AsyncRelayCommand(StopButtonPressed);
            ResetButton = new AsyncRelayCommand(ResetButtonPressed);

            // When the PLC sends a new value, or the PLC connection comes or goes, read the status again.
            _plcValues.ValueChanged += WhenPlcValueChanges;
            _plcValues.LiveChanged += WhenPlcConnectionChanges;

            // The AUTO hint follows the machine state.
            if (_machine != null)
                _machine.OnMachineStatusChanged += WhenMachineStateChanges;

            LoadTableFromFile();
            ShowStatus(new RunStatus());
        }


        // ==================================================================
        //  What the screen shows
        // ==================================================================

        public string Heading => Title;

        /// <summary>Every station. The Station box picks which one is on screen.</summary>
        public ObservableCollection<NinePointStationOnScreen> Stations { get; } = new ObservableCollection<NinePointStationOnScreen>();

        private NinePointStationOnScreen _selectedStation;

        /// <summary>The station on screen, and the one Start runs on.</summary>
        public NinePointStationOnScreen SelectedStation
        {
            get { return _selectedStation; }
            set
            {
                if (SetProperty(ref _selectedStation, value))
                    RefreshButtons();
            }
        }

        /// <summary>The nine dots, one per place of the 3 x 3 grid.</summary>
        public ObservableCollection<NinePointDot> Dots { get; } = new ObservableCollection<NinePointDot>();

        private bool _isEditing;

        /// <summary>True after Edit, until Save or Cancel.</summary>
        public bool IsEditing
        {
            get { return _isEditing; }
            private set
            {
                if (SetProperty(ref _isEditing, value))
                {
                    OnPropertyChanged(nameof(IsLocked));
                    RefreshButtons();
                }
            }
        }

        /// <summary>The opposite of <see cref="IsEditing"/>: the fields are read-only.</summary>
        public bool IsLocked => !IsEditing;

        private string _fileError = string.Empty;

        /// <summary>Why the file could not be read; empty when it was read. Shown in red.</summary>
        public string FileError
        {
            get { return _fileError; }
            private set
            {
                if (SetProperty(ref _fileError, value))
                {
                    OnPropertyChanged(nameof(HasFileError));
                    RefreshButtons();
                }
            }
        }

        public bool HasFileError => FileError.Length > 0;

        private string _statusText = string.Empty;

        /// <summary>Under the dots: the PLC's state text and "n / 9 points Vision OK", or why there is nothing to show.</summary>
        public string StatusText
        {
            get { return _statusText; }
            private set { SetProperty(ref _statusText, value); }
        }

        private string _failText = string.Empty;

        /// <summary>The PLC's stStatus.sFailReason (a refused Start, an alarm of the run, Stop). Shown in red.</summary>
        public string FailText
        {
            get { return _failText; }
            private set
            {
                if (SetProperty(ref _failText, value))
                    OnPropertyChanged(nameof(HasFailText));
            }
        }

        public bool HasFailText => FailText.Length > 0;

        private string _layoutNote = string.Empty;

        /// <summary>Why the dots stand in point order instead of their grid places; empty when the PLC's grid path was read.</summary>
        public string LayoutNote
        {
            get { return _layoutNote; }
            private set { SetProperty(ref _layoutNote, value); }
        }

        /// <summary>The machine is not in AUTO, which a run needs (the PLC refuses Start otherwise).</summary>
        public bool NeedsAuto => _machine != null && !_machine.IsAutoRunning && !_isBusy;

        public string AutoHint => _machine == null
            ? string.Empty
            : "Machine: " + _machine.CurrentStatus + ". A run needs the run mode CALIBRATION and AUTO - turn Manual mode off and press START on the indicator bar.";

        // What the PLC last reported (set by ShowStatus).
        private bool _plcIsLive;
        private bool _isBusy;


        // ==================================================================
        //  The buttons, and when each one can be pressed
        // ==================================================================

        public IRelayCommand EditButton { get; }
        public IRelayCommand CancelButton { get; }
        public IAsyncRelayCommand SaveButton { get; }
        public IAsyncRelayCommand StartButton { get; }
        public IAsyncRelayCommand StopButton { get; }
        public IAsyncRelayCommand ResetButton { get; }

        /// <summary>Edit: the file was read and we are not already editing.</summary>
        public bool CanPressEdit => !IsEditing && !HasFileError;

        /// <summary>Cancel and Save: only while editing.</summary>
        public bool CanPressSave => IsEditing;

        /// <summary>The Station box: not while a run is active.</summary>
        public bool CanPickStation => !_isBusy;

        /// <summary>Start: the PLC has the nine point interface and is connected, no run is active, the table is saved, and a station the PLC serves is picked.</summary>
        public bool CanPressStart =>
            _ninePoint.CanRun
            && _plcIsLive
            && !_isBusy
            && !IsEditing
            && SelectedStation != null
            && SelectedStation.Station <= PlcStationCount();

        /// <summary>Stop: only while a run is active (also one paused by an alarm).</summary>
        public bool CanPressStop => _ninePoint.CanRun && _plcIsLive && _isBusy;

        /// <summary>Reset: the PLC clears the result only while no run is active.</summary>
        public bool CanPressReset => _ninePoint.CanRun && _plcIsLive && !_isBusy;

        /// <summary>Tells the screen to look at every Can... property again.</summary>
        private void RefreshButtons()
        {
            OnPropertyChanged(nameof(CanPressEdit));
            OnPropertyChanged(nameof(CanPressSave));
            OnPropertyChanged(nameof(CanPickStation));
            OnPropertyChanged(nameof(CanPressStart));
            OnPropertyChanged(nameof(CanPressStop));
            OnPropertyChanged(nameof(CanPressReset));
            OnPropertyChanged(nameof(NeedsAuto));
            OnPropertyChanged(nameof(AutoHint));
        }


        // ==================================================================
        //  EDIT button
        // ==================================================================

        private void EditButtonPressed()
        {
            if (!CanPressEdit)
                return;

            IsEditing = true;
        }


        // ==================================================================
        //  CANCEL button
        // ==================================================================

        private void CancelButtonPressed()
        {
            if (!IsEditing)
                return;

            IsEditing = false;
            LoadTableFromFile();
        }


        // ==================================================================
        //  SAVE button  (saves every station, not only the one on screen)
        // ==================================================================

        private async Task SaveButtonPressed()
        {
            if (!IsEditing)
                return;

            // 1. Turn what was typed into numbers. Stop at the first wrong entry.
            List<NinePointFileStation> stations = new List<NinePointFileStation>();
            foreach (NinePointStationOnScreen s in Stations)
            {
                double x, y, fovZ;
                int xChannel, yChannel;
                if (!TryReadNumber(s.X, out x)) { _dialog.ShowError(s.Name + ", Start X: '" + s.X + "' is not a number.", Title); return; }
                if (!TryReadNumber(s.Y, out y)) { _dialog.ShowError(s.Name + ", Start Y: '" + s.Y + "' is not a number.", Title); return; }
                if (!TryReadChannel(s.XChannel, out xChannel)) { _dialog.ShowError(s.Name + ": the X channel must be a whole number, 0 or more (0 = not taught).", Title); return; }
                if (!TryReadChannel(s.YChannel, out yChannel)) { _dialog.ShowError(s.Name + ": the Y channel must be a whole number, 0 or more (0 = not taught).", Title); return; }
                if (!TryReadNumber(s.FovZ, out fovZ)) { _dialog.ShowError(s.Name + ", FOV Z: '" + s.FovZ + "' is not a number.", Title); return; }

                stations.Add(new NinePointFileStation { Station = s.Station, X = x, Y = y, XChannel = xChannel, YChannel = yChannel, FovZ = fovZ });
            }

            // 2. Ask the operator.
            if (!_dialog.Confirm("Save the " + Title + " positions and write them to the PLC?", Title))
                return;

            // 3. Write the file. If this fails we stay in Edit, so nothing typed is lost.
            try
            {
                WriteFile(stations);
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The positions could not be saved: " + ex.Message, Title);
                return;
            }

            IsEditing = false;
            LoadTableFromFile();

            // 4. Write the PLC's teach table.
            if (!PlcSymbolMap.Has(_teach.NinePoint))
            {
                _dialog.ShowWarning("Saved. Not written to the PLC: it has no teach table for this calibration "
                    + "(Calibration.Teach.NinePoint is blank in Data\\" + PlcSymbolMap.FileName + ").", Title);
                return;
            }

            try
            {
                // On a worker thread, so the screen does not freeze while the PLC answers.
                await Task.Run(() => WriteTeachTableToPlc(stations));
                _dialog.ShowInfo("Saved and written to the PLC.", Title);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "PLC", "Calibration",
                    "The NinePoint teach data could not be written to the PLC: " + ex.Message, ex.ToString());
                _dialog.ShowError("Saved, but not written to the PLC: " + ex.Message, Title);
            }
        }


        // ==================================================================
        //  START button
        // ==================================================================

        private async Task StartButtonPressed()
        {
            if (!CanPressStart)
                return;

            int station = SelectedStation.Station;

            // Show the operator what is saved for this station (that is what the PLC uses).
            NinePointFileStation saved;
            try
            {
                saved = ReadFile().FirstOrDefault(s => s.Station == station);
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
                return;
            }

            string savedText = saved != null
                ? " (saved: X " + Short(saved.X) + ", Y " + Short(saved.Y) + ", FOV Z " + Short(saved.FovZ) + " mm)"
                : string.Empty;
            string question = "Start the " + Title + " on Station " + station + "?\n\n"
                + "The PLC moves Z to the FOV height and X / Y to the station's start position" + savedText
                + ", then runs the other eight points.\n\nThe machine will move.";
            if (!_dialog.Confirm(question, Title))
                return;

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();

                    _plc.WriteSymbol(_ninePoint.Station.Trim(), (short)station);
                    PulsePlcBit(_ninePoint.Start);
                    Logger.WriteLog(LogType.Info, "PLC", "NinePoint", "Start on station " + station + ".", string.Empty);

                    // The PLC takes the button within the 200 ms. It is now either running (bBusy),
                    // or it refused (bFailed, with its reason in sFailReason).
                    string status = _ninePoint.Status.Trim();
                    bool busy = Convert.ToBoolean(_plc.ReadSymbol(status + ".bBusy"));
                    bool failed = Convert.ToBoolean(_plc.ReadSymbol(status + ".bFailed"));
                    if (!busy && failed)
                    {
                        string reason = (Convert.ToString(_plc.ReadSymbol(status + ".sFailReason")) ?? string.Empty).Trim();
                        throw new InvalidOperationException("The PLC did not start the calibration: "
                            + (reason.Length > 0 ? reason : "no reason given") + ".");
                    }
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }

            ReadStatusInBackground();
        }


        // ==================================================================
        //  STOP button
        // ==================================================================

        private async Task StopButtonPressed()
        {
            if (!PlcSymbolMap.Has(_ninePoint.Stop))
            {
                _dialog.ShowError("Calibration.NinePoint.Stop is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_ninePoint.Stop);
                    Logger.WriteLog(LogType.Info, "PLC", "NinePoint", "Stop pressed.", string.Empty);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }

            ReadStatusInBackground();
        }


        // ==================================================================
        //  RESET button
        // ==================================================================

        private async Task ResetButtonPressed()
        {
            if (!PlcSymbolMap.Has(_ninePoint.Reset))
            {
                _dialog.ShowError("Calibration.NinePoint.Reset is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_ninePoint.Reset);
                    Logger.WriteLog(LogType.Info, "PLC", "NinePoint", "Reset pressed.", string.Empty);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }

            ReadStatusInBackground();
        }


        // ==================================================================
        //  The tab comes into view / goes out of view
        //  (called by the Calibration page)
        // ==================================================================

        /// <summary>The tab is now on screen: ask the PLC to send stStatus and aPoints[1..9] to us.</summary>
        public void Activate()
        {
            if (_followingPlcStatus == null && _ninePoint.CanRun)
            {
                var symbols = new List<KeyValuePair<string, Type>>();
                symbols.Add(new KeyValuePair<string, Type>(_ninePoint.Status.Trim(), typeof(ST_NinePointStatus)));
                if (PlcSymbolMap.Has(_ninePoint.Points))
                {
                    for (int point = 1; point <= PointCount; point++)
                        symbols.Add(new KeyValuePair<string, Type>(PointSymbol(point), typeof(ST_NinePointPoint)));
                }

                _followingPlcStatus = _plcValues.Follow(symbols);
            }

            ReadStatusInBackground();
        }

        /// <summary>The tab is no longer on screen: stop following the status.</summary>
        public void Deactivate()
        {
            IDisposable following = _followingPlcStatus;
            _followingPlcStatus = null;
            if (following != null)
                following.Dispose();
        }

        /// <summary>Leaving the tab while editing throws the edit away (called by the Calibration page).</summary>
        public void CancelEdit()
        {
            CancelButtonPressed();
        }


        // ==================================================================
        //  What the PLC reports: GVL_NinePoint.stStatus and aPoints[1..9]
        // ==================================================================

        /// <summary>The run status, read from the PLC.</summary>
        private sealed class RunStatus
        {
            public bool IsLive;
            public bool IsBusy;
            public bool IsDone;
            public bool IsFailed;
            public int StepNo;
            public int CurrentPoint;
            public int PointsOk;
            public string State = string.Empty;
            public string FailReason = string.Empty;
            public List<PointStatus> Points = new List<PointStatus>();
        }

        /// <summary>
        /// One point as the PLC reports it (ST_NinePointPoint). NinePoint_Calibration fills only the
        /// actual X / Y, the trigger, the vision answer and Vision OK; nRow / nColumn / rCommandedX / Y stay 0.
        /// </summary>
        private sealed class PointStatus
        {
            public int Number;          // 1..9, the order the sequence runs them
            public double ActualX;
            public double ActualY;
            public bool TriggerSent;
            public bool VisionOk;
            public string VisionReply = string.Empty;

            /// <summary>The PLC has taken the actual X / Y at this point (it does so just before the trigger).</summary>
            public bool IsMeasured => TriggerSent || ActualX != 0 || ActualY != 0;
        }

        /// <summary>Where each point sits in the 3 x 3 picture (index 0 = point 1).</summary>
        private sealed class GridLayout
        {
            public int[] Rows = new int[PointCount];
            public int[] Columns = new int[PointCount];

            /// <summary>Empty when the places come from the PLC's grid path; otherwise why the dots stand in point order.</summary>
            public string Note = string.Empty;

            /// <summary>The PLC could not be read just now: read it again on the next status.</summary>
            public bool TryAgain;

            public static GridLayout InPointOrder(string why)
            {
                var layout = new GridLayout { Note = why };
                for (int i = 0; i < PointCount; i++)
                {
                    layout.Rows[i] = i / 3;
                    layout.Columns[i] = i % 3;
                }
                return layout;
            }
        }

        /// <summary>Called by the PLC connection on its own thread: only start a read, never wait here.</summary>
        private void WhenPlcValueChanges(object sender, string symbol)
        {
            if (_followingPlcStatus == null || string.IsNullOrEmpty(symbol))
                return;

            bool isStatus = PlcSymbolMap.Has(_ninePoint.Status) && string.Equals(symbol, _ninePoint.Status.Trim(), StringComparison.OrdinalIgnoreCase);
            bool isPoint = PlcSymbolMap.Has(_ninePoint.Points) && symbol.StartsWith(_ninePoint.Points.Trim() + "[", StringComparison.OrdinalIgnoreCase);
            if (isStatus || isPoint)
                ReadStatusInBackground();
        }

        private void WhenPlcConnectionChanges(object sender, EventArgs e)
        {
            // The PLC may come back with another program: read its grid path again.
            if (!_plcValues.IsLive)
                _layout = null;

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
                    GridLayout layout;
                    lock (_readStatusLock)
                    {
                        // The grid path is read once, the first time the PLC is there with the tab on screen
                        // (again after the PLC was away: it may have been downloaded). A failed read is tried again.
                        layout = _layout;
                        if (layout == null && _followingPlcStatus != null && _plc.IsConnected)
                        {
                            layout = ReadGridLayoutFromPlc();
                            if (!layout.TryAgain)
                                _layout = layout;
                        }

                        status = ReadStatusFromPlc();
                    }

                    RunOnScreenThread(() =>
                    {
                        if (layout != null)
                            ShowLayout(layout);
                        ShowStatus(status);
                    });
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "PLC", "NinePoint", "The nine point status could not be read: " + ex.Message, ex.ToString());
                }
            });
        }

        /// <summary>Takes the values the PLC last pushed. Not live while the tab is not on screen or the PLC is not there.</summary>
        private RunStatus ReadStatusFromPlc()
        {
            ST_NinePointStatus plcStatus;
            if (_followingPlcStatus == null || !_ninePoint.CanRun || !_plcValues.IsLive
                || !_plcValues.TryGet(_ninePoint.Status.Trim(), out plcStatus))
            {
                return new RunStatus();
            }

            var status = new RunStatus
            {
                IsLive = true,
                IsBusy = plcStatus.bBusy,
                IsDone = plcStatus.bDone,
                IsFailed = plcStatus.bFailed,
                StepNo = plcStatus.nStepNo,
                CurrentPoint = plcStatus.nCurrentPoint,
                PointsOk = plcStatus.nPointsOk,
                State = (plcStatus.sState ?? string.Empty).Trim(),
                FailReason = (plcStatus.sFailReason ?? string.Empty).Trim()
            };

            for (int number = 1; number <= PointCount; number++)
            {
                ST_NinePointPoint p;
                if (PlcSymbolMap.Has(_ninePoint.Points) && _plcValues.TryGet(PointSymbol(number), out p))
                {
                    status.Points.Add(new PointStatus
                    {
                        Number = number,
                        ActualX = p.rActualX,
                        ActualY = p.rActualY,
                        TriggerSent = p.bTriggerSent,
                        VisionOk = p.bVisionOk,
                        VisionReply = (p.sVisionReply ?? string.Empty).Trim()
                    });
                }
                else
                {
                    status.Points.Add(new PointStatus { Number = number });
                }
            }

            return status;
        }

        /// <summary>Puts the status on screen. Runs on the screen thread.</summary>
        private void ShowStatus(RunStatus status)
        {
            _plcIsLive = status.IsLive;
            _isBusy = status.IsLive && status.IsBusy;

            if (!_ninePoint.CanRun)
            {
                StatusText = "Calibration.NinePoint (Station, Start, Stop, Status) is blank in Data\\" + PlcSymbolMap.FileName + ": the PLC has no nine point interface.";
                FailText = string.Empty;
            }
            else if (!status.IsLive)
            {
                StatusText = string.Empty;
                FailText = string.Empty;
            }
            else
            {
                // The PLC's own words for what it is doing ("Ready", "Move X to ...", "Waiting for the vision", "Done - all points OK", "Stopped").
                string state = status.State.Length > 0 ? status.State : "-";
                if (status.IsBusy && status.CurrentPoint >= 1)
                    state = "Point " + status.CurrentPoint + ": " + state + " (step " + status.StepNo + ")";

                StatusText = "PLC: " + state + "   |   " + status.PointsOk + " / " + PointCount + " points Vision OK";

                // sFailReason: why the PLC refused Start or ended the run (bFailed), or the alarm that holds a
                // running calibration (bBusy stays TRUE: after RESET + START on the indicator bar it carries on).
                if (status.FailReason.Length == 0)
                    FailText = string.Empty;
                else if (status.IsFailed)
                    FailText = "Failed: " + status.FailReason;
                else if (status.IsBusy)
                    FailText = "Last alarm of this run: " + status.FailReason + " (RESET, then START on the indicator bar, carries on; Stop ends the run)";
                else
                    FailText = string.Empty;
            }

            ShowDots(status);
            RefreshButtons();
        }

        /// <summary>
        /// Colours each point's dot from what the PLC reports for it. Green = Vision OK, red = triggered but
        /// not OK, outlined = the point being worked on, grey = not reached.
        /// </summary>
        private void ShowDots(RunStatus status)
        {
            int current = status.IsBusy ? status.CurrentPoint : 0;
            PointStatus first = status.Points.FirstOrDefault(p => p.Number == 1 && p.IsMeasured);

            foreach (NinePointDot dot in Dots)
            {
                PointStatus p = status.Points.FirstOrDefault(x => x.Number == dot.Number) ?? new PointStatus { Number = dot.Number };

                if (p.VisionOk) dot.State = "OK";
                else if (p.TriggerSent) dot.State = "NG";
                else if (p.Number == current) dot.State = "Current";
                else dot.State = "Idle";

                string details = "Point " + p.Number + " (row " + (dot.GridRow + 1) + ", column " + (dot.GridColumn + 1) + ")";
                if (!p.IsMeasured && p.Number != current)
                {
                    dot.Details = details + "\nNot reached yet.";
                    continue;
                }

                if (p.IsMeasured)
                {
                    details += "\nActual X " + Short(p.ActualX) + ", Y " + Short(p.ActualY);
                    if (first != null && p.Number != 1)
                        details += "\nFrom point 1: X " + Short(p.ActualX - first.ActualX) + ", Y " + Short(p.ActualY - first.ActualY);
                }

                details += "\nVision: " + (p.VisionOk ? "OK" : p.TriggerSent ? "NG" : "-")
                    + (p.VisionReply.Length > 0 ? " (" + p.VisionReply + ")" : string.Empty);
                dot.Details = details;
            }
        }

        /// <summary>Puts every dot on its place of the 3 x 3 picture. Runs on the screen thread.</summary>
        private void ShowLayout(GridLayout layout)
        {
            foreach (NinePointDot dot in Dots)
            {
                dot.GridRow = layout.Rows[dot.Number - 1];
                dot.GridColumn = layout.Columns[dot.Number - 1];
            }

            LayoutNote = layout.Note;
        }

        /// <summary>
        /// GVL_NinePoint.xMove / yMove: the grid steps from point n-1 to point n. The running sums are the
        /// points' columns (X) and rows (Y). A table that cannot be read, or a path that does not make a 3 x 3
        /// grid with every place used once, leaves the dots in point order and says why. Runs on a worker thread.
        /// </summary>
        private GridLayout ReadGridLayoutFromPlc()
        {
            if (!PlcSymbolMap.Has(_ninePoint.XMove) || !PlcSymbolMap.Has(_ninePoint.YMove))
            {
                return GridLayout.InPointOrder("Dots in point order: Calibration.NinePoint.XMove / YMove is blank in Data\\"
                    + PlcSymbolMap.FileName + ".");
            }

            short[] xMove, yMove;
            try
            {
                xMove = ReadIntArray(_ninePoint.XMove.Trim(), PointCount);
                yMove = ReadIntArray(_ninePoint.YMove.Trim(), PointCount);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "PLC", "NinePoint", "The nine point grid path could not be read: " + ex.Message, ex.ToString());
                GridLayout notRead = GridLayout.InPointOrder("Dots in point order: the grid path could not be read (" + ex.Message + ").");

                // Only a lost connection is tried again. A table the PLC lacks, or of another size, stays so
                // until the PLC goes away and comes back (it may have been downloaded), so it is not read again
                // (and logged again) on every status change.
                notRead.TryAgain = !_plc.IsConnected;
                return notRead;
            }

            var layout = new GridLayout();
            int x = 0, y = 0;
            for (int i = 0; i < PointCount; i++)
            {
                // Point 1 is the start position whatever xMove[1] / yMove[1] say (the PLC adds them to the start too).
                x += xMove[i];
                y += yMove[i];
                layout.Columns[i] = x;
                layout.Rows[i] = y;
            }

            int minColumn = layout.Columns.Min(), minRow = layout.Rows.Min();
            var used = new HashSet<int>();
            for (int i = 0; i < PointCount; i++)
            {
                layout.Columns[i] -= minColumn;
                layout.Rows[i] -= minRow;
                if (layout.Columns[i] > 2 || layout.Rows[i] > 2 || !used.Add(layout.Rows[i] * 3 + layout.Columns[i]))
                {
                    return GridLayout.InPointOrder("Dots in point order: the PLC's grid path (xMove / yMove) is not a 3 x 3 grid with each place once.");
                }
            }

            return layout;
        }

        /// <summary>Reads an ARRAY OF INT of the PLC (2 bytes each), checking its size first.</summary>
        private short[] ReadIntArray(string symbol, int count)
        {
            int? size = _plc.SymbolSize(symbol);
            if (size == null)
                throw new InvalidOperationException(symbol + " is not in the PLC");
            if (size.Value != count * 2)
                throw new InvalidOperationException(symbol + " is " + size.Value + " bytes in the PLC, not " + (count * 2) + " (ARRAY[1.." + count + "] OF INT)");

            byte[] bytes = _plc.ReadBytes(symbol, count * 2);
            var values = new short[count];
            for (int i = 0; i < count; i++)
                values[i] = BitConverter.ToInt16(bytes, i * 2);
            return values;
        }


        // ==================================================================
        //  The file: Data\Calibration\NinePoint.csv
        // ==================================================================

        /// <summary>Reads the file and puts it on screen. A missing file shows 4 empty stations.</summary>
        private void LoadTableFromFile()
        {
            int stationBefore = SelectedStation != null ? SelectedStation.Station : 0;

            List<NinePointFileStation> stations;
            try
            {
                stations = ReadFile();
                FileError = string.Empty;
            }
            catch (Exception ex)
            {
                // Shown in red; Edit stays greyed out so Save can never overwrite a file nobody could see.
                FileError = ex.Message;
                stations = new List<NinePointFileStation>();
            }

            Stations.Clear();
            foreach (NinePointFileStation s in stations)
            {
                Stations.Add(new NinePointStationOnScreen
                {
                    Station = s.Station,
                    X = NumberAsText(s.X),
                    Y = NumberAsText(s.Y),
                    XChannel = s.XChannel.ToString(CultureInfo.InvariantCulture),
                    YChannel = s.YChannel.ToString(CultureInfo.InvariantCulture),
                    FovZ = NumberAsText(s.FovZ)
                });
            }

            SelectedStation = Stations.FirstOrDefault(s => s.Station == stationBefore) ?? Stations.FirstOrDefault();
        }

        private List<NinePointFileStation> ReadFile()
        {
            var empty = new List<NinePointFileStation>();
            for (int station = 1; station <= StationsWhenNoFile; station++)
                empty.Add(new NinePointFileStation { Station = station });

            List<NinePointFileStation> stations;
            if (File.Exists(_filePath))
            {
                stations = new List<NinePointFileStation>();
                foreach (CsvRow row in ReadCsvRows(_filePath, "Station"))
                {
                    stations.Add(new NinePointFileStation
                    {
                        Station = row.Integer("Station"),
                        X = row.Number("X"),
                        Y = row.Number("Y"),
                        XChannel = row.Integer("XChannel"),
                        YChannel = row.Integer("YChannel"),
                        FovZ = row.Number("FovZ")
                    });
                }
            }
            else if (File.Exists(_legacyFilePath))
            {
                // An older install has only NinePoint.json: read it once and write the CSV from it.
                NinePointFile file;
                try
                {
                    file = JsonConvert.DeserializeObject<NinePointFile>(File.ReadAllText(_legacyFilePath));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(_legacyFilePath + " could not be read: " + ex.Message, ex);
                }

                stations = file != null && file.Stations != null ? file.Stations.Where(s => s != null).ToList() : new List<NinePointFileStation>();
                if (stations.Count > 0)
                {
                    try
                    {
                        WriteFile(stations);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        // The values are still used; Save writes the CSV again.
                    }
                }
            }
            else
            {
                return empty;
            }

            if (stations.Count == 0)
                return empty;

            // A station without a number gets its place in the file (1, 2, 3 ...).
            for (int i = 0; i < stations.Count; i++)
            {
                if (stations[i].Station < 1)
                    stations[i].Station = i + 1;
            }

            return stations.OrderBy(s => s.Station).ToList();
        }

        /// <summary>Writes the CSV through a .tmp file, so a power cut never leaves half a file.</summary>
        private void WriteFile(List<NinePointFileStation> stations)
        {
            // NinePoint.csv:  Station,X,Y,XChannel,YChannel,FovZ  (one row per station, numbers with a dot)
            var lines = new List<string> { "Station,X,Y,XChannel,YChannel,FovZ" };
            foreach (NinePointFileStation s in stations)
            {
                lines.Add(string.Join(",",
                    s.Station.ToString(CultureInfo.InvariantCulture),
                    s.X.ToString("R", CultureInfo.InvariantCulture),
                    s.Y.ToString("R", CultureInfo.InvariantCulture),
                    s.XChannel.ToString(CultureInfo.InvariantCulture),
                    s.YChannel.ToString(CultureInfo.InvariantCulture),
                    s.FovZ.ToString("R", CultureInfo.InvariantCulture)));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            string temporary = _filePath + ".tmp";
            File.WriteAllText(temporary, string.Join("\r\n", lines) + "\r\n", Encoding.UTF8);
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            File.Move(temporary, _filePath);
        }

        /// <summary>One data line of NinePoint.csv, read by column name.</summary>
        private sealed class CsvRow
        {
            private readonly string _file;
            private readonly int _line;
            private readonly Dictionary<string, int> _columns;
            private readonly string[] _cells;

            public CsvRow(string file, int line, Dictionary<string, int> columns, string[] cells)
            {
                _file = file;
                _line = line;
                _columns = columns;
                _cells = cells;
            }

            private string Text(string column)
            {
                int index;
                return _columns.TryGetValue(column, out index) && index < _cells.Length ? _cells[index].Trim() : string.Empty;
            }

            /// <summary>A blank cell is 0; anything else must be a number.</summary>
            public double Number(string column)
            {
                string text = Text(column);
                if (text.Length == 0)
                    return 0;

                double value;
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    throw new InvalidOperationException(_file + " line " + _line + ": " + column + " '" + text + "' is not a number.");

                return value;
            }

            /// <summary>A blank cell is 0; anything else must be a whole number.</summary>
            public int Integer(string column)
            {
                string text = Text(column);
                if (text.Length == 0)
                    return 0;

                int value;
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    throw new InvalidOperationException(_file + " line " + _line + ": " + column + " '" + text + "' is not a whole number.");

                return value;
            }
        }

        /// <summary>The data rows of a CSV file under its header line, which must have every <paramref name="required"/> column.</summary>
        private static List<CsvRow> ReadCsvRows(string path, params string[] required)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(path + " could not be read: " + ex.Message, ex);
            }

            var rows = new List<CsvRow>();
            int header = Array.FindIndex(lines, l => !string.IsNullOrWhiteSpace(l));
            if (header < 0)
                return rows;

            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] names = lines[header].Split(',');
            for (int i = 0; i < names.Length; i++)
                columns[names[i].Trim()] = i;

            foreach (string column in required)
            {
                if (!columns.ContainsKey(column))
                    throw new InvalidOperationException(Path.GetFileName(path) + " has no " + column + " column in its header.");
            }

            for (int i = header + 1; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    rows.Add(new CsvRow(Path.GetFileName(path), i + 1, columns, lines[i].Split(',')));
            }

            return rows;
        }


        // ==================================================================
        //  The PLC's teach table: GVL_CalTeach.aNinePoint[1..n]
        // ==================================================================

        /// <summary>Writes every station into the PLC, then asks the PLC to store it. Runs on a worker thread.</summary>
        private void WriteTeachTableToPlc(List<NinePointFileStation> stations)
        {
            CheckPlcIsConnected();

            string table = _teach.NinePoint.Trim();

            // 1. Ask the PLC how big one station and the whole table are.
            int? oneStationSize = _plc.SymbolSize(table + "[1]");
            int? wholeTableSize = _plc.SymbolSize(table);
            if (oneStationSize == null || wholeTableSize == null || oneStationSize.Value < 1)
                throw new InvalidOperationException(table + " is not in the PLC - check Calibration.Teach.NinePoint in Data\\" + PlcSymbolMap.FileName + ".");

            if (oneStationSize.Value != PlcRecordSize)
            {
                throw new InvalidOperationException(table + "[1] is " + oneStationSize.Value + " bytes in the PLC but " + PlcRecordSize
                    + " in the HMI (rX, rY, XchannelNo, YchannelNo, rFovZ, pack_mode 1). The PLC type and the HMI must be changed together.");
            }

            int stationsInPlc = wholeTableSize.Value / oneStationSize.Value;

            // 2. Check every station before writing any of them.
            if (stations.Count == 0)
                throw new InvalidOperationException("the NinePoint file has no station.");

            foreach (NinePointFileStation s in stations)
            {
                if (s.Station < 1 || s.Station > stationsInPlc)
                    throw new InvalidOperationException("station " + s.Station + " is not in the PLC: " + table + " holds stations 1 to " + stationsInPlc + ".");
                if (s.XChannel < 0 || s.XChannel > short.MaxValue || s.YChannel < 0 || s.YChannel > short.MaxValue)
                    throw new InvalidOperationException("station " + s.Station + ": the X / Y channel must be 0 or more.");
            }

            // 3. Write each station as one block of 28 bytes, so the PLC never sees half a station.
            foreach (NinePointFileStation s in stations)
            {
                byte[] bytes = new byte[PlcRecordSize];
                Buffer.BlockCopy(BitConverter.GetBytes(s.X), 0, bytes, 0, 8);                   // rX
                Buffer.BlockCopy(BitConverter.GetBytes(s.Y), 0, bytes, 8, 8);                   // rY
                Buffer.BlockCopy(BitConverter.GetBytes((short)s.XChannel), 0, bytes, 16, 2);    // XchannelNo
                Buffer.BlockCopy(BitConverter.GetBytes((short)s.YChannel), 0, bytes, 18, 2);    // YchannelNo
                Buffer.BlockCopy(BitConverter.GetBytes(s.FovZ), 0, bytes, 20, 8);               // rFovZ

                _plc.WriteBytes(table + "[" + s.Station + "]", bytes);
            }

            // 4. Have the PLC store it (persistent data), so it survives a PLC restart.
            AskPlcToStoreTeachTable();

            Logger.WriteLog(LogType.Info, "PLC", "Calibration",
                "The NinePoint teach data (" + stations.Count + " stations) was written to " + table + " and stored by the PLC.", string.Empty);
        }

        /// <summary>
        /// Sets GVL_CalTeach.bSave and waits for the PLC to answer bSaveDone or bSaveError.
        /// Without a Save name in the symbol map the values stay only in the PLC's memory.
        /// </summary>
        private void AskPlcToStoreTeachTable()
        {
            if (!PlcSymbolMap.Has(_teach.Save))
                return;

            // Clear the old answer first, so it is not taken for this one.
            if (PlcSymbolMap.Has(_teach.SaveDone)) _plc.WriteSymbol(_teach.SaveDone.Trim(), false);
            if (PlcSymbolMap.Has(_teach.SaveError)) _plc.WriteSymbol(_teach.SaveError.Trim(), false);

            _plc.WriteSymbol(_teach.Save.Trim(), true);    // the PLC clears it itself

            if (!PlcSymbolMap.Has(_teach.SaveDone))
                return;

            DateTime giveUpAt = DateTime.UtcNow.AddSeconds(PlcStoreTimeoutSeconds);
            while (DateTime.UtcNow < giveUpAt)
            {
                Thread.Sleep(50);

                if (PlcSymbolMap.Has(_teach.SaveBusy) && ReadPlcBool(_teach.SaveBusy))
                    continue;

                if (PlcSymbolMap.Has(_teach.SaveError) && ReadPlcBool(_teach.SaveError))
                {
                    string errorId = string.Empty;
                    if (PlcSymbolMap.Has(_teach.SaveErrorId))
                        errorId = " (ADS error 0x" + Convert.ToUInt32(_plc.ReadSymbol(_teach.SaveErrorId.Trim())).ToString("X") + ")";

                    throw new InvalidOperationException("the values are in the PLC, but it could not store its persistent data" + errorId + ".");
                }

                if (ReadPlcBool(_teach.SaveDone))
                    return;
            }

            throw new InvalidOperationException("the values are in the PLC, but it did not confirm storing its persistent data within "
                + PlcStoreTimeoutSeconds + " s.");
        }


        // ==================================================================
        //  Small helpers
        // ==================================================================

        /// <summary>Stations 1 .. n the PLC serves (GVL_NinePoint.STATIONS, from the symbol map).</summary>
        private int PlcStationCount()
        {
            return Math.Max(1, _ninePoint.Stations);
        }

        private string PointSymbol(int point)
        {
            return _ninePoint.Points.Trim() + "[" + point + "]";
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

        private bool ReadPlcBool(string symbol)
        {
            return Convert.ToBoolean(_plc.ReadSymbol(symbol.Trim()));
        }

        /// <summary>Accepts "1.5" and the PC's own way of writing numbers (e.g. "1,5"). Blank = 0.</summary>
        private static bool TryReadNumber(string text, out double value)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                value = 0;
                return true;
            }

            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        /// <summary>A CNC channel number: a whole number, 0 (not taught) or more. Blank = 0.</summary>
        private static bool TryReadChannel(string text, out int channel)
        {
            channel = 0;
            double value;
            if (!TryReadNumber(text, out value))
                return false;

            if (value < 0 || value > short.MaxValue || Math.Abs(value - Math.Round(value)) > 1e-9)
                return false;

            channel = (int)Math.Round(value);
            return true;
        }

        private static string NumberAsText(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static string Short(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static void RunOnScreenThread(Action action)
        {
            Application app = Application.Current;
            if (app == null || app.Dispatcher.CheckAccess())
                action();
            else
                app.Dispatcher.BeginInvoke(action);
        }
    }

    /// <summary>
    /// GVL_NinePoint.stStatus, laid out byte for byte as TwinCAT does (not pack_mode 1). 102 bytes:
    /// <code>
    /// nStepNo, nCurrentPoint, nPointsOk : INT;                 0, 2, 4
    /// bBusy, bDone, bFailed : BOOL;                           6, 7, 8
    /// sState : STRING(40);                                    9 (41 bytes)
    /// sFailReason : STRING(50);                               50 (51 bytes) - 101, padded to 102 bytes
    /// </code>
    /// </summary>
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

    /// <summary>
    /// One GVL_NinePoint.aPoints[n], laid out byte for byte as TwinCAT does (not pack_mode 1). NinePoint_Calibration
    /// fills only rActualX / Y, bTriggerSent, bVisionOk and sVisionReply; nRow, nColumn and rCommandedX / Y stay 0. 168 bytes:
    /// <code>
    /// nRow, nColumn : INT;                                    0, 2
    /// rCommandedX, rCommandedY, rActualX, rActualY : LREAL;   8, 16, 24, 32
    /// bTriggerSent, bVisionOk : BOOL;                         40, 41
    /// sVisionReply : STRING(120);                             42 (121 bytes) - padded to 168 bytes
    /// </code>
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Ansi)]
    public struct ST_NinePointPoint
    {
        public short nRow;
        public short nColumn;
        public double rCommandedX;
        public double rCommandedY;
        public double rActualX;
        public double rActualY;
        [MarshalAs(UnmanagedType.I1)] public bool bTriggerSent;
        [MarshalAs(UnmanagedType.I1)] public bool bVisionOk;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 121)] public string sVisionReply;
    }
}
