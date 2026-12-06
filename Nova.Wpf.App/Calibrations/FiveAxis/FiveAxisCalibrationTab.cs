using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Master.Sequences;
using Master.Sequences.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.ViewModels.Common;
using Nova.Wpf.App.Services.Twincat;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Calibrations
{
    // ======================================================================================
    //  5-AXIS CALIBRATION
    //
    //  Everything the 5-Axis tab does is in this one file:
    //
    //    Edit button       -> unlocks both tables so the positions can be typed.
    //    Cancel button     -> throws away what was typed and shows the files again.
    //    Save button       -> writes both tables: Data\Calibration\FiveAxisTranslation.csv
    //                         and Data\Calibration\FiveAxisRotation.csv. (Not sent to the PLC:
    //                         the HMI runs this calibration itself.)
    //    Save setup button -> writes the plate spacing and the image size into
    //                         Data\Calibration\FiveAxisSettings.json.
    //    Start button      -> runs the 5 axis sequence on the station in the Station box.
    //    Stop button       -> stops the sequence and every axis.
    //    Reset button      -> clears the last result from the status line.
    //
    //  Unlike the other calibrations, the PLC does NOT run this one. The sequence is
    //  Master.Sequences\FiveAxisCalibration.cs (its maths is FiveAxisMaths.cs, its vision FiveAxisVision.cs);
    //  it moves the axes through TwincatFiveAxisMotion and talks to the vision PC itself.
    //  This class only starts it, stops it and shows what it reports.
    //
    //  Each station (1 and 2) has two tables:
    //    Translation: point1 .. point9,   X / Y
    //    Rotation:    point10 .. point34, A / C / X / Y / Z
    //
    //  A finished run writes Data\Calibration\FiveAxisResult_Station{n}.json.
    //
    //  The screen for this class is FiveAxisView.xaml in the same folder.
    // ======================================================================================

    /// <summary>One row of the translation table on screen.</summary>
    public sealed class FiveAxisTranslationRow
    {
        public string Name { get; set; } = string.Empty;

        // Kept as text, exactly as typed, so a wrong entry can be reported on Save.
        public string X { get; set; } = "0";

        public string Y { get; set; } = "0";
    }

    /// <summary>One row of the rotation table on screen.</summary>
    public sealed class FiveAxisRotationRow
    {
        public string Name { get; set; } = string.Empty;

        public string A { get; set; } = "0";

        public string C { get; set; } = "0";

        public string X { get; set; } = "0";

        public string Y { get; set; } = "0";

        public string Z { get; set; } = "0";
    }

    /// <summary>One station on screen: its Taught tick and its two tables.</summary>
    public sealed class FiveAxisStationOnScreen
    {
        public int Station { get; set; }

        public string Name => "Station " + Station;

        public bool Taught { get; set; }

        public ObservableCollection<FiveAxisTranslationRow> TranslationRows { get; } = new ObservableCollection<FiveAxisTranslationRow>();

        public ObservableCollection<FiveAxisRotationRow> RotationRows { get; } = new ObservableCollection<FiveAxisRotationRow>();
    }

    /// <summary>One station of FiveAxisTranslation.csv (also the shape of the old FiveAxisTranslation.json).</summary>
    public sealed class FiveAxisTranslationFileStation
    {
        public int Station { get; set; }

        public bool Taught { get; set; }

        public List<FiveAxisTranslationPoint> Points { get; set; } = new List<FiveAxisTranslationPoint>();
    }

    /// <summary>One station of FiveAxisRotation.csv (also the shape of the old FiveAxisRotation.json).</summary>
    public sealed class FiveAxisRotationFileStation
    {
        public int Station { get; set; }

        public bool Taught { get; set; }

        public List<FiveAxisRotationPoint> Points { get; set; } = new List<FiveAxisRotationPoint>();
    }

    /// <summary>The whole old FiveAxisTranslation.json file, read once to make the CSV.</summary>
    public sealed class FiveAxisTranslationFile
    {
        public List<FiveAxisTranslationFileStation> Stations { get; set; } = new List<FiveAxisTranslationFileStation>();
    }

    /// <summary>The whole old FiveAxisRotation.json file, read once to make the CSV.</summary>
    public sealed class FiveAxisRotationFile
    {
        public List<FiveAxisRotationFileStation> Stations { get; set; } = new List<FiveAxisRotationFileStation>();
    }

    /// <summary>The 5-Axis tab of Config &gt; Calibration: its buttons, its files and the HMI's own sequence.</summary>
    public sealed class FiveAxisCalibrationTab : ObservableObject, IEditableTab, IActivatableTab
    {
        // ------------------------------------------------------------------
        //  Fixed facts about this calibration
        // ------------------------------------------------------------------

        public const string Title = "5-Axis Calibration";
        public const string Icon = "Move";

        private const string TranslationFileName = "FiveAxisTranslation.csv";
        private const string RotationFileName = "FiveAxisRotation.csv";

        // What older installs have: read once when there is no CSV, then the CSV is written from it.
        private const string LegacyTranslationFileName = "FiveAxisTranslation.json";
        private const string LegacyRotationFileName = "FiveAxisRotation.json";
        private const string SettingsFileName = "FiveAxisSettings.json";

        /// <summary>The 5 axis calibration has stations 1 and 2 only.</summary>
        private const int StationCount = 2;

        /// <summary>Translation table: point1 .. point9.</summary>
        private const int TranslationRowCount = 9;

        /// <summary>Rotation table: point10 .. point34.</summary>
        private const int RotationRowCount = 25;


        // ------------------------------------------------------------------
        //  What this class works with
        // ------------------------------------------------------------------

        private readonly FiveAxisCalibration _sequence;          // the sequence (Master.Sequences)
        private readonly TwincatFiveAxisMotion _motion;          // how the sequence moves the axes
        private readonly TwincatPlcConnection _plc;              // to check the PLC is there
        private readonly PlcSubscriptions _plcValues;            // values the PLC pushes to us
        private readonly CalibrationManagerSymbols _manager;     // the PLC's own calibrations (busy = no 5-axis start)
        private readonly IDialogService _dialog;                 // message boxes
        private readonly string _folder;                         // ...\Data\Calibration

        private IDisposable _followingPlcBusy;                   // not null while the tab is on screen

        public FiveAxisCalibrationTab(
            FiveAxisCalibration sequence,
            TwincatFiveAxisMotion motion,
            TwincatPlcConnection plc,
            PlcSubscriptions plcValues,
            CalibrationSymbols plcNames,
            string dataDirectory,
            IDialogService dialog)
        {
            _sequence = sequence;
            _motion = motion;
            _plc = plc;
            _plcValues = plcValues;
            _manager = plcNames != null && plcNames.Manager != null ? plcNames.Manager : new CalibrationManagerSymbols();
            _dialog = dialog;
            _folder = Path.Combine(dataDirectory ?? string.Empty, "Calibration");

            // The buttons. Each one calls the method of the same name further down.
            EditButton = new RelayCommand(EditButtonPressed);
            CancelButton = new RelayCommand(CancelButtonPressed);
            SaveButton = new RelayCommand(SaveButtonPressed);
            SaveSetupButton = new RelayCommand(SaveSetupButtonPressed);
            StartButton = new RelayCommand(StartButtonPressed);
            StopButton = new RelayCommand(StopButtonPressed);
            ResetButton = new RelayCommand(ResetButtonPressed);

            // The sequence tells us when it starts, ends or has something new to say.
            _sequence.Changed += WhenSequenceChanges;

            // A finished run: save its numbers.
            _sequence.ResultReady += WhenSequenceHasResult;

            // The PLC connection, and the PLC's own calibrations starting or ending.
            _plcValues.LiveChanged += WhenPlcChanges;
            _plcValues.ValueChanged += WhenPlcValueChanges;

            LoadTablesFromFiles();
            LoadSetupFromFile();
            ShowStatus();
        }

        /// <summary>The application is closing: stop the sequence and wait for it.</summary>
        public void StopOnExit()
        {
            _sequence.StopAndWait();
        }


        // ==================================================================
        //  What the screen shows
        // ==================================================================

        public string Heading => Title;

        /// <summary>Stations 1 and 2, each with both tables. The Station box picks which one is on screen.</summary>
        public ObservableCollection<FiveAxisStationOnScreen> Stations { get; } = new ObservableCollection<FiveAxisStationOnScreen>();

        private FiveAxisStationOnScreen _selectedStation;

        /// <summary>The station on screen, and the one Start runs on.</summary>
        public FiveAxisStationOnScreen SelectedStation
        {
            get { return _selectedStation; }
            set
            {
                if (SetProperty(ref _selectedStation, value))
                    RefreshButtons();
            }
        }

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

        /// <summary>The opposite of <see cref="IsEditing"/>: the table cells are read-only.</summary>
        public bool IsLocked => !IsEditing;

        private string _fileError = string.Empty;

        /// <summary>Why a file could not be read; empty when both were read. Shown in red.</summary>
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

        // The setup row (FiveAxisSettings.json), as typed.
        private string _plateSpacingText = string.Empty;
        private string _imageWidthText = string.Empty;
        private string _imageHeightText = string.Empty;

        /// <summary>The dot spacing d of the calibration plate, mm.</summary>
        public string PlateSpacingText
        {
            get { return _plateSpacingText; }
            set { SetProperty(ref _plateSpacingText, value); }
        }

        /// <summary>The camera image width, pixels.</summary>
        public string ImageWidthText
        {
            get { return _imageWidthText; }
            set { SetProperty(ref _imageWidthText, value); }
        }

        /// <summary>The camera image height, pixels.</summary>
        public string ImageHeightText
        {
            get { return _imageHeightText; }
            set { SetProperty(ref _imageHeightText, value); }
        }

        private string _statusText = string.Empty;

        /// <summary>The line at the bottom: what the sequence says.</summary>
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


        // ==================================================================
        //  The buttons, and when each one can be pressed
        // ==================================================================

        public IRelayCommand EditButton { get; }
        public IRelayCommand CancelButton { get; }
        public IRelayCommand SaveButton { get; }
        public IRelayCommand SaveSetupButton { get; }
        public IRelayCommand StartButton { get; }
        public IRelayCommand StopButton { get; }
        public IRelayCommand ResetButton { get; }

        /// <summary>Edit: both files were read and we are not already editing.</summary>
        public bool CanPressEdit => !IsEditing && !HasFileError;

        /// <summary>Cancel and Save: only while editing.</summary>
        public bool CanPressSave => IsEditing;

        /// <summary>The setup fields and Save setup: not while the sequence runs.</summary>
        public bool CanEditSetup => !_sequence.IsRunning;

        /// <summary>
        /// Start: the CNC symbols the sequence needs are mapped, the PLC is connected, the
        /// sequence is not running, the PLC is not running one of its own calibrations,
        /// the tables are saved, and a station is picked.
        /// </summary>
        public bool CanPressStart =>
            _motion.IsAvailable
            && _plcValues.IsLive
            && !_sequence.IsRunning
            && !PlcCalibrationIsRunning()
            && !IsEditing
            && SelectedStation != null;

        /// <summary>Stop: only while the sequence runs.</summary>
        public bool CanPressStop => _sequence.IsRunning;

        /// <summary>Reset: while the sequence is not running (it only clears the last result).</summary>
        public bool CanPressReset => !_sequence.IsRunning;

        /// <summary>Tells the screen to look at every Can... property again.</summary>
        private void RefreshButtons()
        {
            OnPropertyChanged(nameof(CanPressEdit));
            OnPropertyChanged(nameof(CanPressSave));
            OnPropertyChanged(nameof(CanEditSetup));
            OnPropertyChanged(nameof(CanPressStart));
            OnPropertyChanged(nameof(CanPressStop));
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
            LoadTablesFromFiles();
        }


        // ==================================================================
        //  SAVE button  (both tables, both stations)
        // ==================================================================

        private void SaveButtonPressed()
        {
            if (!IsEditing)
                return;

            // 1. Turn what was typed into numbers, in both tables. Stop at the first wrong entry.
            var translation = new List<FiveAxisTranslationFileStation>();
            var rotation = new List<FiveAxisRotationFileStation>();

            foreach (FiveAxisStationOnScreen station in Stations)
            {
                var translationStation = new FiveAxisTranslationFileStation { Station = station.Station, Taught = station.Taught };
                foreach (FiveAxisTranslationRow row in station.TranslationRows)
                {
                    string where = station.Name + ", " + row.Name;
                    double x, y;
                    if (!TryReadNumber(row.X, out x)) { _dialog.ShowError(where + ", X: '" + row.X + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.Y, out y)) { _dialog.ShowError(where + ", Y: '" + row.Y + "' is not a number.", Title); return; }

                    translationStation.Points.Add(new FiveAxisTranslationPoint { Name = row.Name, X = x, Y = y });
                }
                translation.Add(translationStation);

                var rotationStation = new FiveAxisRotationFileStation { Station = station.Station, Taught = station.Taught };
                foreach (FiveAxisRotationRow row in station.RotationRows)
                {
                    string where = station.Name + ", " + row.Name;
                    double a, c, x, y, z;
                    if (!TryReadNumber(row.A, out a)) { _dialog.ShowError(where + ", A: '" + row.A + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.C, out c)) { _dialog.ShowError(where + ", C: '" + row.C + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.X, out x)) { _dialog.ShowError(where + ", X: '" + row.X + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.Y, out y)) { _dialog.ShowError(where + ", Y: '" + row.Y + "' is not a number.", Title); return; }
                    if (!TryReadNumber(row.Z, out z)) { _dialog.ShowError(where + ", Z: '" + row.Z + "' is not a number.", Title); return; }

                    rotationStation.Points.Add(new FiveAxisRotationPoint { Name = row.Name, A = a, C = c, X = x, Y = y, Z = z });
                }
                rotation.Add(rotationStation);
            }

            // 2. Ask the operator.
            if (!_dialog.Confirm("Save the " + Title + " positions (translation and rotation)?", Title))
                return;

            // 3. Write both files. If this fails we stay in Edit, so nothing typed is lost.
            try
            {
                WriteTextFile(TranslationFileName, BuildTranslationCsv(translation));
                WriteTextFile(RotationFileName, BuildRotationCsv(rotation));
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The positions could not be saved: " + ex.Message, Title);
                return;
            }

            IsEditing = false;
            LoadTablesFromFiles();
            _dialog.ShowInfo("Saved.", Title);
        }


        // ==================================================================
        //  SAVE SETUP button  (plate spacing and image size)
        // ==================================================================

        private void SaveSetupButtonPressed()
        {
            double spacing;
            if (!TryReadNumber(PlateSpacingText, out spacing) || spacing <= 0)
            {
                _dialog.ShowError("The plate spacing must be a number above 0 (mm).", Title);
                return;
            }

            int width, height;
            if (!int.TryParse((ImageWidthText ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out width) || width <= 0
                || !int.TryParse((ImageHeightText ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out height) || height <= 0)
            {
                _dialog.ShowError("The image width and height must be whole numbers above 0 (pixels).", Title);
                return;
            }

            try
            {
                // Only these three values are changed; every other setting in the file stays as it is.
                string path = Path.Combine(_folder, SettingsFileName);
                JObject json;
                if (File.Exists(path))
                {
                    try
                    {
                        json = JObject.Parse(File.ReadAllText(path));
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(path + " could not be read: " + ex.Message, ex);
                    }
                }
                else
                {
                    json = JObject.FromObject(new FiveAxisSettings());
                }

                json["PlateSpacingMm"] = spacing;
                json["ImageWidth"] = width;
                json["ImageHeight"] = height;

                WriteTextFile(SettingsFileName, json.ToString(Formatting.Indented));
            }
            catch (Exception ex)
            {
                _dialog.ShowError("The setup could not be saved: " + ex.Message, Title);
                return;
            }

            _dialog.ShowInfo("Setup saved.", Title);
        }


        // ==================================================================
        //  START button
        // ==================================================================

        private void StartButtonPressed()
        {
            if (!CanPressStart)
                return;

            int station = SelectedStation.Station;
            if (!_dialog.Confirm("Start the " + Title + " on Station " + station + "? The machine will move.", Title))
                return;

            try
            {
                if (!_plc.IsConnected)
                    throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");

                // Ask the PLC now whether it is running one of its own calibrations (the value on
                // screen may not have arrived yet just after the tab was opened).
                if (PlcSymbolMap.Has(_manager.Busy) && Convert.ToBoolean(_plc.ReadSymbol(_manager.Busy.Trim())))
                    throw new InvalidOperationException("The PLC is running one of its own calibrations. Wait for it to finish or abort it first.");

                // The sequence runs on what is saved in the files, not on what is on screen.
                FiveAxisTranslationFileStation translation = ReadTranslationFile().FirstOrDefault(s => s.Station == station);
                FiveAxisRotationFileStation rotation = ReadRotationFile().FirstOrDefault(s => s.Station == station);
                if (translation == null || rotation == null)
                    throw new InvalidOperationException("The 5 axis calibration has stations 1 and 2 only, not " + station + ".");

                // Plate spacing, image size, vision address, feed, axis names ... The sequence refuses
                // to start when the plate spacing or the image size is still 0.
                _sequence.Settings = ReadSettingsFile();

                // Starts the sequence on its own thread and returns at once.
                _sequence.Start(new FiveAxisTeach
                {
                    Station = station,
                    Translation = translation.Points,
                    Rotation = rotation.Points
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

        private void StopButtonPressed()
        {
            // Stopping waits for the axes to answer, so it is done on a worker thread.
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    _sequence.Stop();
                }
                catch (Exception ex)
                {
                    RunOnScreenThread(() => _dialog.ShowError(ex.Message, Title));
                }
            });
        }


        // ==================================================================
        //  RESET button
        // ==================================================================

        private void ResetButtonPressed()
        {
            _sequence.Reset();
        }


        // ==================================================================
        //  The tab comes into view / goes out of view
        //  (called by the Calibration page)
        // ==================================================================

        /// <summary>The tab is on screen: watch whether the PLC is running one of its own calibrations.</summary>
        public void Activate()
        {
            if (_followingPlcBusy == null)
            {
                _followingPlcBusy = _plcValues.Follow(new[]
                {
                    new KeyValuePair<string, Type>((_manager.Busy ?? string.Empty).Trim(), typeof(bool))
                });
            }

            // The setup may have been changed in the file since the tab was last shown.
            LoadSetupFromFile();
            ShowStatus();
        }

        public void Deactivate()
        {
            IDisposable following = _followingPlcBusy;
            _followingPlcBusy = null;
            if (following != null)
                following.Dispose();
        }

        /// <summary>Leaving the tab while editing throws the edit away (called by the Calibration page).</summary>
        public void CancelEdit()
        {
            CancelButtonPressed();
        }


        // ==================================================================
        //  What the sequence reports
        // ==================================================================

        private void WhenSequenceChanges(object sender, EventArgs e)
        {
            RunOnScreenThread(ShowStatus);
        }

        private void WhenPlcChanges(object sender, EventArgs e)
        {
            RunOnScreenThread(ShowStatus);
        }

        /// <summary>Called by the PLC connection on its own thread: only pass it on to the screen thread.</summary>
        private void WhenPlcValueChanges(object sender, string symbol)
        {
            if (PlcSymbolMap.Has(_manager.Busy) && string.Equals(symbol, _manager.Busy.Trim(), StringComparison.OrdinalIgnoreCase))
                RunOnScreenThread(RefreshButtons);
        }

        /// <summary>True while the PLC's calibration manager runs one of its calibrations (followed while the tab is on screen).</summary>
        private bool PlcCalibrationIsRunning()
        {
            return PlcSymbolMap.Has(_manager.Busy) && _plcValues.Get<bool>(_manager.Busy.Trim());
        }

        /// <summary>Puts the sequence's status on screen. Runs on the screen thread.</summary>
        private void ShowStatus()
        {
            if (!_motion.IsAvailable)
            {
                StatusColour = "Offline";
                StatusText = _motion.UnavailableReason;
            }
            else if (_sequence.IsRunning)
            {
                StatusColour = "Running";
                StatusText = "5-Axis: " + _sequence.Message;
            }
            else if (!_plcValues.IsLive)
            {
                StatusColour = "Offline";
                StatusText = _plcValues.NotLiveReason ?? "PLC not connected";
            }
            else if (_sequence.Message.Length == 0)
            {
                StatusColour = "Idle";
                StatusText = "No calibration is running.";
            }
            else
            {
                StatusColour = _sequence.IsError ? "Error" : _sequence.IsDone ? "Done" : "Idle";
                StatusText = "5-Axis: " + _sequence.Message;
            }

            RefreshButtons();
        }

        /// <summary>The sequence finished a run: FiveAxisResult_Station{n}.json gets K, D, hand-eye, the seven values, E per image.</summary>
        private void WhenSequenceHasResult(object sender, FiveAxisResult result)
        {
            string fileName = "FiveAxisResult_Station" + result.Station + ".json";
            WriteTextFile(fileName, JsonConvert.SerializeObject(result, Formatting.Indented));
            Logger.WriteLog(LogType.Info, "FiveAxis", "Result", "Saved " + Path.Combine(_folder, fileName) + ".", string.Empty);
        }


        // ==================================================================
        //  The files in Data\Calibration
        // ==================================================================

        /// <summary>Reads both table files and puts them on screen.</summary>
        private void LoadTablesFromFiles()
        {
            int stationBefore = SelectedStation != null ? SelectedStation.Station : 0;

            List<FiveAxisTranslationFileStation> translation;
            List<FiveAxisRotationFileStation> rotation;
            try
            {
                translation = ReadTranslationFile();
                rotation = ReadRotationFile();
                FileError = string.Empty;
            }
            catch (Exception ex)
            {
                // Shown in red; Edit stays greyed out so Save can never overwrite a file nobody could see.
                FileError = ex.Message;
                translation = new List<FiveAxisTranslationFileStation>();
                rotation = new List<FiveAxisRotationFileStation>();
            }

            Stations.Clear();
            foreach (FiveAxisTranslationFileStation t in translation)
            {
                FiveAxisRotationFileStation r = rotation.First(s => s.Station == t.Station);

                // "Taught" is one tick for both tables: ticked only when both files say so.
                var onScreen = new FiveAxisStationOnScreen { Station = t.Station, Taught = t.Taught && r.Taught };

                foreach (FiveAxisTranslationPoint p in t.Points)
                    onScreen.TranslationRows.Add(new FiveAxisTranslationRow { Name = p.Name, X = NumberAsText(p.X), Y = NumberAsText(p.Y) });

                foreach (FiveAxisRotationPoint p in r.Points)
                {
                    onScreen.RotationRows.Add(new FiveAxisRotationRow
                    {
                        Name = p.Name,
                        A = NumberAsText(p.A),
                        C = NumberAsText(p.C),
                        X = NumberAsText(p.X),
                        Y = NumberAsText(p.Y),
                        Z = NumberAsText(p.Z)
                    });
                }

                Stations.Add(onScreen);
            }

            SelectedStation = Stations.FirstOrDefault(s => s.Station == stationBefore) ?? Stations.FirstOrDefault();
        }

        /// <summary>Exactly stations 1 and 2, each with exactly point1 .. point9. Missing rows are zeros.</summary>
        private List<FiveAxisTranslationFileStation> ReadTranslationFile()
        {
            List<FiveAxisTranslationFileStation> inFile = ReadTranslationStations();

            var stations = new List<FiveAxisTranslationFileStation>();
            for (int number = 1; number <= StationCount; number++)
            {
                FiveAxisTranslationFileStation station = inFile.FirstOrDefault(s => s.Station == number)
                    ?? new FiveAxisTranslationFileStation { Station = number };

                var points = new List<FiveAxisTranslationPoint>();
                for (int i = 0; i < TranslationRowCount; i++)
                {
                    FiveAxisTranslationPoint point = station.Points != null && i < station.Points.Count && station.Points[i] != null
                        ? station.Points[i]
                        : new FiveAxisTranslationPoint();
                    point.Name = "point" + (1 + i);
                    points.Add(point);
                }

                station.Points = points;
                stations.Add(station);
            }

            return stations;
        }

        /// <summary>Exactly stations 1 and 2, each with exactly point10 .. point34. Missing rows are zeros.</summary>
        private List<FiveAxisRotationFileStation> ReadRotationFile()
        {
            List<FiveAxisRotationFileStation> inFile = ReadRotationStations();

            var stations = new List<FiveAxisRotationFileStation>();
            for (int number = 1; number <= StationCount; number++)
            {
                FiveAxisRotationFileStation station = inFile.FirstOrDefault(s => s.Station == number)
                    ?? new FiveAxisRotationFileStation { Station = number };

                var points = new List<FiveAxisRotationPoint>();
                for (int i = 0; i < RotationRowCount; i++)
                {
                    FiveAxisRotationPoint point = station.Points != null && i < station.Points.Count && station.Points[i] != null
                        ? station.Points[i]
                        : new FiveAxisRotationPoint();
                    point.Name = "point" + (TranslationRowCount + 1 + i);
                    points.Add(point);
                }

                station.Points = points;
                stations.Add(station);
            }

            return stations;
        }

        // ------------------------------------------------------------------
        //  The two table files are CSV (the settings and result files stay JSON):
        //
        //    FiveAxisTranslation.csv   Station,Taught,Point,X,Y
        //    FiveAxisRotation.csv      Station,Taught,Point,A,C,X,Y,Z
        //
        //  One row per point; every row repeats its Station and Taught, so a line stands alone
        //  (Taught is read from the station's first row). Columns are found by their header
        //  name, so their order does not matter. Numbers use a dot. A station with no points
        //  is one row with the Point cell blank. A file that is not of this form is reported
        //  with its name and line, and Edit stays greyed out.
        //
        //  An older install has only FiveAxisTranslation.json / FiveAxisRotation.json: that is
        //  read once, and the CSV is written from it.
        // ------------------------------------------------------------------

        /// <summary>The stations of FiveAxisTranslation.csv (or, once, of the old .json). Nothing there gives an empty list.</summary>
        private List<FiveAxisTranslationFileStation> ReadTranslationStations()
        {
            string path = Path.Combine(_folder, TranslationFileName);
            if (File.Exists(path))
            {
                var stations = new List<FiveAxisTranslationFileStation>();
                foreach (CsvRow row in ReadCsvRows(path, "Station", "Point"))
                {
                    FiveAxisTranslationFileStation station = stations.FirstOrDefault(s => s.Station == row.Station());
                    if (station == null)
                    {
                        station = new FiveAxisTranslationFileStation { Station = row.Station(), Taught = row.Flag("Taught") };
                        stations.Add(station);
                    }

                    if (row.HasAny("Point", "X", "Y"))
                        station.Points.Add(new FiveAxisTranslationPoint { Name = row.Text("Point"), X = row.Number("X"), Y = row.Number("Y") });
                }

                return stations;
            }

            FiveAxisTranslationFile old = ReadJsonFile<FiveAxisTranslationFile>(LegacyTranslationFileName);
            List<FiveAxisTranslationFileStation> fromJson = old != null && old.Stations != null
                ? old.Stations.Where(s => s != null).ToList()
                : new List<FiveAxisTranslationFileStation>();
            if (fromJson.Count > 0)
                TryWriteTextFile(TranslationFileName, BuildTranslationCsv(fromJson));

            return fromJson;
        }

        /// <summary>The stations of FiveAxisRotation.csv (or, once, of the old .json). Nothing there gives an empty list.</summary>
        private List<FiveAxisRotationFileStation> ReadRotationStations()
        {
            string path = Path.Combine(_folder, RotationFileName);
            if (File.Exists(path))
            {
                var stations = new List<FiveAxisRotationFileStation>();
                foreach (CsvRow row in ReadCsvRows(path, "Station", "Point"))
                {
                    FiveAxisRotationFileStation station = stations.FirstOrDefault(s => s.Station == row.Station());
                    if (station == null)
                    {
                        station = new FiveAxisRotationFileStation { Station = row.Station(), Taught = row.Flag("Taught") };
                        stations.Add(station);
                    }

                    if (row.HasAny("Point", "A", "C", "X", "Y", "Z"))
                    {
                        station.Points.Add(new FiveAxisRotationPoint
                        {
                            Name = row.Text("Point"),
                            A = row.Number("A"),
                            C = row.Number("C"),
                            X = row.Number("X"),
                            Y = row.Number("Y"),
                            Z = row.Number("Z")
                        });
                    }
                }

                return stations;
            }

            FiveAxisRotationFile old = ReadJsonFile<FiveAxisRotationFile>(LegacyRotationFileName);
            List<FiveAxisRotationFileStation> fromJson = old != null && old.Stations != null
                ? old.Stations.Where(s => s != null).ToList()
                : new List<FiveAxisRotationFileStation>();
            if (fromJson.Count > 0)
                TryWriteTextFile(RotationFileName, BuildRotationCsv(fromJson));

            return fromJson;
        }

        private static string BuildTranslationCsv(IEnumerable<FiveAxisTranslationFileStation> stations)
        {
            var lines = new List<string> { "Station,Taught,Point,X,Y" };
            foreach (FiveAxisTranslationFileStation s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                string taught = s.Taught ? "TRUE" : "FALSE";
                if (s.Points == null || s.Points.Count == 0)
                {
                    lines.Add(station + "," + taught + ",,,");
                    continue;
                }

                foreach (FiveAxisTranslationPoint p in s.Points)
                    lines.Add(string.Join(",", station, taught, CsvEscape(p.Name), CsvNumber(p.X), CsvNumber(p.Y)));
            }

            return string.Join("\r\n", lines) + "\r\n";
        }

        private static string BuildRotationCsv(IEnumerable<FiveAxisRotationFileStation> stations)
        {
            var lines = new List<string> { "Station,Taught,Point,A,C,X,Y,Z" };
            foreach (FiveAxisRotationFileStation s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                string taught = s.Taught ? "TRUE" : "FALSE";
                if (s.Points == null || s.Points.Count == 0)
                {
                    lines.Add(station + "," + taught + ",,,,,,");
                    continue;
                }

                foreach (FiveAxisRotationPoint p in s.Points)
                {
                    lines.Add(string.Join(",", station, taught, CsvEscape(p.Name),
                        CsvNumber(p.A), CsvNumber(p.C), CsvNumber(p.X), CsvNumber(p.Y), CsvNumber(p.Z)));
                }
            }

            return string.Join("\r\n", lines) + "\r\n";
        }

        private static string CsvNumber(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string CsvEscape(string field)
        {
            if (string.IsNullOrEmpty(field))
                return string.Empty;

            return field.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
        }

        /// <summary>The data rows of a CSV file under its header line, which must have every <paramref name="required"/> column. Throws with the file name and line.</summary>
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
            List<string> names = SplitCsvLine(lines[header]);
            for (int i = 0; i < names.Count; i++)
                columns[names[i].Trim()] = i;

            foreach (string column in required)
            {
                if (!columns.ContainsKey(column))
                    throw new InvalidOperationException(Path.GetFileName(path) + " has no " + column + " column in its header.");
            }

            for (int i = header + 1; i < lines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(lines[i]))
                    rows.Add(new CsvRow(Path.GetFileName(path), i + 1, columns, SplitCsvLine(lines[i])));
            }

            return rows;
        }

        /// <summary>Splits one line on commas, honouring "quoted, fields" and "" as an escaped quote.</summary>
        private static List<string> SplitCsvLine(string line)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c != '"')
                        cell.Append(c);
                    else if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                        quoted = false;
                }
                else if (c == '"')
                    quoted = true;
                else if (c == ',')
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                }
                else
                    cell.Append(c);
            }

            cells.Add(cell.ToString());
            return cells;
        }

        /// <summary>One data line of a table file, read by column name.</summary>
        private sealed class CsvRow
        {
            private readonly string _file;
            private readonly int _line;
            private readonly Dictionary<string, int> _columns;
            private readonly List<string> _cells;

            public CsvRow(string file, int line, Dictionary<string, int> columns, List<string> cells)
            {
                _file = file;
                _line = line;
                _columns = columns;
                _cells = cells;
            }

            private InvalidOperationException Error(string message)
            {
                return new InvalidOperationException(_file + " line " + _line + ": " + message);
            }

            public string Text(string column)
            {
                int index;
                return _columns.TryGetValue(column, out index) && index < _cells.Count ? _cells[index].Trim() : string.Empty;
            }

            public bool HasAny(params string[] columns)
            {
                return columns.Any(c => Text(c).Length > 0);
            }

            public int Station()
            {
                string text = Text("Station");
                int value;
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 1)
                    throw Error("Station '" + text + "' is not a whole number of 1 or more.");

                return value;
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

        /// <summary>FiveAxisSettings.json: plate pitch, image size, vision address, feed, axis names. Missing = defaults, which Start refuses.</summary>
        private FiveAxisSettings ReadSettingsFile()
        {
            return ReadJsonFile<FiveAxisSettings>(SettingsFileName) ?? new FiveAxisSettings();
        }

        /// <summary>Puts the plate spacing and image size from the settings file into the setup row.</summary>
        private void LoadSetupFromFile()
        {
            try
            {
                FiveAxisSettings settings = ReadSettingsFile();
                PlateSpacingText = settings.PlateSpacingMm > 0 ? settings.PlateSpacingMm.ToString(CultureInfo.CurrentCulture) : string.Empty;
                ImageWidthText = settings.ImageWidth > 0 ? settings.ImageWidth.ToString(CultureInfo.CurrentCulture) : string.Empty;
                ImageHeightText = settings.ImageHeight > 0 ? settings.ImageHeight.ToString(CultureInfo.CurrentCulture) : string.Empty;
            }
            catch (Exception ex)
            {
                FileError = ex.Message;
            }
        }

        /// <summary>Reads a JSON file of the Calibration folder. A missing file gives null; one that cannot be read throws.</summary>
        private T ReadJsonFile<T>(string fileName) where T : class
        {
            string path = Path.Combine(_folder, fileName);
            if (!File.Exists(path))
                return null;

            try
            {
                return JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(path + " could not be read: " + ex.Message, ex);
            }
        }

        /// <summary>WriteTextFile, but a file that cannot be written is left alone: the values are still used and Save writes them again.</summary>
        private void TryWriteTextFile(string fileName, string text)
        {
            try
            {
                WriteTextFile(fileName, text);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
            }
        }

        /// <summary>Writes a file through a .tmp file, so a power cut never leaves half a file.</summary>
        private void WriteTextFile(string fileName, string text)
        {
            string path = Path.Combine(_folder, fileName);
            Directory.CreateDirectory(_folder);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }


        // ==================================================================
        //  Small helpers
        // ==================================================================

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
