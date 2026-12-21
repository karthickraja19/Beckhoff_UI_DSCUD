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
    //  NEEDLE MODULE CALIBRATION
    //
    //  Everything the Needle Module tab does is in this one file:
    //
    //    Edit button   -> unlocks the table so the positions can be typed.
    //    Cancel button -> throws away what was typed and shows the file again.
    //    Save button   -> writes the table to Data\Calibration\NeedleModule.csv,
    //                     then into the PLC's teach table (GVL_CalTeach.aNeedleModule).
    //
    //  There is no Start here: the PLC has no calibration manager, so the needle module
    //  calibration is not started from the HMI.
    //
    //  Every PLC variable name comes from Data\PlcSymbols.json (section Calibration).
    //  A blank name there means the PLC does not have that variable yet: the button
    //  then says so instead of pretending it worked.
    //
    //  The screen for this class is NeedleModuleView.xaml in the same folder.
    // ======================================================================================

    /// <summary>One row of the Needle Module table as it is on screen: one station.</summary>
    public sealed class NeedleModuleRow
    {
        public int Station { get; set; }

        public string Name => "Station " + Station;

        public bool Taught { get; set; }

        // Kept as text, exactly as typed, so a wrong entry can be reported on Save.
        public string X { get; set; } = "0";

        public string Y { get; set; } = "0";

        public string Z { get; set; } = "0";
    }

    /// <summary>One station as it is stored in NeedleModule.csv (also the shape of the old NeedleModule.json).</summary>
    public sealed class NeedleModuleFileStation
    {
        public int Station { get; set; }

        public bool Taught { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Z { get; set; }
    }

    /// <summary>The whole old NeedleModule.json file: { "Stations": [ ... ] }, read once to make the CSV.</summary>
    public sealed class NeedleModuleFile
    {
        public List<NeedleModuleFileStation> Stations { get; set; } = new List<NeedleModuleFileStation>();
    }

    /// <summary>The Needle Module tab of Config &gt; Calibration: its buttons and its PLC talk.</summary>
    public sealed class NeedleModuleCalibration : ObservableObject, IEditableTab
    {
        // ------------------------------------------------------------------
        //  Fixed facts about this calibration
        // ------------------------------------------------------------------

        public const string Title = "Needle Module Calibration";
        public const string Icon = "Crosshair";

        private const string FileName = "NeedleModule.csv";

        /// <summary>What older installs have: read once when there is no CSV, then the CSV is written from it.</summary>
        private const string LegacyFileName = "NeedleModule.json";

        /// <summary>Stations shown when the file does not exist yet.</summary>
        private const int StationsWhenNoFile = 4;

        /// <summary>
        /// Size of one station in the PLC (ST_TeachNeedleModule, pack_mode 1):
        /// bTaught = 1 byte, then rX, rY, rZ = 8 bytes each. 1 + 8 + 8 + 8 = 25.
        /// </summary>
        private const int PlcRecordSize = 25;

        /// <summary>How long to wait for the PLC to confirm it stored the teach table.</summary>
        private const int PlcStoreTimeoutSeconds = 15;


        // ------------------------------------------------------------------
        //  What this class works with
        // ------------------------------------------------------------------

        private readonly TwincatPlcConnection _plc;              // reads / writes PLC variables
        private readonly CalibrationTeachSymbols _teach;         // PLC names: GVL_CalTeach
        private readonly IDialogService _dialog;                 // message boxes
        private readonly string _filePath;                       // ...\Data\Calibration\NeedleModule.csv
        private readonly string _legacyFilePath;                 // ...\Data\Calibration\NeedleModule.json (older installs)

        public NeedleModuleCalibration(
            TwincatPlcConnection plc,
            CalibrationSymbols plcNames,
            string dataDirectory,
            IDialogService dialog)
        {
            _plc = plc;
            _teach = plcNames != null && plcNames.Teach != null ? plcNames.Teach : new CalibrationTeachSymbols();
            _dialog = dialog;
            _filePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", FileName);
            _legacyFilePath = Path.Combine(dataDirectory ?? string.Empty, "Calibration", LegacyFileName);

            // The buttons. Each one calls the method of the same name further down.
            EditButton = new RelayCommand(EditButtonPressed);
            CancelButton = new RelayCommand(CancelButtonPressed);
            SaveButton = new AsyncRelayCommand(SaveButtonPressed);

            LoadTableFromFile();
        }


        // ==================================================================
        //  What the screen shows
        // ==================================================================

        public string Heading => Title;

        /// <summary>The table: one row per station.</summary>
        public ObservableCollection<NeedleModuleRow> Stations { get; } = new ObservableCollection<NeedleModuleRow>();

        private NeedleModuleRow _selectedStation;

        /// <summary>The station Start runs on (the Station box, and the selected row of the table).</summary>
        public NeedleModuleRow SelectedStation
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


        // ==================================================================
        //  The buttons, and when each one can be pressed
        // ==================================================================

        public IRelayCommand EditButton { get; }
        public IRelayCommand CancelButton { get; }
        public IAsyncRelayCommand SaveButton { get; }

        /// <summary>Edit: the file was read and we are not already editing.</summary>
        public bool CanPressEdit => !IsEditing && !HasFileError;

        /// <summary>Cancel and Save: only while editing.</summary>
        public bool CanPressSave => IsEditing;

        /// <summary>Tells the screen to look at every Can... property again.</summary>
        private void RefreshButtons()
        {
            OnPropertyChanged(nameof(CanPressEdit));
            OnPropertyChanged(nameof(CanPressSave));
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
        //  SAVE button
        // ==================================================================

        private async Task SaveButtonPressed()
        {
            if (!IsEditing)
                return;

            // 1. Turn what was typed into numbers. Stop at the first wrong entry.
            List<NeedleModuleFileStation> stations = new List<NeedleModuleFileStation>();
            foreach (NeedleModuleRow row in Stations)
            {
                double x, y, z;
                if (!TryReadNumber(row.X, out x)) { _dialog.ShowError(row.Name + ", X: '" + row.X + "' is not a number.", Title); return; }
                if (!TryReadNumber(row.Y, out y)) { _dialog.ShowError(row.Name + ", Y: '" + row.Y + "' is not a number.", Title); return; }
                if (!TryReadNumber(row.Z, out z)) { _dialog.ShowError(row.Name + ", Z: '" + row.Z + "' is not a number.", Title); return; }

                stations.Add(new NeedleModuleFileStation { Station = row.Station, Taught = row.Taught, X = x, Y = y, Z = z });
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
            if (!PlcSymbolMap.Has(_teach.NeedleModule))
            {
                _dialog.ShowWarning("Saved. Not written to the PLC: it has no teach table for this calibration "
                    + "(Calibration.Teach.NeedleModule is blank in Data\\" + PlcSymbolMap.FileName + ").", Title);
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
                    "The NeedleModule teach data could not be written to the PLC: " + ex.Message, ex.ToString());
                _dialog.ShowError("Saved, but not written to the PLC: " + ex.Message, Title);
            }
        }


        /// <summary>Leaving the tab while editing throws the edit away (called by the Calibration page).</summary>
        public void CancelEdit()
        {
            CancelButtonPressed();
        }


        // ==================================================================
        //  The file: Data\Calibration\NeedleModule.csv
        // ==================================================================

        /// <summary>Reads the file and puts it in the table. A missing file shows 4 empty stations.</summary>
        private void LoadTableFromFile()
        {
            int stationBefore = SelectedStation != null ? SelectedStation.Station : 0;

            List<NeedleModuleFileStation> stations;
            try
            {
                stations = ReadFile();
                FileError = string.Empty;
            }
            catch (Exception ex)
            {
                // Shown in red; Edit stays greyed out so Save can never overwrite a file nobody could see.
                FileError = ex.Message;
                stations = new List<NeedleModuleFileStation>();
            }

            Stations.Clear();
            foreach (NeedleModuleFileStation s in stations)
            {
                Stations.Add(new NeedleModuleRow
                {
                    Station = s.Station,
                    Taught = s.Taught,
                    X = NumberAsText(s.X),
                    Y = NumberAsText(s.Y),
                    Z = NumberAsText(s.Z)
                });
            }

            SelectedStation = Stations.FirstOrDefault(r => r.Station == stationBefore) ?? Stations.FirstOrDefault();
        }

        private List<NeedleModuleFileStation> ReadFile()
        {
            var empty = new List<NeedleModuleFileStation>();
            for (int station = 1; station <= StationsWhenNoFile; station++)
                empty.Add(new NeedleModuleFileStation { Station = station });

            List<NeedleModuleFileStation> stations;
            if (File.Exists(_filePath))
            {
                stations = new List<NeedleModuleFileStation>();
                foreach (CsvRow row in ReadCsvRows(_filePath, "Station"))
                {
                    stations.Add(new NeedleModuleFileStation
                    {
                        Station = row.Integer("Station"),
                        Taught = row.Flag("Taught"),
                        X = row.Number("X"),
                        Y = row.Number("Y"),
                        Z = row.Number("Z")
                    });
                }
            }
            else if (File.Exists(_legacyFilePath))
            {
                // An older install has only NeedleModule.json: read it once and write the CSV from it.
                NeedleModuleFile file;
                try
                {
                    file = JsonConvert.DeserializeObject<NeedleModuleFile>(File.ReadAllText(_legacyFilePath));
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(_legacyFilePath + " could not be read: " + ex.Message, ex);
                }

                stations = file != null && file.Stations != null ? file.Stations.Where(s => s != null).ToList() : new List<NeedleModuleFileStation>();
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
        private void WriteFile(List<NeedleModuleFileStation> stations)
        {
            // NeedleModule.csv:  Station,Taught,X,Y,Z  (one row per station, numbers with a dot)
            var lines = new List<string> { "Station,Taught,X,Y,Z" };
            foreach (NeedleModuleFileStation s in stations)
            {
                lines.Add(string.Join(",",
                    s.Station.ToString(CultureInfo.InvariantCulture),
                    s.Taught ? "TRUE" : "FALSE",
                    s.X.ToString("R", CultureInfo.InvariantCulture),
                    s.Y.ToString("R", CultureInfo.InvariantCulture),
                    s.Z.ToString("R", CultureInfo.InvariantCulture)));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            string temporary = _filePath + ".tmp";
            File.WriteAllText(temporary, string.Join("\r\n", lines) + "\r\n", Encoding.UTF8);
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            File.Move(temporary, _filePath);
        }

        /// <summary>One data line of NeedleModule.csv, read by column name.</summary>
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

            private InvalidOperationException Error(string message)
            {
                return new InvalidOperationException(_file + " line " + _line + ": " + message);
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
        //  The PLC's teach table: GVL_CalTeach.aNeedleModule[1..n]
        // ==================================================================

        /// <summary>Writes every station into the PLC, then asks the PLC to store it. Runs on a worker thread.</summary>
        private void WriteTeachTableToPlc(List<NeedleModuleFileStation> stations)
        {
            CheckPlcIsConnected();

            string table = _teach.NeedleModule.Trim();

            // 1. Ask the PLC how big one station and the whole table are.
            int? oneStationSize = _plc.SymbolSize(table + "[1]");
            int? wholeTableSize = _plc.SymbolSize(table);
            if (oneStationSize == null || wholeTableSize == null || oneStationSize.Value < 1)
                throw new InvalidOperationException(table + " is not in the PLC - check Calibration.Teach.NeedleModule in Data\\" + PlcSymbolMap.FileName + ".");

            if (oneStationSize.Value != PlcRecordSize)
            {
                throw new InvalidOperationException(table + "[1] is " + oneStationSize.Value + " bytes in the PLC but " + PlcRecordSize
                    + " in the HMI (bTaught, rX, rY, rZ, pack_mode 1). The PLC type and the HMI must be changed together.");
            }

            int stationsInPlc = wholeTableSize.Value / oneStationSize.Value;

            // 2. Check every station before writing any of them.
            if (stations.Count == 0)
                throw new InvalidOperationException("the NeedleModule file has no station.");

            foreach (NeedleModuleFileStation s in stations)
            {
                if (s.Station < 1 || s.Station > stationsInPlc)
                    throw new InvalidOperationException("station " + s.Station + " is not in the PLC: " + table + " holds stations 1 to " + stationsInPlc + ".");
            }

            // 3. Write each station as one block of 25 bytes, so the PLC never sees half a station.
            foreach (NeedleModuleFileStation s in stations)
            {
                byte[] bytes = new byte[PlcRecordSize];
                bytes[0] = s.Taught ? (byte)1 : (byte)0;                              // bTaught
                Buffer.BlockCopy(BitConverter.GetBytes(s.X), 0, bytes, 1, 8);        // rX
                Buffer.BlockCopy(BitConverter.GetBytes(s.Y), 0, bytes, 9, 8);        // rY
                Buffer.BlockCopy(BitConverter.GetBytes(s.Z), 0, bytes, 17, 8);       // rZ

                _plc.WriteBytes(table + "[" + s.Station + "]", bytes);
            }

            // 4. Have the PLC store it (persistent data), so it survives a PLC restart.
            AskPlcToStoreTeachTable();

            Logger.WriteLog(LogType.Info, "PLC", "Calibration",
                "The NeedleModule teach data (" + stations.Count + " stations) was written to " + table + " and stored by the PLC.", string.Empty);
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

        private void CheckPlcIsConnected()
        {
            if (!_plc.IsConnected)
                throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");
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

        private static string NumberAsText(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
