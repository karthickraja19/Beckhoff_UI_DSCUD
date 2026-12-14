using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Master.Configuration;
using Master.Configuration.Model;
using Nova.Abstractions.Data.Models;
using Nova.Abstractions.Services;

namespace Nova.Core.Services
{
    public sealed class JsonRecipeService : IRecipeService
    {
        private const string SettingsFolder = "Settings";

        private const string RobotRecipeJsonFile = "RobotRecipe.json";
        private const string RobotRecipeCsvFile = "RoboReceipe_Param.csv";
        private const string CncRecipeCsvFile = "CncRecipe.csv";
        private const string CncRecipeLegacyJsonFile = "CncRecipe.json";
        private const string CncPreInspectionCsvFile = "CncPreInspectionRecipe.csv";
        private const string CncPostInspectionCsvFile = "CncPostInspectionRecipe.csv";
        private const string EditLogFile = "Recipe_Edit_Log.csv";

        private static readonly Regex CncChannelFileName = new Regex(@"^CncChannel(\d+)Recipe\.csv$", RegexOptions.IgnoreCase);
        private readonly object _cncFilesSync = new object();   // the PLC writer and the screens both load

        private readonly string _dataDirectory;
        private readonly IAppSession _appSession;

        public event EventHandler RecipeChanged;

