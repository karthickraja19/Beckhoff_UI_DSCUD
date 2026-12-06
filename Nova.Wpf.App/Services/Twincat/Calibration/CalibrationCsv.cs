using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Nova.Abstractions.Services;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// The calibration teach tables as CSV (Data\Calibration\*.csv): one row per station, or one
    /// row per point where a station has several. Every row repeats its station number and its
    /// Taught flag, so a line stands alone. Columns are found by their header name, so their
    /// order does not matter. Numbers are written round-trip, with a dot (invariant culture).
    /// <code>
    /// NinePoint.csv            Station,Taught,X,Y
    /// NeedleModule.csv         Station,Taught,X,Y,Z
    /// FiveAxisTranslation.csv  Station,Taught,Point,X,Y
    /// FiveAxisRotation.csv     Station,Taught,Point,A,C,X,Y,Z
    /// CameraNeedle.csv         Station,Taught,Group,Point,X,Y        (Group = Glue or Vision)
    /// </code>
    /// A station that has no points is one row with the Point cell blank.
    /// Each Parse... throws InvalidDataException, naming the file and the line, for a file that
    /// is not a table of its kind.
    /// </summary>
    internal static class CalibrationCsv
    {
        // ------------------------------------------------------------------
        // Nine point
        // ------------------------------------------------------------------

        public static string BuildNinePoint(IReadOnlyList<NinePointTeach> stations)
        {
            var lines = new List<string> { "Station,Taught,X,Y" };
            foreach (NinePointTeach s in stations)
                lines.Add(Join(s.Station.ToString(CultureInfo.InvariantCulture), Flag(s.Taught), Num(s.X), Num(s.Y)));

            return Text(lines);
        }

        public static List<NinePointTeach> ParseNinePoint(string[] fileLines, string file)
        {
            var result = new List<NinePointTeach>();
            foreach (Row row in Table.Read(fileLines, file, "Station").Rows)
            {
                result.Add(new NinePointTeach
                {
                    Station = row.Station(),
                    Taught = row.Flag("Taught"),
                    X = row.Number("X"),
                    Y = row.Number("Y"),
                });
            }

            return result;
        }

        // ------------------------------------------------------------------
        // Needle module
        // ------------------------------------------------------------------

        public static string BuildNeedleModule(IReadOnlyList<NeedleModuleTeach> stations)
        {
            var lines = new List<string> { "Station,Taught,X,Y,Z" };
            foreach (NeedleModuleTeach s in stations)
                lines.Add(Join(s.Station.ToString(CultureInfo.InvariantCulture), Flag(s.Taught), Num(s.X), Num(s.Y), Num(s.Z)));

            return Text(lines);
        }

        public static List<NeedleModuleTeach> ParseNeedleModule(string[] fileLines, string file)
        {
            var result = new List<NeedleModuleTeach>();
            foreach (Row row in Table.Read(fileLines, file, "Station").Rows)
            {
                result.Add(new NeedleModuleTeach
                {
                    Station = row.Station(),
                    Taught = row.Flag("Taught"),
                    X = row.Number("X"),
                    Y = row.Number("Y"),
                    Z = row.Number("Z"),
                });
            }

            return result;
        }

        // ------------------------------------------------------------------
        // 5 axis translation
        // ------------------------------------------------------------------

        public static string BuildFiveAxisTranslation(IReadOnlyList<FiveAxisTranslation> stations)
        {
            var lines = new List<string> { "Station,Taught,Point,X,Y" };
            foreach (FiveAxisTranslation s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                if (s.Points == null || s.Points.Count == 0)
                {
                    lines.Add(Join(station, Flag(s.Taught), string.Empty, string.Empty, string.Empty));
                    continue;
                }

                foreach (FiveAxisTranslationPoint p in s.Points)
                    lines.Add(Join(station, Flag(s.Taught), p.Name, Num(p.X), Num(p.Y)));
            }

            return Text(lines);
        }

        public static List<FiveAxisTranslation> ParseFiveAxisTranslation(string[] fileLines, string file)
        {
            var result = new List<FiveAxisTranslation>();
            foreach (Row row in Table.Read(fileLines, file, "Station", "Point").Rows)
            {
                FiveAxisTranslation station = StationOf(result, row, s => s.Station, n => new FiveAxisTranslation { Station = n },
                    (s, taught) => s.Taught = taught);

                // A row with no name but values is still a point; the service numbers the rows.
                if (row.HasAny("Point", "X", "Y"))
                    station.Points.Add(new FiveAxisTranslationPoint { Name = row.Text("Point"), X = row.Number("X"), Y = row.Number("Y") });
            }

            return result;
        }

        // ------------------------------------------------------------------
        // 5 axis rotation
        // ------------------------------------------------------------------

        public static string BuildFiveAxisRotation(IReadOnlyList<FiveAxisRotation> stations)
        {
            var lines = new List<string> { "Station,Taught,Point,A,C,X,Y,Z" };
            foreach (FiveAxisRotation s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                if (s.Points == null || s.Points.Count == 0)
                {
                    lines.Add(Join(station, Flag(s.Taught), string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty));
                    continue;
                }

                foreach (FiveAxisRotationPoint p in s.Points)
                    lines.Add(Join(station, Flag(s.Taught), p.Name, Num(p.A), Num(p.C), Num(p.X), Num(p.Y), Num(p.Z)));
            }

            return Text(lines);
        }

        public static List<FiveAxisRotation> ParseFiveAxisRotation(string[] fileLines, string file)
        {
            var result = new List<FiveAxisRotation>();
            foreach (Row row in Table.Read(fileLines, file, "Station", "Point").Rows)
            {
                FiveAxisRotation station = StationOf(result, row, s => s.Station, n => new FiveAxisRotation { Station = n },
                    (s, taught) => s.Taught = taught);

                if (row.HasAny("Point", "A", "C", "X", "Y", "Z"))
                {
                    station.Points.Add(new FiveAxisRotationPoint
                    {
                        Name = row.Text("Point"),
                        A = row.Number("A"),
                        C = row.Number("C"),
                        X = row.Number("X"),
                        Y = row.Number("Y"),
                        Z = row.Number("Z"),
                    });
                }
            }

            return result;
        }

        // ------------------------------------------------------------------
        // Camera needle
        // ------------------------------------------------------------------

        private const string GlueGroup = "Glue";
        private const string VisionGroup = "Vision";

        public static string BuildCameraNeedle(IReadOnlyList<CameraNeedleTeach> stations)
        {
            var lines = new List<string> { "Station,Taught,Group,Point,X,Y" };
            foreach (CameraNeedleTeach s in stations)
            {
                string station = s.Station.ToString(CultureInfo.InvariantCulture);
                int before = lines.Count;
                foreach (TeachPoint p in s.Glue ?? new List<TeachPoint>())
                    lines.Add(Join(station, Flag(s.Taught), GlueGroup, p.Name, Num(p.X), Num(p.Y)));
                foreach (TeachPoint p in s.Vision ?? new List<TeachPoint>())
                    lines.Add(Join(station, Flag(s.Taught), VisionGroup, p.Name, Num(p.X), Num(p.Y)));

                if (lines.Count == before)
                    lines.Add(Join(station, Flag(s.Taught), string.Empty, string.Empty, string.Empty, string.Empty));
            }

            return Text(lines);
        }

        public static List<CameraNeedleTeach> ParseCameraNeedle(string[] fileLines, string file)
        {
            var result = new List<CameraNeedleTeach>();
            foreach (Row row in Table.Read(fileLines, file, "Station", "Group", "Point").Rows)
            {
                CameraNeedleTeach station = StationOf(result, row, s => s.Station, n => new CameraNeedleTeach { Station = n },
                    (s, taught) => s.Taught = taught);

                string group = row.Text("Group");
                if (group.Length == 0)
                    continue;

                var point = new TeachPoint { Name = row.Text("Point"), X = row.Number("X"), Y = row.Number("Y") };
                if (group.Equals(GlueGroup, StringComparison.OrdinalIgnoreCase))
                    station.Glue.Add(point);
                else if (group.Equals(VisionGroup, StringComparison.OrdinalIgnoreCase))
                    station.Vision.Add(point);
                else
                    throw row.Error("Group '" + group + "' is not Glue or Vision.");
            }

            return result;
        }

        // ------------------------------------------------------------------
        // Reading
        // ------------------------------------------------------------------

        /// <summary>The station a row belongs to: the first row of a station creates it and sets its Taught.</summary>
        private static T StationOf<T>(List<T> stations, Row row, Func<T, int> numberOf, Func<int, T> create, Action<T, bool> setTaught)
            where T : class
        {
            int number = row.Station();
            T station = stations.FirstOrDefault(s => numberOf(s) == number);
            if (station == null)
            {
                station = create(number);
                setTaught(station, row.Flag("Taught"));
                stations.Add(station);
            }

            return station;
        }

        private sealed class Table
        {
            private readonly Dictionary<string, int> _columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            public string File { get; private set; }

            public List<Row> Rows { get; } = new List<Row>();

            public int ColumnOf(string name)
            {
                int index;
                return _columns.TryGetValue(name, out index) ? index : -1;
            }

            /// <summary>The rows under the first non-empty line, which names the columns; every <paramref name="required"/> one must be there.</summary>
            public static Table Read(string[] fileLines, string file, params string[] required)
            {
                var table = new Table { File = file };
                int header = Array.FindIndex(fileLines, l => !string.IsNullOrWhiteSpace(l));
                if (header < 0)
                    return table;

                List<string> names = Split(fileLines[header]);
                for (int i = 0; i < names.Count; i++)
                    table._columns[names[i].Trim()] = i;

                foreach (string column in required)
                {
                    if (table.ColumnOf(column) < 0)
                        throw new InvalidDataException(Path.GetFileName(file) + " has no " + column + " column in its header.");
                }

                for (int i = header + 1; i < fileLines.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(fileLines[i]))
                        table.Rows.Add(new Row(table, Split(fileLines[i]), i + 1));
                }

                return table;
            }
        }

        private sealed class Row
        {
            private readonly Table _table;
            private readonly List<string> _cells;
            private readonly int _line;

            public Row(Table table, List<string> cells, int line)
            {
                _table = table;
                _cells = cells;
                _line = line;
            }

            public InvalidDataException Error(string message)
            {
                return new InvalidDataException(Path.GetFileName(_table.File) + " line " + _line + ": " + message);
            }

            public string Text(string column)
            {
                int index = _table.ColumnOf(column);
                return index >= 0 && index < _cells.Count ? _cells[index].Trim() : string.Empty;
            }

            public int Station()
            {
                string text = Text("Station");
                int value;
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 1)
                    throw Error("Station '" + text + "' is not a whole number of 1 or more.");

                return value;
            }

            /// <summary>True when any of the columns has something in it.</summary>
            public bool HasAny(params string[] columns)
            {
                return columns.Any(c => Text(c).Length > 0);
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

        // ------------------------------------------------------------------
        // Writing and the CSV mechanics
        // ------------------------------------------------------------------

        private static string Flag(bool value)
        {
            return value ? "TRUE" : "FALSE";
        }

        private static string Num(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string Join(params string[] cells)
        {
            return string.Join(",", cells.Select(Escape));
        }

        private static string Text(List<string> lines)
        {
            return string.Join("\r\n", lines) + "\r\n";
        }

        private static string Escape(string field)
        {
            if (string.IsNullOrEmpty(field))
                return string.Empty;

            return field.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
                ? "\"" + field.Replace("\"", "\"\"") + "\""
                : field;
        }

        /// <summary>Splits one line on commas, honouring "quoted, fields" and "" as an escaped quote.</summary>
        private static List<string> Split(string line)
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
    }
}
