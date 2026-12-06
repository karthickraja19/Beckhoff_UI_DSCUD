using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Master.Sequences;
using Newtonsoft.Json;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.ViewModels.Common;
using Nova.Wpf.App.Services.Twincat;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    // ======================================================================================
    //  CAMERA NEEDLE CALIBRATION
    //
    //  Everything the Camera Needle tab does is in this one file:
    //
    //    Edit button   -> unlocks the table so the positions can be typed.
    //    Cancel button -> throws away what was typed and shows the file again.
    //    Save button   -> writes every station to Data\Calibration\CameraNeedle.csv,
    //                     then into the PLC's teach table (GVL_CalTeach.aCameraNeedle).
    //    Start button  -> tells the PLC's calibration manager "run calibration 4 on station n".
    //    Abort button  -> tells the PLC's calibration manager to stop.
    //    Reset button  -> tells the PLC's calibration manager to clear Done / Error.
    //
    //  Each station has 9 points. A point is a glue position (where the needle puts the
    //  dot) and a vision position (where the camera looks at that dot).
    //
    //  The PLC does the real work (moves, dispensing, vision, result). This screen only
    //  sends the buttons and shows what the PLC answers.
    //
    //  Every PLC variable name comes from Data\PlcSymbols.json (section Calibration).
    //  A blank name there means the PLC does not have that variable yet: the button
    //  then says so instead of pretending it worked.
    //
    //  The screen for this class is CameraNeedleView.xaml in the same folder.
    // ======================================================================================

    /// <summary>One row of the table on screen: one of the 9 points of a station.</summary>
    public sealed class CameraNeedleRow
    {
        public int Point { get; set; }

        // Kept as text, exactly as typed, so a wrong entry can be reported on Save.
        public string GlueX { get; set; } = "0";

        public string GlueY { get; set; } = "0";

        public string VisionX { get; set; } = "0";

        public string VisionY { get; set; } = "0";
    }

    /// <summary>One station on screen: its Taught tick and its 9 rows.</summary>
    public sealed class CameraNeedleStationOnScreen
    {
        public int Station { get; set; }

        public string Name => "Station " + Station;

        public bool Taught { get; set; }

        public ObservableCollection<CameraNeedleRow> Rows { get; } = new ObservableCollection<CameraNeedleRow>();
    }

    /// <summary>One named X / Y position of a station (a CameraNeedle.csv row; also the shape of the old CameraNeedle.json).</summary>
    public sealed class CameraNeedleFilePoint
    {
        public string Name { get; set; } = string.Empty;

        public double X { get; set; }

        public double Y { get; set; }
    }

    /// <summary>One station as it is stored in CameraNeedle.csv (also the shape of the old CameraNeedle.json).</summary>
    public sealed class CameraNeedleFileStation
    {
        public int Station { get; set; }

        public bool Taught { get; set; }

        /// <summary>Where the needle dispenses the dots: the PLC's aGlue[1..9].</summary>
        public List<CameraNeedleFilePoint> Glue { get; set; } = new List<CameraNeedleFilePoint>();

        /// <summary>Where the camera looks at the dots: the PLC's aVision[1..9].</summary>
        public List<CameraNeedleFilePoint> Vision { get; set; } = new List<CameraNeedleFilePoint>();
    }

    /// <summary>The whole old CameraNeedle.json file: { "Stations": [ ... ] }, read once to make the CSV.</summary>
    public sealed class CameraNeedleFile
    {
        public List<CameraNeedleFileStation> Stations { get; set; } = new List<CameraNeedleFileStation>();
    }

    /// <summary>The Camera Needle tab of Config &gt; Calibration: its buttons and its PLC talk.</summary>
    public sealed class CameraNeedleCalibration : ObservableObject, IEditableTab, IActivatableTab
    {
        // ------------------------------------------------------------------
        //  Fixed facts about this calibration
        // ------------------------------------------------------------------

        public const string Title = "Camera Needle Calibration";
        public const string Icon = "Camera";

        /// <summary>The PLC's number for this calibration (E_Calibration.CameraNeedle).</summary>
        private const short CalibrationNumber = 4;

        private const string FileName = "CameraNeedle.csv";

        /// <summary>What older installs have: read once when there is no CSV, then the CSV is written from it.</summary>
        private const string LegacyFileName = "CameraNeedle.json";

        /// <summary>Stations shown when the file does not exist yet.</summary>
        private const int StationsWhenNoFile = 4;

        /// <summary>Points per station (the PLC's aGlue[1..9] and aVision[1..9]).</summary>
        private const int PointsPerStation = 9;

        /// <summary>
        /// Size of one station in the PLC (ST_TeachCameraNeedle, pack_mode 1):
        /// bTaught = 1 byte, then 9 glue points and 9 vision points, each rX, rY = 8 bytes.
        /// 1 + 9 * 16 + 9 * 16 = 289.
        /// </summary>
        private const int PlcRecordSize = 1 + PointsPerStation * 16 + PointsPerStation * 16;

        /// <summary>How long a button bit is held TRUE in the PLC.</summary>
        private const int ButtonPulseMilliseconds = 200;

        /// <summary>How long to wait for the PLC to confirm it stored the teach table.</summary>
        private const int PlcStoreTimeoutSeconds = 15;


        // ------------------------------------------------------------------
        //  What this class works with
        // ------------------------------------------------------------------

        private readonly TwincatPlcConnection _plc;              // reads / writes PLC variables
        private readonly PlcSubscriptions _plcValues;            // values the PLC pushes to us
        private readonly CalibrationManagerSymbols _manager;     // PLC names: GVL_Calibration
        private readonly CalibrationTeachSymbols _teach;         // PLC names: GVL_CalTeach
        private readonly IDialogService _dialog;                 // message boxes
        private readonly FiveAxisCalibration _fiveAxis;          // to refuse Start while 5-axis runs
        private readonly string _filePath;                       // ...\Data\Calibration\CameraNeedle.csv
        private readonly string _legacyFilePath;                 // ...\Data\Calibration\CameraNeedle.json (older installs)

        private volatile IDisposable _followingPlcStatus;        // not null while the tab is on screen
        private readonly object _readStatusLock = new object();

        public CameraNeedleCalibration(
            TwincatPlcConnection plc,
            PlcSubscriptions plcValues,
            CalibrationSymbols plcNames,
            string dataDirectory,
            IDialogService dialog,
            FiveAxisCalibration fiveAxis)
        {
            _plc = plc;
            _plcValues = plcValues;
            _manager = plcNames != null && plcNames.Manager != null ? plcNames.Manager : new CalibrationManagerSymbols();
            _teach = plcNames != null && plcNames.Teach != null ? plcNames.Teach : new CalibrationTeachSymbols();
            _dialog = dialog;
            _fiveAxis = fiveAxis;
            _filePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", FileName);
            _legacyFilePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", LegacyFileName);

            // The buttons. Each one calls the method of the same name further down.
            EditButton = new RelayCommand(EditButtonPressed);
            CancelButton = new RelayCommand(CancelButtonPressed);
            SaveButton = new AsyncRelayCommand(SaveButtonPressed);
            StartButton = new AsyncRelayCommand(StartButtonPressed);
            AbortButton = new AsyncRelayCommand(AbortButtonPressed);
            ResetButton = new AsyncRelayCommand(ResetButtonPressed);

            // When the PLC sends a new value, or the PLC connection comes or goes,
            // read the calibration manager's status again.
            _plcValues.ValueChanged += WhenPlcValueChanges;
            _plcValues.LiveChanged += WhenPlcConnectionChanges;

            // Start must be greyed out while the 5-axis calibration runs.
            if (_fiveAxis != null)
                _fiveAxis.Changed += WhenFiveAxisChanges;

            LoadTableFromFile();
            ShowStatus(new ManagerStatus { NotLiveReason = "Waiting for the PLC." });
        }


        // ==================================================================
        //  What the screen shows
        // ==================================================================

        public string Heading => Title;

        /// <summary>Every station, each with its 9 rows. The Station box picks which one is on screen.</summary>
        public ObservableCollection<CameraNeedleStationOnScreen> Stations { get; } = new ObservableCollection<CameraNeedleStationOnScreen>();

        private CameraNeedleStationOnScreen _selectedStation;

        /// <summary>The station on screen, and the one Start runs on.</summary>
        public CameraNeedleStationOnScreen SelectedStation
        {
            get { return _selectedStation; }
            set
            {
                if (SetProperty(ref _selectedStation, value))
                    RefreshButtons();
            }
        }

        private bool _isEditing;

        /// <summary>True after Edit, until Save or Cancel. The table can only be typed in while this is true.</summary>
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

        /// <summary>The opposite of <see cref="IsEditing"/>: the table cells are read-only.</summary>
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

        /// <summary>The line at the bottom: what the PLC's calibration manager says.</summary>
        public string StatusText
        {
            get { return _statusText; }
            private set { SetProperty(ref _statusText, value); }
        }

        private string _statusColour = "Offline";

        /// <summary>"Offline", "Idle", "Running", "Done" or "Error": the screen picks the text colour from it.</summary>
        public string StatusColour
        {
            get { return _statusColour; }
            private set { SetProperty(ref _statusColour, value); }
        }

        // What the PLC last reported (set by ShowStatus).
        private bool _plcIsLive;
        private bool _managerIsBusy;


        // ==================================================================
        //  The buttons, and when each one can be pressed
        // ==================================================================

        public IRelayCommand EditButton { get; }
        public IRelayCommand CancelButton { get; }
        public IAsyncRelayCommand SaveButton { get; }
        public IAsyncRelayCommand StartButton { get; }
        public IAsyncRelayCommand AbortButton { get; }
        public IAsyncRelayCommand ResetButton { get; }

        /// <summary>Edit: the file was read and we are not already editing.</summary>
        public bool CanPressEdit => !IsEditing && !HasFileError;

        /// <summary>Cancel and Save: only while editing.</summary>
        public bool CanPressSave => IsEditing;

        /// <summary>
        /// Start: the PLC has a calibration manager and is connected, no calibration is
        /// running (this one, Needle Module, or the 5-axis), the table is saved, and a
        /// station is picked.
        /// </summary>
        public bool CanPressStart =>
            ManagerIsInSymbolMap()
            && _plcIsLive
            && !_managerIsBusy
            && !FiveAxisIsRunning()
            && !IsEditing
            && SelectedStation != null;

        /// <summary>Abort: only while the PLC's calibration manager is running something.</summary>
        public bool CanPressAbort => _managerIsBusy;

        /// <summary>Reset: whenever the PLC is connected.</summary>
        public bool CanPressReset => _plcIsLive;

        /// <summary>Tells the screen to look at every Can... property again.</summary>
        private void RefreshButtons()
        {
            OnPropertyChanged(nameof(CanPressEdit));
            OnPropertyChanged(nameof(CanPressSave));
            OnPropertyChanged(nameof(CanPressStart));
            OnPropertyChanged(nameof(CanPressAbort));
            OnPropertyChanged(nameof(CanPressReset));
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
            List<CameraNeedleFileStation> stations = new List<CameraNeedleFileStation>();
            foreach (CameraNeedleStationOnScreen station in Stations)
            {
                var fileStation = new CameraNeedleFileStation { Station = station.Station, Taught = station.Taught };

                foreach (CameraNeedleRow row in station.Rows)
                {
                    string where = station.Name + ", point " + row.Point;
                    double glueX, glueY, visionX, visionY;
                    if (!TryReadNumber(row.GlueX, out glueX)) { _dialog.ShowError(where + ", Glue X: '" + row.GlueX + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.GlueY, out glueY)) { _dialog.ShowError(where + ", Glue Y: '" + row.GlueY + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.VisionX, out visionX)) { _dialog.ShowError(where + ", Vision X: '" + row.VisionX + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.VisionY, out visionY)) { _dialog.ShowError(where + ", Vision Y: '" + row.VisionY + "' is not a number.", Title); return; }

                    fileStation.Glue.Add(new CameraNeedleFilePoint { Name = "glue" + row.Point, X = glueX, Y = glueY });
                    fileStation.Vision.Add(new CameraNeedleFilePoint { Name = "vision" + row.Point, X = visionX, Y = visionY });
                }

                stations.Add(fileStation);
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
            if (!PlcSymbolMap.Has(_teach.CameraNeedle))
            {
                _dialog.ShowWarning("Saved. Not written to the PLC: it has no teach table for this calibration "
                    + "(Calibration.Teach.CameraNeedle is blank in Data\\" + PlcSymbolMap.FileName + ").", Title);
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
                    "The CameraNeedle teach data could not be written to the PLC: " + ex.Message, ex.ToString());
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
            if (!_dialog.Confirm("Start the " + Title + " on Station " + station + "? The machine will move.", Title))
                return;

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();

                    if (FiveAxisIsRunning())
                        throw new InvalidOperationException("The 5 axis calibration is running. Stop it first.");

                    // Tell the manager which calibration and which station, then press its Start.
                    _plc.WriteSymbol(_manager.Select.Trim(), CalibrationNumber);
                    _plc.WriteSymbol(_manager.Station.Trim(), (short)station);
                    PulsePlcBit(_manager.Start);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }
        }


        // ==================================================================
        //  ABORT button
        // ==================================================================

        private async Task AbortButtonPressed()
        {
            if (!PlcSymbolMap.Has(_manager.Abort))
            {
                _dialog.ShowError("Calibration.Manager.Abort is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_manager.Abort);
                });
            }
            catch (Exception ex)
            {
                _dialog.ShowError(ex.Message, Title);
            }
        }


        // ==================================================================
        //  RESET button
        // ==================================================================

        private async Task ResetButtonPressed()
        {
            if (!PlcSymbolMap.Has(_manager.Reset))
            {
                _dialog.ShowError("Calibration.Manager.Reset is blank in Data\\" + PlcSymbolMap.FileName + ".", Title);
                return;
            }

            try
            {
                await Task.Run(() =>
                {
                    CheckPlcIsConnected();
                    PulsePlcBit(_manager.Reset);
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

        /// <summary>The tab is now on screen: ask the PLC to send the manager's status to us.</summary>
        public void Activate()
        {
            if (_followingPlcStatus == null)
            {
                var symbols = new List<KeyValuePair<string, Type>>
                {
                    new KeyValuePair<string, Type>(Trimmed(_manager.Busy), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_manager.Done), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_manager.Error), typeof(bool)),
                    new KeyValuePair<string, Type>(Trimmed(_manager.Active), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_manager.ActiveStation), typeof(short)),
                    new KeyValuePair<string, Type>(Trimmed(_manager.Step), typeof(short)),
                };

                // Blank names are skipped by Follow.
                _followingPlcStatus = _plcValues.Follow(symbols);
            }

            ReadStatusInBackground();
        }

        /// <summary>The tab is no longer on screen: stop following the manager's status.</summary>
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
        //  The PLC's calibration manager status
        // ==================================================================

        /// <summary>What the manager reports, read from the PLC.</summary>
        private sealed class ManagerStatus
        {
            public bool IsLive;
            public string NotLiveReason = string.Empty;
            public bool IsBusy;
            public bool IsDone;
            public bool IsError;
            public int Calibration;     // which calibration runs or ran last (0 = none)
            public int Station;
            public int Step;
            public string Message = string.Empty;
        }

        /// <summary>Called by the PLC connection on its own thread: only start a read, never wait here.</summary>
        private void WhenPlcValueChanges(object sender, string symbol)
        {
            if (_followingPlcStatus == null)
                return;

            if (IsSame(symbol, _manager.Busy) || IsSame(symbol, _manager.Done) || IsSame(symbol, _manager.Error)
                || IsSame(symbol, _manager.Active) || IsSame(symbol, _manager.ActiveStation) || IsSame(symbol, _manager.Step))
            {
                ReadStatusInBackground();
            }
        }

        private void WhenPlcConnectionChanges(object sender, EventArgs e)
        {
            ReadStatusInBackground();
        }

        private void WhenFiveAxisChanges(object sender, EventArgs e)
        {
            RunOnScreenThread(RefreshButtons);
        }

        private void ReadStatusInBackground()
        {
            Task.Run(() =>
            {
                try
                {
                    ManagerStatus status;
                    lock (_readStatusLock)
                    {
                        status = _followingPlcStatus != null
                            ? ReadStatusFromPlc()
                            : new ManagerStatus { NotLiveReason = "Waiting for the PLC." };
                    }

                    RunOnScreenThread(() => ShowStatus(status));
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "PLC", "Calibration",
                        "The Camera Needle calibration status could not be read: " + ex.Message, ex.ToString());
                }
            });
        }

        /// <summary>Reads the manager's status. Runs on a worker thread.</summary>
        private ManagerStatus ReadStatusFromPlc()
        {
            if (!_plcValues.IsLive)
                return new ManagerStatus { NotLiveReason = _plcValues.NotLiveReason ?? "PLC not connected" };

            var status = new ManagerStatus();
            status.IsLive = true;
            status.IsBusy = _plcValues.Get<bool>(Trimmed(_manager.Busy));
            status.IsDone = _plcValues.Get<bool>(Trimmed(_manager.Done));
            status.IsError = _plcValues.Get<bool>(Trimmed(_manager.Error));
            status.Calibration = _plcValues.Get<short>(Trimmed(_manager.Active));
            status.Station = _plcValues.Get<short>(Trimmed(_manager.ActiveStation));
            status.Step = _plcValues.Get<short>(Trimmed(_manager.Step));

            // The message is text, so it is read once each time the status changes.
            if (PlcSymbolMap.Has(_manager.Message))
            {
                try
                {
                    status.Message = (Convert.ToString(_plc.ReadSymbol(_manager.Message.Trim())) ?? string.Empty).Trim();
                }
                catch (Exception)
                {
                    status.Message = string.Empty;
                }
            }

            return status;
        }

        /// <summary>Puts the status on screen. Runs on the screen thread.</summary>
        private void ShowStatus(ManagerStatus status)
        {
            if (!ManagerIsInSymbolMap())
            {
                _plcIsLive = false;
                _managerIsBusy = false;
                StatusColour = "Offline";
                StatusText = "Calibration.Manager (Select, Station, Start) is blank in Data\\" + PlcSymbolMap.FileName
                    + ": the PLC has no calibration manager.";
                RefreshButtons();
                return;
            }

            _plcIsLive = status.IsLive;
            _managerIsBusy = status.IsLive && status.IsBusy;

            if (!status.IsLive)
            {
                StatusColour = "Offline";
                StatusText = status.NotLiveReason.Length > 0 ? status.NotLiveReason : "Waiting for the PLC.";
                RefreshButtons();
                return;
            }

            if (status.IsBusy) StatusColour = "Running";
            else if (status.IsError) StatusColour = "Error";
            else if (status.IsDone) StatusColour = "Done";
            else StatusColour = "Idle";

            // e.g. "Camera Needle, Station 2, step 40: Dispensing dot 3"
            string what = string.Empty;
            if (status.Calibration >= 1)
            {
                what = CalibrationName(status.Calibration) + ", Station " + status.Station;
                if (status.IsBusy)
                    what = what + ", step " + status.Step;
            }

            if (what.Length == 0 && status.Message.Length == 0) StatusText = "No calibration is running.";
            else if (status.Message.Length == 0) StatusText = what;
            else if (what.Length == 0) StatusText = status.Message;
            else StatusText = what + ": " + status.Message;

            RefreshButtons();
        }

        /// <summary>The manager runs other calibrations too; this names the one it reports.</summary>
        private static string CalibrationName(int number)
        {
            if (number == 1) return "9-Point";
            if (number == 2) return "5-Axis";
            if (number == 3) return "Needle Module";
            if (number == 4) return "Camera Needle";
            return "Calibration " + number;
        }


        // ==================================================================
        //  The file: Data\Calibration\CameraNeedle.csv
        // ==================================================================

        /// <summary>Reads the file and puts it on screen. A missing file shows 4 empty stations.</summary>
        private void LoadTableFromFile()
        {
            int stationBefore = SelectedStation != null ? SelectedStation.Station : 0;

            List<CameraNeedleFileStation> stations;
            try
            {
                stations = ReadFile();
                FileError = string.Empty;
            }
            catch (Exception ex)
            {
                // Shown in red; Edit stays greyed out so Save can never overwrite a file nobody could see.
                FileError = ex.Message;
                stations = new List<CameraNeedleFileStation>();
            }

            Stations.Clear();
            foreach (CameraNeedleFileStation s in stations)
            {
                var onScreen = new CameraNeedleStationOnScreen { Station = s.Station, Taught = s.Taught };
                for (int i = 0; i < PointsPerStation; i++)
                {
                    onScreen.Rows.Add(new CameraNeedleRow
                    {
                        Point = i + 1,
                        GlueX = NumberAsText(s.Glue[i].X),
                        GlueY = NumberAsText(s.Glue[i].Y),
                        VisionX = NumberAsText(s.Vision[i].X),
                        VisionY = NumberAsText(s.Vision[i].Y)
                    });
                }

                Stations.Add(onScreen);
            }

            SelectedStation = Stations.FirstOrDefault(s => s.Station == stationBefore) ?? Stations.FirstOrDefault();
        }

        /// <summary>The stations in the file, each with exactly 9 glue and 9 vision points.</summary>
        private List<CameraNeedleFileStation> ReadFile()
        {
            List<CameraNeedleFileStation> stations = new List<CameraNeedleFileStation>();

            if (File.Exists(_filePath))
            {
                // A row is one point: its station, the station's Taught (read from the station's first row),
                // Group (Glue or Vision), the point's name and X / Y.
                foreach (CsvRow row in ReadCsvRows(_filePath, "Station", "Group"))
                {
                    int number = row.Integer("Station");
                    CameraNeedleFileStation station = stations.FirstOrDefault(s => s.Station == number);
                    if (station == null)
                    {
                        station = new CameraNeedleFileStation { Station = number, Taught = row.Flag("Taught") };
                        stations.Add(station);
                    }

                    string group = row.Group();
                    if (group.Length == 0)
                        continue;

                    var point = new CameraNeedleFilePoint { Name = row.Point(), X = row.Number("X"), Y = row.Number("Y") };
                    if (group.Equals("Glue", StringComparison.OrdinalIgnoreCase))
                        station.Glue.Add(point);
                    else if (group.Equals("Vision", StringComparison.OrdinalIgnoreCase))
                        station.Vision.Add(point);
                    else
                        throw row.Error("Group '" + group + "' is not Glue or Vision.");
                }
            }
            else if (File.Exists(_legacyFilePath))
            {
                // An older install has only CameraNeedle.json: read it once and write the CSV from it.
                CameraNeedleFile file;
                try
                {
                    file = JsonConvert.DeserializeObject<CameraNeedleFile>(File.ReadAllText(_legacyFilePath));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(_legacyFilePath + " could not be read: " + ex.Message, ex);
                }

                if (file != null && file.Stations != null)
                    stations = file.Stations.Where(s => s != null).ToList();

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

            if (stations.Count == 0)
            {
                for (int station = 1; station <= StationsWhenNoFile; station++)
                    stations.Add(new CameraNeedleFileStation { Station = station });
            }

            for (int i = 0; i < stations.Count; i++)
            {
                // A station without a number gets its place in the file (1, 2, 3 ...).
                if (stations[i].Station < 1)
                    stations[i].Station = i + 1;

                // Exactly 9 glue and 9 vision points, named glue1..glue9 / vision1..vision9 when the file gives no name.
                stations[i].Glue = NinePoints(stations[i].Glue, "glue");
                stations[i].Vision = NinePoints(stations[i].Vision, "vision");
            }

            return stations.OrderBy(s => s.Station).ToList();
        }

        private static List<CameraNeedleFilePoint> NinePoints(List<CameraNeedleFilePoint> fromFile, string namePrefix)
        {
            var points = new List<CameraNeedleFilePoint>();
            for (int i = 0; i < PointsPerStation; i++)
            {
                CameraNeedleFilePoint point = fromFile != null && i < fromFile.Count && fromFile[i] != null ? fromFile[i] : new CameraNeedleFilePoint();
                if (string.IsNullOrWhiteSpace(point.Name))
                    point.Name = namePrefix + (i + 1);
                points.Add(point);
            }

            return points;
        }

        /// <summary>Writes the CSV through a .tmp file, so a power cut never leaves half a file.</summary>
        private void WriteFile(List<CameraNeedleFileStation> stations)
        {
            // CameraNeedle.csv:  Station,Taught,Group,Point,X,Y  (one row per point, Group = Glue or Vision, numbers with a dot;
            // every row repeats its station's Taught, a station with no points is one row with Group blank)
            var lines = new List<string> { "Station,Taught,Group,Point,X,Y" };
            foreach (CameraNeedleFileStation s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                string taught = s.Taught ? "TRUE" : "FALSE";
                int before = lines.Count;
                foreach (CameraNeedleFilePoint p in s.Glue ?? new List<CameraNeedleFilePoint>())
                    lines.Add(PointLine(station, taught, "Glue", p));
                foreach (CameraNeedleFilePoint p in s.Vision ?? new List<CameraNeedleFilePoint>())
                    lines.Add(PointLine(station, taught, "Vision", p));

                if (lines.Count == before)
                    lines.Add(station + "," + taught + ",,,,");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            string temporary = _filePath + ".tmp";
            File.WriteAllText(temporary, string.Join("\r\n", lines) + "\r\n", Encoding.UTF8);
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            File.Move(temporary, _filePath);
        }

        private static string PointLine(string station, string taught, string group, CameraNeedleFilePoint p)
        {
            // The point names are glue1 .. vision9, so they never need quoting; a comma would be taken out.
            string name = (p.Name ?? string.Empty).Replace(",", " ").Replace("\"", string.Empty);
            return string.Join(",", station, taught, group, name,
                p.X.ToString("R", CultureInfo.InvariantCulture), p.Y.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>One data line of CameraNeedle.csv, read by column name.</summary>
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

            public InvalidOperationException Error(string message)
            {
                return new InvalidOperationException(_file + " line " + _line + ": " + message);
            }

            private string Text(string column)
            {
                int index;
                return _columns.TryGetValue(column, out index) && index < _cells.Length ? _cells[index].Trim() : string.Empty;
            }

            public string Group()
            {
                return Text("Group");
            }

            public string Point()
            {
                return Text("Point");
            }

            /// <summary>A blank cell is 0; anything else must be a number.</summary>
            public double Number(string column)
            {
                string text = Text(column);
                if (text.Length == 0)
                    return 0;

                double value;
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    throw Error(column + " '" + text + "' is not a number.");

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
                    throw Error(column + " '" + text + "' is not a whole number.");

                return value;
            }

            /// <summary>TRUE / FALSE, 1 / 0 or yes / no; blank is false.</summary>
            public bool Flag(string column)
            {
                string text = Text(column);
                if (text.Length == 0)
                    return false;

                bool value;
                if (bool.TryParse(text, out value))
                    return value;
                if (text == "1" || text.Equals("yes", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (text == "0" || text.Equals("no", StringComparison.OrdinalIgnoreCase))
                    return false;

                throw Error(column + " '" + text + "' is not TRUE or FALSE.");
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
        //  The PLC's teach table: GVL_CalTeach.aCameraNeedle[1..n]
        // ==================================================================

        /// <summary>Writes every station into the PLC, then asks the PLC to store it. Runs on a worker thread.</summary>
        private void WriteTeachTableToPlc(List<CameraNeedleFileStation> stations)
        {
            CheckPlcIsConnected();

            string table = _teach.CameraNeedle.Trim();

            // 1. Ask the PLC how big one station and the whole table are.
            int? oneStationSize = _plc.SymbolSize(table + "[1]");
            int? wholeTableSize = _plc.SymbolSize(table);
            if (oneStationSize == null || wholeTableSize == null || oneStationSize.Value < 1)
                throw new InvalidOperationException(table + " is not in the PLC - check Calibration.Teach.CameraNeedle in Data\\" + PlcSymbolMap.FileName + ".");

            if (oneStationSize.Value != PlcRecordSize)
            {
                throw new InvalidOperationException(table + "[1] is " + oneStationSize.Value + " bytes in the PLC but " + PlcRecordSize
                    + " in the HMI (bTaught, aGlue[1..9], aVision[1..9] OF (rX, rY), pack_mode 1). The PLC type and the HMI must be changed together.");
            }

            int stationsInPlc = wholeTableSize.Value / oneStationSize.Value;

            // 2. Check every station before writing any of them.
            if (stations.Count == 0)
                throw new InvalidOperationException("the CameraNeedle file has no station.");

            foreach (CameraNeedleFileStation s in stations)
            {
                if (s.Station < 1 || s.Station > stationsInPlc)
                    throw new InvalidOperationException("station " + s.Station + " is not in the PLC: " + table + " holds stations 1 to " + stationsInPlc + ".");
            }

            // 3. Write each station as one block of 289 bytes, so the PLC never sees half a station.
            foreach (CameraNeedleFileStation s in stations)
            {
                byte[] bytes = new byte[PlcRecordSize];
                bytes[0] = s.Taught ? (byte)1 : (byte)0;                                   // bTaught

                int place = 1;
                foreach (CameraNeedleFilePoint p in s.Glue)                                // aGlue[1..9]
                {
                    Buffer.BlockCopy(BitConverter.GetBytes(p.X), 0, bytes, place, 8); place += 8;
                    Buffer.BlockCopy(BitConverter.GetBytes(p.Y), 0, bytes, place, 8); place += 8;
                }
                foreach (CameraNeedleFilePoint p in s.Vision)                              // aVision[1..9]
                {
                    Buffer.BlockCopy(BitConverter.GetBytes(p.X), 0, bytes, place, 8); place += 8;
                    Buffer.BlockCopy(BitConverter.GetBytes(p.Y), 0, bytes, place, 8); place += 8;
                }

                _plc.WriteBytes(table + "[" + s.Station + "]", bytes);
            }

            // 4. Have the PLC store it (persistent data), so it survives a PLC restart.
            AskPlcToStoreTeachTable();

            Logger.WriteLog(LogType.Info, "PLC", "Calibration",
                "The CameraNeedle teach data (" + stations.Count + " stations) was written to " + table + " and stored by the PLC.", string.Empty);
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

        /// <summary>True when the symbol map names the manager's Select, Station and Start.</summary>
        private bool ManagerIsInSymbolMap()
        {
            return PlcSymbolMap.Has(_manager.Select) && PlcSymbolMap.Has(_manager.Station) && PlcSymbolMap.Has(_manager.Start);
        }

        private bool FiveAxisIsRunning()
        {
            return _fiveAxis != null && _fiveAxis.IsRunning;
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

        private static string Trimmed(string symbol)
        {
            return (symbol ?? string.Empty).Trim();
        }

        private static bool IsSame(string symbol, string mapName)
        {
            return PlcSymbolMap.Has(mapName) && string.Equals(symbol, mapName.Trim(), StringComparison.OrdinalIgnoreCase);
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

        private static string NumberAsText(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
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
}