        public JsonRecipeService(string dataDirectory, IAppSession appSession)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory))
            {
                throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));
            }

            _dataDirectory = dataDirectory;
            _appSession = appSession ?? throw new ArgumentNullException(nameof(appSession));
        }

        private void WriteTextDual(string jsonPath, string relativeFileName, string content)
        {
            File.WriteAllText(jsonPath, content, Encoding.UTF8);

            try
            {
                string sourceDir = FindSourceProjectDataDirectory();
                if (!string.IsNullOrEmpty(sourceDir))
                {
                    string sourcePath = Path.Combine(sourceDir, relativeFileName);
                    string targetDir = Path.GetDirectoryName(sourcePath);
                    if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                    {
                        Directory.CreateDirectory(targetDir);
                    }
                    File.WriteAllText(sourcePath, content, Encoding.UTF8);
                }
            }
            catch
            {
                // Ignore locked dev source file
            }

            RecipeChanged?.Invoke(this, EventArgs.Empty);
        }

        private static string FindSourceProjectDataDirectory()
        {
            try
            {
                string current = AppDomain.CurrentDomain.BaseDirectory;
                DirectoryInfo dir = new DirectoryInfo(current);
                while (dir != null)
                {
                    string candidate = Path.Combine(dir.FullName, "Nova.Wpf.App", "Data");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                    dir = dir.Parent;
                }
            }
            catch
            {
            }
            return null;
        }


        // ==================================================================
        // Gantry recipe
        //
        // Data\Gantry.json lists the gantries: each one's Name and PlcGantry (the PLC's
        // E_Recipe number), and optionally its Axes with each servo's Type (X, Y, Z, R: the
        // jog button that drives it) and move order. A gantry's recipe is its own file in the
        // data folder, named after it: {Name}.xlsx, or {Name}.csv (GantryRecipeFile). Its
        // column groups are the gantry's servos, in the order the PLC numbers its axes
        // (E_Servo of that gantry); its rows are the positions. The Gantry tab shows that file
        // and Save writes the edited values back into it.
        // ==================================================================

        /// <summary>The modules of Gantry.json, named; an empty list when there is no such file.</summary>
        private List<GantryConfiguration> ReadGantryModules()
        {
            var root = MachineConfiguration.LoadGantry(_dataDirectory);
            return (root?.Gantry ?? new List<GantryConfiguration>())
                .Where(g => g != null && !string.IsNullOrWhiteSpace(g.Name))
                .ToList();
        }

        private GantryConfiguration FindGantryModule(string moduleName)
        {
            string wanted = (moduleName ?? string.Empty).Trim();
            return ReadGantryModules().FirstOrDefault(g => string.Equals(g.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The gantry's recipe file as it is now, or null with the reason when it has none or it cannot be read.</summary>
        private GantryRecipeTable ReadGantryFile(string moduleName, out string problem)
        {
            problem = null;
            string name = (moduleName ?? string.Empty).Trim();
            string path = GantryRecipeFile.Find(_dataDirectory, name);
            if (path == null)
            {
                problem = "There is no recipe file for " + name + ": " + GantryRecipeFile.Expected(_dataDirectory, name) + ".";
                return null;
            }

            try
            {
                return GantryRecipeFile.Read(path);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is System.Xml.XmlException)
            {
                problem = "The recipe of " + name + " cannot be read from " + path + ": " + ex.Message;
                return null;
            }
        }

        /// <summary>Axis names by priority: 1 first, 0 (not given) after the numbered ones, ties in file order.</summary>
        private static List<string> ByPriority(List<GantryAxisDefinition> axes, Func<GantryAxisDefinition, int> priority)
        {
            return axes
                .Select((axis, index) => new { axis, index })
                .OrderBy(x => priority(x.axis) > 0 ? priority(x.axis) : int.MaxValue)
                .ThenBy(x => x.index)
                .Select(x => x.axis.Name)
                .ToList();
        }

        public IReadOnlyList<string> GetGantryModules()
        {
            return ReadGantryModules().Select(g => g.Name.Trim()).ToList();
        }

        /// <summary>
        /// The gantry's axes are the servos its recipe file heads its column groups with, in
        /// that order (the PLC's axis numbers). A servo Gantry.json also lists under Axes takes
        /// its Type and priorities from there; one it does not list has no Type (no jog
        /// button) and moves in column order. Without a readable file the axes are the ones
        /// Gantry.json lists, so the jog pad still works.
        /// </summary>
        public GantryModuleDefinition GetGantryModuleDefinition(string moduleName)
        {
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                throw new ArgumentException("Module name is required.", nameof(moduleName));
            }

            var module = FindGantryModule(moduleName);
            var listed = (module?.Axes ?? new List<_Axis>()).Where(a => a != null && !string.IsNullOrWhiteSpace(a.Name)).ToList();
            GantryRecipeTable file = ReadGantryFile(moduleName, out _);
            IEnumerable<string> names = file != null ? file.Axes : listed.Select(a => a.Name.Trim());

            var axes = new List<GantryAxisDefinition>();
            foreach (string name in names)
            {
                _Axis given = listed.FirstOrDefault(a => string.Equals(a.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
                string type = (given?.Type ?? string.Empty).Trim().ToUpperInvariant();
                if (!MachineConfiguration.GantryAxisTypes.Contains(type) || axes.Any(a => a.Type == type))
                {
                    type = string.Empty;
                }

                axes.Add(new GantryAxisDefinition
                {
                    Name = name,
                    Type = type,
                    MovementPriority = given?.MovementPriority ?? 0,
                    SafePositionPriority = given?.SafePositionPriority ?? 0,
                });
            }

            return new GantryModuleDefinition
            {
                ModuleName = moduleName.Trim(),
                Axes = axes,
                MovementPriority = ByPriority(axes, a => a.MovementPriority),
                SafePositionPriority = ByPriority(axes, a => a.SafePositionPriority),
                PlcGantry = module?.PlcGantry ?? 0,
            };
        }

        /// <summary>The positions of the gantry's recipe file, in its row order. Throws when it has no readable file.</summary>
        public IReadOnlyList<GantryPosition> LoadGantryPositions(string moduleName)
        {
            GantryRecipeTable file = ReadGantryFile(moduleName, out string problem);
            if (file == null)
            {
                throw new InvalidOperationException(problem);
            }

            return file.Positions;
        }

        private static List<DynamicColumnSchema> GantryColumns(GantryModuleDefinition definition)
        {
            var columns = new List<DynamicColumnSchema>
            {
                new DynamicColumnSchema { Key = GantryRecipeColumns.Position, Title = "Position", IsReadOnly = true, IsIdentifier = true, DataType = ColumnDataType.Text },
            };

            foreach (var axis in definition.Axes)
            {
                columns.Add(new DynamicColumnSchema { Key = GantryRecipeColumns.Value(axis.Name), Title = axis.Name + " Position", DataType = ColumnDataType.Numeric });
                columns.Add(new DynamicColumnSchema { Key = GantryRecipeColumns.Speed(axis.Name), Title = axis.Name + " Speed", DataType = ColumnDataType.NonNegative });
                columns.Add(new DynamicColumnSchema { Key = GantryRecipeColumns.Acc(axis.Name), Title = axis.Name + " Acc", DataType = ColumnDataType.NonNegative });
                columns.Add(new DynamicColumnSchema { Key = GantryRecipeColumns.Dec(axis.Name), Title = axis.Name + " Dec", DataType = ColumnDataType.NonNegative });
            }

            return columns;
        }

        private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>
        /// What is wrong with the gantry's servos, for the warning the tab shows: a column group
        /// headed by a name that is not a servo in Servos.json, and a servo another gantry's
        /// recipe file has too (the PLC write refuses that, as the two would fight over it).
        /// </summary>
        private List<string> GantryAxisProblems(string moduleName, IReadOnlyList<string> axes)
        {
            var problems = new List<string>();
            var servos = MachineConfiguration.ReadServos(_dataDirectory) ?? new List<ServoConfiguration>();
            List<string> unknown = axes
                .Where(a => !servos.Any(s => s != null && string.Equals(s.EnumName, a, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (unknown.Count > 0)
            {
                problems.Add("Not a servo in Data\\" + MachineConfiguration.ServosFile + " (no EnumName of that name), so it cannot be jogged or moved: "
                    + string.Join(", ", unknown) + ".");
            }

            foreach (string other in GetGantryModules())
            {
                if (string.Equals(other, moduleName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                GantryRecipeTable otherFile = ReadGantryFile(other, out _);
                List<string> shared = otherFile == null
                    ? new List<string>()
                    : axes.Where(a => otherFile.Axes.Any(o => string.Equals(o, a, StringComparison.OrdinalIgnoreCase))).ToList();
                if (shared.Count > 0)
                {
                    problems.Add(string.Join(", ", shared) + " is also in the recipe of " + other + " (" + Path.GetFileName(otherFile.Path)
                        + "). One of the two files names the wrong servo; neither recipe is written to the PLC until it is corrected.");
                }
            }

            return problems;
        }

        public DynamicTableDocument LoadGantryRecipeDynamic(string moduleName)
        {
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                throw new ArgumentException("Module name is required.", nameof(moduleName));
            }

            var definition = GetGantryModuleDefinition(moduleName);
            GantryRecipeTable file = ReadGantryFile(moduleName, out string problem);
            var warnings = new List<string>();
            if (file == null)
            {
                warnings.Add(problem);
            }
            else
            {
                warnings.AddRange(GantryAxisProblems(moduleName, file.Axes));
            }

            var rows = new List<Dictionary<string, string>>();
            foreach (var position in file?.Positions ?? new List<GantryPosition>())
            {
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [GantryRecipeColumns.Position] = position.Name,
                };

                foreach (var axis in definition.Axes)
                {
                    position.Axes.TryGetValue(axis.Name, out var move);
                    move = move ?? new GantryAxisMove();
                    row[GantryRecipeColumns.Value(axis.Name)] = Format(move.Value);
                    row[GantryRecipeColumns.Speed(axis.Name)] = Format(move.Speed);
                    row[GantryRecipeColumns.Acc(axis.Name)] = Format(move.Acceleration);
                    row[GantryRecipeColumns.Dec(axis.Name)] = Format(move.Deceleration);
                }

                rows.Add(row);
            }

            return new DynamicTableDocument
            {
                Title = moduleName.Trim(),
                Columns = GantryColumns(definition),
                Rows = rows,
                HasMissingColumnSchema = warnings.Count > 0,
                MissingSchemaMessage = string.Join(Environment.NewLine + Environment.NewLine, warnings),
            };
        }

        /// <summary>
        /// Writes the table into the gantry's recipe file: every row's values, in the file's
        /// own column groups. Checked whole first, so a bad cell saves nothing; a file that
        /// cannot be replaced (open in Excel) saves nothing either and says so.
        /// </summary>
        public RecipeSaveResult SaveGantryRecipeDynamic(string moduleName, DynamicTableDocument document)
        {
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                throw new ArgumentException("Module name is required.", nameof(moduleName));
            }

            if (document == null || document.Rows == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            GantryRecipeTable file = ReadGantryFile(moduleName, out string problem);
            if (file == null)
            {
                throw new InvalidOperationException(problem + " Nothing was saved.");
            }

            var oldDoc = LoadGantryRecipeDynamic(moduleName);

            // Every cell is checked before anything changes, so a bad cell saves nothing.
            var positions = new List<GantryPosition>();
            foreach (var row in document.Rows)
            {
                string name = Cell(row, GantryRecipeColumns.Position);
                if (name.Length == 0)
                {
                    continue;
                }

                var position = new GantryPosition { Name = name };
                foreach (string axis in file.Axes)
                {
                    position.Axes[axis] = new GantryAxisMove
                    {
                        Value = GantryNumber(name, row, GantryRecipeColumns.Value(axis)),
                        Speed = GantryNumber(name, row, GantryRecipeColumns.Speed(axis)),
                        Acceleration = GantryNumber(name, row, GantryRecipeColumns.Acc(axis)),
                        Deceleration = GantryNumber(name, row, GantryRecipeColumns.Dec(axis)),
                    };
                }

                positions.Add(position);
            }

            if (!GantryChanged(file, positions))
            {
                return RecipeSaveResult.NoChanges("No data modified !");
            }

            string fileName = Path.GetFileName(file.Path);
            try
            {
                GantryRecipeFile.Write(file.Path, file.Axes, positions);
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidOperationException(ex.Message, ex);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new InvalidOperationException(fileName + " could not be written (" + ex.Message + "). If it is open in Excel, close it and Save again. Nothing was saved.", ex);
            }

            RecipeChanged?.Invoke(this, EventArgs.Empty);

            var columns = oldDoc.Columns;
            string[] headers = columns.Select(c => c.Title).ToArray();
            var oldRowArray = oldDoc.Rows.Select(r => columns.Select(c => r.TryGetValue(c.Key, out var val) ? val : string.Empty).ToArray()).ToList();
            var newRowArray = document.Rows.Select(r => columns.Select(c => r.TryGetValue(c.Key, out var val) ? val : string.Empty).ToArray()).ToList();
            AppendEditLog(fileName + " (" + moduleName.Trim() + ")", headers, oldRowArray, newRowArray);

            return RecipeSaveResult.Saved("Data saved successfully to " + fileName + " !");
        }

        /// <summary>True when the positions differ from the file's: a name, an order, a count or a value.</summary>
        private static bool GantryChanged(GantryRecipeTable file, List<GantryPosition> positions)
        {
            if (file.Positions.Count != positions.Count)
            {
                return true;
            }

            for (int p = 0; p < positions.Count; p++)
            {
                GantryPosition before = file.Positions[p];
                GantryPosition after = positions[p];
                if (!string.Equals(before.Name, after.Name, StringComparison.Ordinal))
                {
                    return true;
                }

                foreach (string axis in file.Axes)
                {
                    before.Axes.TryGetValue(axis, out var a);
                    after.Axes.TryGetValue(axis, out var b);
                    a = a ?? new GantryAxisMove();
                    b = b ?? new GantryAxisMove();
                    if (a.Value != b.Value || a.Speed != b.Speed || a.Acceleration != b.Acceleration || a.Deceleration != b.Deceleration)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string Cell(Dictionary<string, string> row, string key)
        {
            return row != null && row.TryGetValue(key, out var value) && value != null ? value.Trim() : string.Empty;
        }

        /// <summary>The cell as a number; a blank cell is 0. Throws for anything else that is not a number.</summary>
        private static double GantryNumber(string position, Dictionary<string, string> row, string key)
        {
            string raw = Cell(row, key);
            if (raw.Length == 0)
            {
                return 0d;
            }

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                return value;
            }

            throw new InvalidOperationException("'" + position + "' " + key + " is '" + raw + "', not a number. Nothing was saved.");
        }

        /// <summary>
        /// The speed ceiling of each servo, its Velocity in Data\Servos.json (the same value the
        /// Manual axis tab limits to). A servo with no Velocity set has no entry, so it is not limited.
        /// </summary>
        public IReadOnlyDictionary<string, double> GetAxisSpeedLimits()
        {
            var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var servo in MachineConfiguration.ReadServos(_dataDirectory) ?? new List<ServoConfiguration>())
            {
                if (servo == null || string.IsNullOrWhiteSpace(servo.EnumName) || servo.Velocity <= 0)
                {
                    continue;
                }

                result[servo.EnumName.Trim()] = servo.Velocity;
            }

            return result;
        }

        public DynamicTableDocument LoadRobotRecipeDynamic()
        {
            string jsonPath = Path.Combine(_dataDirectory, RobotRecipeJsonFile);
            if (File.Exists(jsonPath))
            {
                try
                {
                    string jsonContent = File.ReadAllText(jsonPath, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(jsonContent))
                    {
                        var parsedDoc = ParseDynamicJson(jsonContent, "Robot");
                        if (parsedDoc != null && parsedDoc.Columns.Count > 0 && parsedDoc.Rows.Count > 0)
                        {
                            return parsedDoc;
                        }
                    }
                }
                catch
                {
                    // Fallback to CSV
                }
            }

            // Fallback to CSV
            string csvPath = Path.Combine(_dataDirectory, RobotRecipeCsvFile);
            var rows = ReadCsvRows(csvPath);
            var columns = new List<DynamicColumnSchema>
            {
                new DynamicColumnSchema { Key = "PointName", Title = "PointName", IsReadOnly = true, IsIdentifier = true },
                new DynamicColumnSchema { Key = "Value", Title = "Value", IsReadOnly = false }
            };
            var rowList = new List<Dictionary<string, string>>(rows.Count);
            foreach (var row in rows)
            {
                rowList.Add(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["PointName"] = GetCell(row, 0),
                    ["Value"] = GetCell(row, 1),
                });
            }

            return new DynamicTableDocument
            {
                Title = "Robot",
                Columns = columns,
                Rows = rowList,
            };
        }

        public IReadOnlyList<RobotPointRecord> LoadRobotRecipe()
        {
            var doc = LoadRobotRecipeDynamic();
            var result = new List<RobotPointRecord>(doc.Rows.Count);
            string keyName = doc.Columns.Count > 0 ? doc.Columns[0].Key : "PointName";
            string valName = doc.Columns.Count > 1 ? doc.Columns[1].Key : "Value";
            foreach (var row in doc.Rows)
            {
                result.Add(new RobotPointRecord
                {
                    PointName = row.TryGetValue(keyName, out var p) ? p : string.Empty,
                    Value = row.TryGetValue(valName, out var v) ? v : "0",
                });
            }

            return result;
        }

        public RecipeSaveResult SaveRobotRecipeDynamic(DynamicTableDocument document)
        {
            if (document == null || document.Rows == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var oldDoc = LoadRobotRecipeDynamic();
            string jsonPath = Path.Combine(_dataDirectory, RobotRecipeJsonFile);

            // The grid hands back only the columns. A row's other properties - its PLC mapping
            // (PlcMember, Min, Max), which TwincatRecipeService reads - are kept from the file,
            // matched by the point name.
            string pointKey = document.Columns.Count > 0 ? document.Columns[0].Key : "PointName";
            var columnKeys = new HashSet<string>(document.Columns.Select(c => c.Key), StringComparer.OrdinalIgnoreCase);
            var oldRows = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var oldRow in oldDoc.Rows)
            {
                string point = oldRow.TryGetValue(pointKey, out var p) ? p : string.Empty;
                if (!oldRows.ContainsKey(point))
                {
                    oldRows[point] = oldRow;
                }
            }

            var jRows = new JArray();
            foreach (var row in document.Rows)
            {
                var jObj = new JObject();
                foreach (var col in document.Columns)
                {
                    jObj[col.Key] = row.TryGetValue(col.Key, out var val) ? val : string.Empty;
                }

                string point = row.TryGetValue(pointKey, out var id) ? id : string.Empty;
                if (oldRows.TryGetValue(point, out var kept))
                {
                    foreach (var property in kept.Where(kvp => !columnKeys.Contains(kvp.Key)))
                    {
                        jObj[property.Key] = property.Value;
                    }
                }

                jRows.Add(jObj);
            }

            // Written whole - Title, Columns and Rows - so the schema survives a save.
            var jColumns = new JArray();
            foreach (var col in document.Columns)
            {
                var jCol = new JObject { ["Key"] = col.Key, ["Title"] = col.Title };
                if (col.IsReadOnly)
                {
                    jCol["IsReadOnly"] = true;
                }
                if (col.IsIdentifier)
                {
                    jCol["IsIdentifier"] = true;
                }
                jCol["DataType"] = col.DataType.ToString();
                if (!col.ValidationEnabled)
                {
                    jCol["ValidationEnabled"] = false;
                }
                jColumns.Add(jCol);
            }

            var jDoc = new JObject
            {
                ["Title"] = document.Title,
                ["Columns"] = jColumns,
                ["Rows"] = jRows,
            };

            string newJson = jDoc.ToString(Formatting.Indented);
            string oldJson = File.Exists(jsonPath) ? File.ReadAllText(jsonPath, Encoding.UTF8) : string.Empty;

            if (!string.IsNullOrEmpty(oldJson) && Normalize(oldJson).Equals(Normalize(newJson), StringComparison.Ordinal))
            {
                return RecipeSaveResult.NoChanges("No data modified !");
            }

            WriteTextDual(jsonPath, RobotRecipeJsonFile, newJson);

            string[] headers = document.Columns.Select(c => c.Title).ToArray();
            var oldRowArray = oldDoc.Rows.Select(r => document.Columns.Select(c => r.TryGetValue(c.Key, out var val) ? val : string.Empty).ToArray()).ToList();
            var newRowArray = document.Rows.Select(r => document.Columns.Select(c => r.TryGetValue(c.Key, out var val) ? val : string.Empty).ToArray()).ToList();

            AppendEditLog(Path.GetFileName(jsonPath), headers, oldRowArray, newRowArray);
            return RecipeSaveResult.Saved("Data saved successfully !");
        }

        public RecipeSaveResult SaveRobotRecipe(IReadOnlyList<RobotPointRecord> rows)
        {
            if (rows == null)
            {
                throw new ArgumentNullException(nameof(rows));
            }

            var doc = LoadRobotRecipeDynamic();
            string keyName = doc.Columns.Count > 0 ? doc.Columns[0].Key : "PointName";
            string valName = doc.Columns.Count > 1 ? doc.Columns[1].Key : "Value";

            var newRows = new List<Dictionary<string, string>>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var existing = i < doc.Rows.Count ? new Dictionary<string, string>(doc.Rows[i], StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                existing[keyName] = rows[i].PointName;
                existing[valName] = rows[i].Value;
                newRows.Add(existing);
            }

            var newDoc = new DynamicTableDocument
            {
                Title = doc.Title,
                Columns = doc.Columns,
                Rows = newRows,
            };

            return SaveRobotRecipeDynamic(newDoc);
        }

        /// <summary>Legacy format, read once when there is no CSV: { "Channels": [ { Name, PlcChannel, Axes: [ { Axis, Servo } ], Positions } ] }.</summary>
        private sealed class CncRecipeFile
        {
            public List<CncChannelRecipe> Channels { get; set; } = new List<CncChannelRecipe>();
        }

        /// <summary>The Position cell of the row that maps a channel's axes to servos.</summary>
        private const string CncServoRowMarker = "[Servo]";

        private static readonly string[] CncCsvFixedColumns = { "Channel", "PlcChannel", "Position" };

        /// <summary>
        /// The CNC channels, one file each: Data\CncChannel{PlcChannel}Recipe.csv, header
        /// <c>Channel,PlcChannel,Position</c>, then four columns per axis of X1, Y1, Z1, B, C
        /// (<c>X1,X1_Speed,X1_Acc,X1_Dec,Y1,...</c>: position, speed, acceleration, deceleration), one
        /// <c>[Servo]</c> row (the axis's position cell names the servo) and one row per position. X2 and
        /// Z2 are not in these files: their positions are the inspection files', and their servos are
        /// CNC{PlcChannel}_X2 / _Z2 unless an older file names others. A column the file lacks
        /// reads as 0. Throws InvalidDataException for a file that is not a CNC recipe; no file is no
        /// channels. With no channel file but an older CncRecipe.csv (all channels in one) or
        /// CncRecipe.json, that is read and the channel files are written from it, after the
        /// inspection files it lacks are written from its first channel's X2 and Z2; the older
        /// file is left as it is and not read again.
        /// </summary>
        public IReadOnlyList<CncChannelRecipe> LoadCncRecipe()
        {
            lock (_cncFilesSync)
            {
                List<KeyValuePair<int, string>> files = CncChannelFiles();
                if (files.Count > 0)
                {
                    return files.SelectMany(file => ReadCncCsv(file.Value)).ToList();
                }

                List<CncChannelRecipe> older = LoadOlderCncRecipe();
                WriteCncChannelFiles(older);
                return older;
            }
        }

        /// <summary>The channel files in the data folder, by their channel number.</summary>
        private List<KeyValuePair<int, string>> CncChannelFiles()
        {
            var files = new List<KeyValuePair<int, string>>();
            if (!Directory.Exists(_dataDirectory))
            {
                return files;
            }

            foreach (string path in Directory.GetFiles(_dataDirectory, "CncChannel*Recipe.csv"))
            {
                Match match = CncChannelFileName.Match(Path.GetFileName(path));
                if (match.Success && int.TryParse(match.Groups[1].Value, out int channel))
                {
                    files.Add(new KeyValuePair<int, string>(channel, path));
                }
            }

            return files.OrderBy(f => f.Key).ToList();
        }

        private static string CncChannelFile(int plcChannel)
            => "CncChannel" + plcChannel.ToString(CultureInfo.InvariantCulture) + "Recipe.csv";

        private static List<CncChannelRecipe> ReadCncCsv(string path)
        {
            string fileName = Path.GetFileName(path);
            try
            {
                return ParseCncCsv(File.ReadAllLines(path, Encoding.UTF8), fileName);
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                throw new InvalidDataException(fileName + " could not be read: " + ex.Message, ex);
            }
        }

        /// <summary>The channels of the older single file, CncRecipe.csv or else CncRecipe.json.</summary>
        private List<CncChannelRecipe> LoadOlderCncRecipe()
        {
            string csvPath = Path.Combine(_dataDirectory, CncRecipeCsvFile);
            if (File.Exists(csvPath))
            {
                return ReadCncCsv(csvPath);
            }

            string jsonPath = Path.Combine(_dataDirectory, CncRecipeLegacyJsonFile);
            if (!File.Exists(jsonPath))
            {
                return new List<CncChannelRecipe>();
            }

            try
            {
                var file = JsonConvert.DeserializeObject<CncRecipeFile>(File.ReadAllText(jsonPath, Encoding.UTF8));
                List<CncChannelRecipe> channels = file?.Channels ?? new List<CncChannelRecipe>();
                RenameOldCncAxes(channels);
                return channels;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException(CncRecipeLegacyJsonFile + " could not be read: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Writes the older file's channels to their own files: all of them or none, so that a
        /// channel is never left out of what is read from then on. The channel files do not hold X2
        /// and Z2, so the inspection files are written first: the older file's values are in use there.
        /// </summary>
        private void WriteCncChannelFiles(IReadOnlyList<CncChannelRecipe> channels)
        {
            var written = new List<string>();
            try
            {
                if (channels.Count > 0)
                {
                    List<CncPositionRecipe> inspection = InspectionPositions(channels);
                    foreach (CncInspectionStage stage in new[] { CncInspectionStage.PreInspection, CncInspectionStage.PostInspection })
                    {
                        string path = Path.Combine(_dataDirectory, CncInspectionFile(stage));
                        if (!File.Exists(path))
                        {
                            File.WriteAllText(path + ".tmp", BuildCncInspectionCsv(inspection), Encoding.UTF8);
                            File.Move(path + ".tmp", path);
                        }
                    }
                }

                foreach (IGrouping<int, CncChannelRecipe> group in channels.GroupBy(c => c.PlcChannel))
                {
                    string path = Path.Combine(_dataDirectory, CncChannelFile(group.Key));
                    File.WriteAllText(path + ".tmp", BuildCncCsv(group), Encoding.UTF8);
                    File.Move(path + ".tmp", path);
                    written.Add(path);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The channels are still usable; the files are written the next time, or on Save.
                foreach (string path in written)
                {
                    File.Delete(path);
                }
            }
        }
        /// <summary>The older CncRecipe.json names the B and C axes A and R.</summary>
        private static void RenameOldCncAxes(IEnumerable<CncChannelRecipe> channels)
        {
            foreach (CncChannelRecipe channel in channels)
            {
                foreach (CncAxisRecipe axis in channel.Axes ?? new List<CncAxisRecipe>())
                {
                    axis.Axis = CncChannelRecipe.CurrentName(axis.Axis);
                    axis.Servo = CncChannelRecipe.CurrentServoName(axis.Servo);
                }

                foreach (CncPositionRecipe position in channel.Positions ?? new List<CncPositionRecipe>())
                {
                    position.Values = position.Values?.ToDictionary(
                        v => CncChannelRecipe.CurrentName(v.Key), v => v.Value, StringComparer.OrdinalIgnoreCase);
                    position.Motion = position.Motion?.ToDictionary(
                        m => CncChannelRecipe.CurrentName(m.Key), m => m.Value, StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        public RecipeSaveResult SaveCncRecipe(IReadOnlyList<CncChannelRecipe> channels)
        {
            if (channels == null)
            {
                throw new ArgumentNullException(nameof(channels));
            }

            IReadOnlyList<CncChannelRecipe> oldChannels = LoadCncRecipe();
            bool changed = false;

            foreach (IGrouping<int, CncChannelRecipe> group in channels.GroupBy(c => c.PlcChannel))
            {
                string fileName = CncChannelFile(group.Key);
                string csvPath = Path.Combine(_dataDirectory, fileName);
                string oldCsv = File.Exists(csvPath) ? File.ReadAllText(csvPath, Encoding.UTF8) : string.Empty;

                string newCsv = BuildCncCsv(group);
                if (!string.IsNullOrEmpty(oldCsv) && Normalize(oldCsv).Equals(Normalize(newCsv), StringComparison.Ordinal))
                {
                    continue;
                }

                WriteTextDual(csvPath, fileName, newCsv);
                changed = true;

                // One edit-log row per channel position: "Channel 1.Home", then its four values on each axis.
                string[] headers = new[] { "Position" }.Concat(CncChannelRecipe.ValueColumns(CncChannelRecipe.TeachAxisNames)).ToArray();
                AppendEditLog(fileName, headers,
                    CncLogRows(oldChannels.Where(c => c.PlcChannel == group.Key).ToList(), CncChannelRecipe.TeachAxisNames),
                    CncLogRows(group.ToList(), CncChannelRecipe.TeachAxisNames));
            }

            return changed
                ? RecipeSaveResult.Saved("Data saved successfully !")
                : RecipeSaveResult.NoChanges("No data modified !");
        }
        private static string BuildCncCsv(IEnumerable<CncChannelRecipe> channels)
        {
            var sb = new StringBuilder();
            IReadOnlyList<string> axes = CncChannelRecipe.TeachAxisNames;
            sb.AppendLine(string.Join(",", CncCsvFixedColumns.Concat(CncChannelRecipe.ValueColumns(axes))));

            foreach (CncChannelRecipe channel in channels)
            {
                string name = channel.Name ?? string.Empty;
                string plc = channel.PlcChannel.ToString(CultureInfo.InvariantCulture);

                // The servo goes in the axis's position cell; its other three stay blank.
                var servoCells = axes.SelectMany(axis => new[]
                {
                    EscapeCsv(channel.Axes?.FirstOrDefault(a => string.Equals(a.Axis, axis, StringComparison.OrdinalIgnoreCase))?.Servo ?? string.Empty),
                    string.Empty, string.Empty, string.Empty,
                });
                sb.AppendLine(string.Join(",", new[] { EscapeCsv(name), plc, CncServoRowMarker }.Concat(servoCells)));

                foreach (CncPositionRecipe position in channel.Positions ?? new List<CncPositionRecipe>())
                {
                    var valueCells = CncValues(position, axes).Select(value => value.ToString("R", CultureInfo.InvariantCulture));
                    sb.AppendLine(string.Join(",", new[] { EscapeCsv(name), plc, EscapeCsv(position.Name ?? string.Empty) }.Concat(valueCells)));
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Data\CncPreInspectionRecipe.csv / CncPostInspectionRecipe.csv: header <c>Position</c>,
        /// then the four columns of X2 and of Z2, one row per position, for both channels. Before
        /// the first Save there is no file, and the positions are the first channel's in
        /// CncChannel{n}Recipe.csv. A file with a Channel column gives its first channel's rows.
        /// </summary>
        public IReadOnlyList<CncPositionRecipe> LoadCncInspectionRecipe(CncInspectionStage stage)
        {
            string fileName = CncInspectionFile(stage);
            string csvPath = Path.Combine(_dataDirectory, fileName);
            if (!File.Exists(csvPath))
            {
                return InspectionPositions(LoadCncRecipe());
            }

            try
            {
                return ParseCncInspectionCsv(File.ReadAllLines(csvPath, Encoding.UTF8), fileName);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new InvalidDataException(fileName + " could not be read: " + ex.Message, ex);
            }
        }

        public RecipeSaveResult SaveCncInspectionRecipe(CncInspectionStage stage, IReadOnlyList<CncPositionRecipe> positions)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            string fileName = CncInspectionFile(stage);
            string csvPath = Path.Combine(_dataDirectory, fileName);
            IReadOnlyList<CncPositionRecipe> oldPositions = LoadCncInspectionRecipe(stage);
            string oldCsv = File.Exists(csvPath) ? File.ReadAllText(csvPath, Encoding.UTF8) : string.Empty;

            IReadOnlyList<string> axes = CncChannelRecipe.InspectionAxisNames;
            string[] headers = new[] { "Position" }.Concat(CncChannelRecipe.ValueColumns(axes)).ToArray();
            string newCsv = BuildCncInspectionCsv(positions);
            if (!string.IsNullOrEmpty(oldCsv) && Normalize(oldCsv).Equals(Normalize(newCsv), StringComparison.Ordinal))
            {
                return RecipeSaveResult.NoChanges("No data modified !");
            }

            WriteTextDual(csvPath, fileName, newCsv);

            // The edit log names each row as the CNC recipe's does: "Pre-Inspection.Safe_Pos".
            string table = stage == CncInspectionStage.PreInspection ? "Pre-Inspection" : "Post-Inspection";
            AppendEditLog(fileName, headers,
                CncLogRows(new[] { new CncChannelRecipe { Name = table, Positions = oldPositions.ToList() } }, axes),
                CncLogRows(new[] { new CncChannelRecipe { Name = table, Positions = positions.ToList() } }, axes));
            return RecipeSaveResult.Saved("Data saved successfully !");
        }

        /// <summary>The first channel's X2 and Z2: what an inspection view shows while it has no file.</summary>
        private static List<CncPositionRecipe> InspectionPositions(IReadOnlyList<CncChannelRecipe> channels)
        {
            CncChannelRecipe first = channels
                .OrderBy(c => c.PlcChannel < 1)
                .ThenBy(c => c.PlcChannel)
                .FirstOrDefault();
            return (first?.Positions ?? new List<CncPositionRecipe>()).Select(InspectionPosition).ToList();
        }

        private static string BuildCncInspectionCsv(IReadOnlyList<CncPositionRecipe> positions)
        {
            IReadOnlyList<string> axes = CncChannelRecipe.InspectionAxisNames;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", new[] { "Position" }.Concat(CncChannelRecipe.ValueColumns(axes))));
            foreach (CncPositionRecipe position in positions)
            {
                var valueCells = CncValues(position, axes).Select(value => value.ToString("R", CultureInfo.InvariantCulture));
                sb.AppendLine(string.Join(",", new[] { EscapeCsv(position.Name ?? string.Empty) }.Concat(valueCells)));
            }

            return sb.ToString();
        }

        /// <summary>The servo of an X2 or Z2 the file has no column for: the CNC axis's own id; else none.</summary>
        private static string DefaultInspectionServo(int plcChannel, string axis)
            => plcChannel >= 1 && CncChannelRecipe.InspectionAxisNames.Contains(axis)
                ? "CNC" + plcChannel.ToString(CultureInfo.InvariantCulture) + "_" + axis
                : string.Empty;

        private static string CncInspectionFile(CncInspectionStage stage)
            => stage == CncInspectionStage.PreInspection ? CncPreInspectionCsvFile : CncPostInspectionCsvFile;

        /// <summary>A copy of the position with its inspection axes only.</summary>
        private static CncPositionRecipe InspectionPosition(CncPositionRecipe source)
        {
            var position = new CncPositionRecipe { Name = source.Name };
            foreach (string axis in CncChannelRecipe.InspectionAxisNames)
            {
                double value = 0;
                source.Values?.TryGetValue(axis, out value);
                CncAxisMotion motion = null;
                source.Motion?.TryGetValue(axis, out motion);

                position.Values[axis] = value;
                position.Motion[axis] = new CncAxisMotion
                {
                    Speed = motion?.Speed ?? 0,
                    Acceleration = motion?.Acceleration ?? 0,
                    Deceleration = motion?.Deceleration ?? 0,
                };
            }

            return position;
        }

        /// <summary>The positions of an inspection file; a column it lacks and a blank cell are 0.</summary>
        private static List<CncPositionRecipe> ParseCncInspectionCsv(string[] lines, string fileName)
        {
            var result = new List<CncPositionRecipe>();
            int headerLine = Array.FindIndex(lines, l => !string.IsNullOrWhiteSpace(l));
            if (headerLine < 0)
            {
                return result;
            }

            List<string> header = SplitCsvLine(lines[headerLine]);
            Func<string, int> column = name => header.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
            int positionCol = column("Position");
            int channelCol = column("Channel");
            if (positionCol < 0)
            {
                throw new InvalidDataException(fileName + " has no Position column in its header.");
            }

            string firstChannel = null;
            for (int i = headerLine + 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                List<string> cells = SplitCsvLine(lines[i]);
                if (channelCol >= 0)
                {
                    string channel = GetCsvCell(cells, channelCol);
                    firstChannel = firstChannel ?? channel;
                    if (!channel.Equals(firstChannel, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                int line = i + 1;
                double Number(string key)
                {
                    string text = GetCsvCell(cells, column(key));
                    if (text.Length == 0)
                    {
                        return 0;
                    }

                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    {
                        throw new InvalidDataException(fileName + " line " + line + ": " + key + " '" + text + "' is not a number.");
                    }

                    return value;
                }

                var position = new CncPositionRecipe { Name = GetCsvCell(cells, positionCol) };
                foreach (string axis in CncChannelRecipe.InspectionAxisNames)
                {
                    position.Values[axis] = Number(axis);
                    position.Motion[axis] = new CncAxisMotion
                    {
                        Speed = Number(CncChannelRecipe.SpeedColumn(axis)),
                        Acceleration = Number(CncChannelRecipe.AccelerationColumn(axis)),
                        Deceleration = Number(CncChannelRecipe.DecelerationColumn(axis)),
                    };
                }

                result.Add(position);
            }

            return result;
        }

        private static List<CncChannelRecipe> ParseCncCsv(string[] lines, string fileName)
        {
            var result = new List<CncChannelRecipe>();
            var byName = new Dictionary<string, CncChannelRecipe>(StringComparer.OrdinalIgnoreCase);

            int headerLine = Array.FindIndex(lines, l => !string.IsNullOrWhiteSpace(l));
            if (headerLine < 0)
            {
                return result;
            }

            // Columns are found by header name, so their order does not matter.
            // A file saved before the B and C axes were renamed has A... and R... columns.
            List<string> header = SplitCsvLine(lines[headerLine]).Select(CncChannelRecipe.CurrentName).ToList();
            int channelCol = header.FindIndex(h => h.Equals("Channel", StringComparison.OrdinalIgnoreCase));
            int plcCol = header.FindIndex(h => h.Equals("PlcChannel", StringComparison.OrdinalIgnoreCase));
            int positionCol = header.FindIndex(h => h.Equals("Position", StringComparison.OrdinalIgnoreCase));
            if (channelCol < 0 || positionCol < 0)
            {
                throw new InvalidDataException(fileName + " has no Channel / Position column in its header.");
            }

            var axisCol = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in CncChannelRecipe.ValueColumns())
            {
                int col = header.FindIndex(h => h.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (col >= 0)
                {
                    axisCol[key] = col;
                }
            }

            for (int i = headerLine + 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                List<string> cells = SplitCsvLine(lines[i]);
                string channelName = GetCsvCell(cells, channelCol);
                string positionName = GetCsvCell(cells, positionCol);
                if (channelName.Length == 0)
                {
                    throw new InvalidDataException(fileName + " line " + (i + 1) + " has no channel name.");
                }

                if (!byName.TryGetValue(channelName, out CncChannelRecipe channel))
                {
                    channel = new CncChannelRecipe { Name = channelName };
                    byName[channelName] = channel;
                    result.Add(channel);
                }

                string plcText = GetCsvCell(cells, plcCol);
                if (plcText.Length > 0)
                {
                    if (!int.TryParse(plcText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int plc))
                    {
                        throw new InvalidDataException(fileName + " line " + (i + 1) + ": PlcChannel '" + plcText + "' is not a number.");
                    }

                    channel.PlcChannel = plc;
                }

                if (positionName.Equals(CncServoRowMarker, StringComparison.OrdinalIgnoreCase))
                {
                    channel.Axes = CncChannelRecipe.AxisNames
                        .Select(axis => new CncAxisRecipe
                        {
                            Axis = axis,
                            Servo = axisCol.TryGetValue(axis, out int col)
                                ? CncChannelRecipe.CurrentServoName(GetCsvCell(cells, col))
                                : DefaultInspectionServo(channel.PlcChannel, axis),
                        })
                        .ToList();
                    continue;
                }

                var position = new CncPositionRecipe { Name = positionName };
                int line = i + 1;

                double Number(string key)
                {
                    string text = axisCol.TryGetValue(key, out int col) ? GetCsvCell(cells, col) : string.Empty;
                    if (text.Length == 0)
                    {
                        return 0;
                    }

                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    {
                        throw new InvalidDataException(fileName + " line " + line + ": " + key + " '" + text + "' is not a number.");
                    }

                    return value;
                }

                foreach (string axis in CncChannelRecipe.AxisNames)
                {
                    position.Values[axis] = Number(axis);
                    position.Motion[axis] = new CncAxisMotion
                    {
                        Speed = Number(CncChannelRecipe.SpeedColumn(axis)),
                        Acceleration = Number(CncChannelRecipe.AccelerationColumn(axis)),
                        Deceleration = Number(CncChannelRecipe.DecelerationColumn(axis)),
                    };
                }

                channel.Positions.Add(position);
            }

            return result;
        }

        /// <summary>A position's numbers, four per axis given, in ValueColumns order; what is not set is 0.</summary>
        private static IEnumerable<double> CncValues(CncPositionRecipe position, IReadOnlyList<string> axes)
        {
            foreach (string axis in axes)
            {
                double value = 0;
                position.Values?.TryGetValue(axis, out value);
                CncAxisMotion motion = null;
                position.Motion?.TryGetValue(axis, out motion);

                yield return value;
                yield return motion?.Speed ?? 0;
                yield return motion?.Acceleration ?? 0;
                yield return motion?.Deceleration ?? 0;
            }
        }

        private static string GetCsvCell(List<string> cells, int index)
        {
            return index >= 0 && index < cells.Count ? cells[index].Trim() : string.Empty;
        }

        /// <summary>Splits one CSV line, honouring "quoted, fields" and "" as an escaped quote.</summary>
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
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            cell.Append('"');
                            i++;
                        }
                        else
                        {
                            quoted = false;
                        }
                    }
                    else
                    {
                        cell.Append(c);
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == ',')
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                }
                else
                {
                    cell.Append(c);
                }
            }

            cells.Add(cell.ToString());
            return cells;
        }

        private static List<string[]> CncLogRows(IReadOnlyList<CncChannelRecipe> channels, IReadOnlyList<string> axes)
        {
            return channels
                .SelectMany(channel => (channel.Positions ?? new List<CncPositionRecipe>()).Select(position =>
                    new[] { channel.Name + "." + position.Name }
                        .Concat(CncValues(position, axes).Select(value => value.ToString(CultureInfo.InvariantCulture)))
                        .ToArray()))
                .ToList();
        }

        private static DynamicTableDocument ParseDynamicJson(string jsonContent, string defaultTitle, string[] identifierKeys = null)
        {
            var token = JToken.Parse(jsonContent);
            if (token is JArray jArray)
            {
                return ParseDynamicJArray(jArray, defaultTitle, identifierKeys);
            }
            else if (token is JObject jObj)
            {
                string title = jObj["Title"]?.ToString() ?? defaultTitle;
                var columns = new List<DynamicColumnSchema>();
                bool hasExplicitColumns = jObj["Columns"] is JArray colsArray && colsArray.Count > 0;

                if (hasExplicitColumns)
                {
                    var explicitCols = (JArray)jObj["Columns"];
                    foreach (var colToken in explicitCols)
                    {
                        if (colToken is JObject colObj)
                        {
                            string key = colObj["Key"]?.ToString() ?? string.Empty;
                            string colTitle = colObj["Title"]?.ToString() ?? key;
                            bool isReadOnly = colObj["IsReadOnly"] != null && (bool)colObj["IsReadOnly"];
                            bool isIdentifier = colObj["IsIdentifier"] != null && (bool)colObj["IsIdentifier"];
                            bool validationEnabled = colObj["ValidationEnabled"] == null || (bool)colObj["ValidationEnabled"];
                            ColumnDataType dataType = ColumnDataType.Text;
                            if (colObj["DataType"] != null && Enum.TryParse<ColumnDataType>(colObj["DataType"].ToString(), true, out var parsedType))
                            {
                                dataType = parsedType;
                            }
                            columns.Add(new DynamicColumnSchema
                            {
                                Key = key,
                                Title = colTitle,
                                IsReadOnly = isReadOnly,
                                IsIdentifier = isIdentifier,
                                DataType = dataType,
                                ValidationEnabled = validationEnabled
                            });
                        }
                    }
                }

                var rows = new List<Dictionary<string, string>>();
                if (jObj["Rows"] is JArray rowsArray)
                {
                    foreach (var rowToken in rowsArray)
                    {
                        if (rowToken is JObject rowObj)
                        {
                            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var prop in rowObj.Properties())
                            {
                                dict[prop.Name] = prop.Value?.ToString() ?? string.Empty;
                            }
                            rows.Add(dict);
                        }
                    }
                }

                if (!hasExplicitColumns && rows.Count > 0 && jObj["Rows"] is JArray fallbackRows)
                {
                    return ParseDynamicJArray(fallbackRows, title, identifierKeys);
                }

                return new DynamicTableDocument
                {
                    Title = title,
                    HasMissingColumnSchema = !hasExplicitColumns,
                    MissingSchemaMessage = !hasExplicitColumns ? "Configuration file '" + title + "' is missing an explicit 'Columns' schema definition. Please add explicit column definitions ('Key', 'Title', 'IsReadOnly', 'IsIdentifier', 'DataType', 'ValidationEnabled') to prevent schema ambiguity." : string.Empty,
                    Columns = columns,
                    Rows = rows
                };
            }

            return new DynamicTableDocument { Title = defaultTitle };
        }

        private static DynamicTableDocument ParseDynamicJArray(JArray jArray, string defaultTitle, string[] identifierKeys = null)
        {
            var discoveredKeys = new List<string>();
            var rows = new List<Dictionary<string, string>>();

            foreach (var item in jArray)
            {
                if (item is JObject rowObj)
                {
                    var rowDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var prop in rowObj.Properties())
                    {
                        if (!discoveredKeys.Contains(prop.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            discoveredKeys.Add(prop.Name);
                        }
                        rowDict[prop.Name] = prop.Value?.ToString() ?? string.Empty;
                    }
                    rows.Add(rowDict);
                }
            }

            var columns = new List<DynamicColumnSchema>();
            for (int i = 0; i < discoveredKeys.Count; i++)
            {
                string key = discoveredKeys[i];
                bool isIdent = identifierKeys != null && identifierKeys.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (identifierKeys == null && i == 0) isIdent = true;

                columns.Add(new DynamicColumnSchema
                {
                    Key = key,
                    Title = key,
                    IsReadOnly = isIdent,
                    IsIdentifier = isIdent,
                    DataType = ColumnDataType.Text,
                    ValidationEnabled = true
                });
            }

            return new DynamicTableDocument
            {
                Title = defaultTitle,
                HasMissingColumnSchema = true,
                MissingSchemaMessage = "Configuration file '" + defaultTitle + "' is missing an explicit 'Columns' schema definition. Please add explicit column definitions ('Key', 'Title', 'IsReadOnly', 'IsIdentifier', 'DataType', 'ValidationEnabled') to prevent schema ambiguity.",
                Columns = columns,
                Rows = rows
            };
        }

        private static List<string[]> ReadCsvRows(string path)
        {
            string[] lines = ReadCsvLines(path);
            if (lines.Length <= 1)
            {
                return new List<string[]>(0);
            }

            return ParseRows(lines.Skip(1));
        }

        private static string[] ReadCsvLines(string path)
        {
            if (!File.Exists(path))
            {
                return new string[0];
            }

            return File.ReadAllLines(path, Encoding.UTF8)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToArray();
        }

        private static List<string[]> ParseRows(IEnumerable<string> lines)
        {
            var result = new List<string[]>();
            foreach (var line in lines)
            {
                var parts = line.Split(',').Select(p => p.Trim()).ToArray();
                result.Add(parts);
            }

            return result;
        }

        private static string GetCell(string[] row, int index)
        {
            if (row == null || index < 0 || index >= row.Length)
            {
                return string.Empty;
            }

            return row[index];
        }

        private static string Normalize(string text)
        {
            if (text == null)
            {
                return string.Empty;
            }

            return text.Replace("\r\n", "\n").Trim();
        }

        private void AppendEditLog(string sourceFile, string[] headers, List<string[]> oldRows, List<string[]> newRows)
        {
            var changes = CollectChanges(headers, oldRows, newRows);
            if (changes.Count == 0)
            {
                return;
            }

            string logPath = Path.Combine(_dataDirectory, EditLogFile);
            bool writeHeader = !File.Exists(logPath);

            using (var writer = new StreamWriter(logPath, true, Encoding.UTF8))
            {
                if (writeHeader)
                {
                    writer.WriteLine("Timestamp,User,Mode,SourceFile,Row,Column,OldValue,NewValue");
                }

                string user = string.IsNullOrWhiteSpace(_appSession.UserName) ? "Unknown" : _appSession.UserName;
                string mode = string.IsNullOrWhiteSpace(_appSession.Role) ? "Unknown" : _appSession.Role;
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

                foreach (var change in changes)
                {
                    writer.WriteLine(string.Join(",",
                        EscapeCsv(timestamp),
                        EscapeCsv(user),
                        EscapeCsv(mode),
                        EscapeCsv(sourceFile),
                        EscapeCsv(change.RowIdentity),
                        EscapeCsv(change.Parameter),
                        EscapeCsv(change.OldValue),
                        EscapeCsv(change.NewValue)));
                }
            }
        }

        private static List<RecipeChange> CollectChanges(string[] headers, List<string[]> oldRows, List<string[]> newRows)
        {
            var result = new List<RecipeChange>();
            int count = Math.Max(oldRows.Count, newRows.Count);

            for (int r = 0; r < count; r++)
            {
                string[] oldRow = r < oldRows.Count ? oldRows[r] : null;
                string[] newRow = r < newRows.Count ? newRows[r] : null;
                string rowIdentity = GetCell(newRow, 0);
                if (string.IsNullOrWhiteSpace(rowIdentity))
                {
                    rowIdentity = GetCell(oldRow, 0);
                }

                if (string.IsNullOrWhiteSpace(rowIdentity))
                {
                    rowIdentity = "Row_" + (r + 1);
                }

                int colCount = Math.Max(headers.Length, Math.Max(oldRow != null ? oldRow.Length : 0, newRow != null ? newRow.Length : 0));
                for (int c = 1; c < colCount; c++)
                {
                    string parameter = c < headers.Length ? headers[c] : "Col_" + c;
                    string oldVal = GetCell(oldRow, c);
                    string newVal = GetCell(newRow, c);

                    if (!oldVal.Equals(newVal, StringComparison.Ordinal))
                    {
                        result.Add(new RecipeChange
                        {
                            RowIdentity = rowIdentity,
                            Parameter = parameter,
                            OldValue = oldVal,
                            NewValue = newVal,
                        });
                    }
                }
            }

            return result;
        }

        private static string EscapeCsv(string field)
        {
            if (field == null)
            {
                return string.Empty;
            }

            if (field.Contains(",") || field.Contains("\"") || field.Contains("\n"))
            {
                return "\"" + field.Replace("\"", "\"\"") + "\"";
            }

            return field;
        }

        private sealed class RecipeChange
        {
            public string RowIdentity { get; set; }
            public string Parameter { get; set; }
            public string OldValue { get; set; }
            public string NewValue { get; set; }
        }
    }
}
