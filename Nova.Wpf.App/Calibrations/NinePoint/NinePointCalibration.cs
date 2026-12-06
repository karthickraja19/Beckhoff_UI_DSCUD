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

    /// <summary>One dot of the 3 x 3 picture.</summary>
    public sealed class NinePointDot : ObservableObject
    {
        public NinePointDot(int gridRow, int gridColumn)
        {
            GridRow = gridRow;
            GridColumn = gridColumn;
        }

        /// <summary>0-based row / column of the dot in the picture.</summary>
        public int GridRow { get; }

        public int GridColumn { get; }

        private string _label = string.Empty;
        private string _state = "Idle";
        private string _details = string.Empty;

        /// <summary>The PLC's point number at this place; empty until the sequence reaches it.</summary>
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

        /// <summary>Offset, target, actual and vision reply, shown when the mouse is over the dot.</summary>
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

            // The 3 x 3 dots.
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                    Dots.Add(new NinePointDot(row, column));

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

        /// <summary>Under the dots: "n / 9 points Vision OK", or why there is nothing to show.</summary>
        public string StatusText
        {
            get { return _statusText; }
            private set { SetProperty(ref _statusText, value); }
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
            public int CurrentPoint;
            public int PointsOk;
            public List<PointStatus> Points = new List<PointStatus>();
        }

        /// <summary>One point as the PLC reports it (ST_NinePointPoint).</summary>
        private sealed class PointStatus
        {
            public int Number;          // 1..9, the order the sequence runs them
            public int Row;             // 1..3; 0 = not reached in this run
            public int Column;
            public double CommandedX;
            public double CommandedY;
            public double ActualX;
            public double ActualY;
            public bool TriggerSent;
            public bool VisionOk;
            public string VisionReply = string.Empty;

            public bool IsPlanned => Row > 0 && Column > 0;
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
                CurrentPoint = plcStatus.nCurrentPoint,
                PointsOk = plcStatus.nPointsOk
            };

            for (int number = 1; number <= PointCount; number++)
            {
                ST_NinePointPoint p;
                if (PlcSymbolMap.Has(_ninePoint.Points) && _plcValues.TryGet(PointSymbol(number), out p))
                {
                    status.Points.Add(new PointStatus
                    {
                        Number = number,
                        Row = p.nRow,
                        Column = p.nColumn,
                        CommandedX = p.rCommandedX,
                        CommandedY = p.rCommandedY,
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
                StatusText = "Calibration.NinePoint (Station, Start, Stop, Status) is blank in Data\\" + PlcSymbolMap.FileName + ": the PLC has no nine point interface.";
            else if (!status.IsLive)
                StatusText = string.Empty;
            else
                StatusText = status.PointsOk + " / " + PointCount + " points Vision OK";

            ShowDots(status);
            RefreshButtons();
        }

        /// <summary>
        /// Puts each point the PLC has reached on its place of the grid (its nRow / nColumn); a place
        /// no point has reached yet stays grey. Green = the PLC's Vision OK for that point.
        /// </summary>
        private void ShowDots(RunStatus status)
        {
            int current = status.IsBusy ? status.CurrentPoint : 0;
            PointStatus start = status.Points.FirstOrDefault(p => p.Number == 1 && p.IsPlanned);

            foreach (NinePointDot dot in Dots)
            {
                PointStatus p = status.Points.FirstOrDefault(x => x.IsPlanned && x.Row - 1 == dot.GridRow && x.Column - 1 == dot.GridColumn);
                if (p == null)
                {
                    dot.Label = string.Empty;
                    dot.State = "Idle";
                    dot.Details = "Not reached yet.";
                    continue;
                }

                dot.Label = p.Number.ToString(CultureInfo.InvariantCulture);

                if (p.VisionOk) dot.State = "OK";
                else if (p.TriggerSent) dot.State = "NG";
                else if (p.Number == current) dot.State = "Current";
                else dot.State = "Idle";

                bool measured = p.TriggerSent || p.ActualX != 0 || p.ActualY != 0;
                dot.Details = "Point " + p.Number + " (row " + p.Row + ", column " + p.Column + ")"
                    + "\nOffset X " + (start != null ? Short(p.CommandedX - start.CommandedX) : "-")
                    + ", Y " + (start != null ? Short(p.CommandedY - start.CommandedY) : "-")
                    + "\nTarget X " + Short(p.CommandedX) + ", Y " + Short(p.CommandedY)
                    + "\nActual X " + (measured ? Short(p.ActualX) : "-") + ", Y " + (measured ? Short(p.ActualY) : "-")
                    + "\nVision: " + (p.VisionOk ? "OK" : p.TriggerSent ? "NG" : "-")
                    + (p.VisionReply.Length > 0 ? " (" + p.VisionReply + ")" : string.Empty);
            }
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
    /// One GVL_NinePoint.aPoints[n], laid out byte for byte as TwinCAT does (not pack_mode 1). 168 bytes:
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
