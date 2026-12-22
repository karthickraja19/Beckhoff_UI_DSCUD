using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using Nova.Abstractions.Services;
using Nova.ViewModels.Audio;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>One coordinate in the Axis tab's table.</summary>
    public sealed class CoordinateRow
    {
        public CoordinateRow(CoordinateRecord record)
        {
            Time = record.Time.ToString("yyyy-MM-dd HH:mm:ss");
            UnitSn = record.UnitSn;
            Point = record.Point;
            Axis = record.Axis;
            Value = record.Value.ToString("0.000", CultureInfo.InvariantCulture);
            IsFail = CoordinateStatistics.IsOutOfSpec(record);
            Result = IsFail ? "NG" : "OK";
        }

        public string Time { get; }
        public string UnitSn { get; }
        public string Point { get; }
        public string Axis { get; }
        public string Value { get; }
        public string Result { get; }

        /// <summary>Outside LSL / USL: red, as every failing row on the Data page is.</summary>
        public bool IsFail { get; }
    }

    /// <summary>
    /// One row of the Axis tab's analysis table (S2.4.4.6 "axis point overall trend
    /// analysis"): one point on one axis over the window - set value, mean, standard
    /// deviation, variance, CPK and the result.
    /// </summary>
    public sealed class CoordinateSummaryRow
    {
        public CoordinateSummaryRow(string point, string axis, CoordinateStatistics stats)
        {
            PointName = point;
            AxisName = axis;
            Statistics = stats;

            SetValue = CoordinateStatistics.Format(stats.Nominal, "0.000");
            Count = stats.Count.ToString(CultureInfo.InvariantCulture);
            Mean = CoordinateStatistics.Format(stats.Mean, "0.0000");
            StdDev = CoordinateStatistics.Format(stats.StdDev, "0.000000");
            Variance = CoordinateStatistics.Format(stats.Variance, "0.00000000");
            Cpk = CoordinateStatistics.Format(stats.Cpk, "0.000");
            Ng = stats.NgCount + " / " + stats.Count;
            Result = stats.Result;
            IsFail = stats.Result == "NG";
        }

        public string PointName { get; }
        public string AxisName { get; }
        public CoordinateStatistics Statistics { get; }

        public string SetValue { get; }
        public string Count { get; }
        public string Mean { get; }
        public string StdDev { get; }
        public string Variance { get; }
        public string Cpk { get; }
        public string Ng { get; }
        public string Result { get; }
        public bool IsFail { get; }
    }

    /// <summary>
    /// The statistics of one point on one axis. The set value and limits are the latest
    /// coordinate's (the newest recipe / map values win if they were changed in the window).
    /// </summary>
    public sealed class CoordinateStatistics
    {
        public int Count { get; private set; }
        public int NgCount { get; private set; }
        public double? Nominal { get; private set; }
        public double? Lsl { get; private set; }
        public double? Usl { get; private set; }
        public double? Mean { get; private set; }

        /// <summary>Sample standard deviation (n - 1); none for a single value.</summary>
        public double? StdDev { get; private set; }

        public double? Variance { get; private set; }

        /// <summary>min(USL - mean, mean - LSL) / 3 sigma; one-sided with one limit; none without limits or spread.</summary>
        public double? Cpk { get; private set; }

        /// <summary>
        /// "NG" when a coordinate lies outside LSL / USL, "OK" when none does, "-" when no
        /// limit is set. The SOP gives no CPK threshold, so CPK alone never makes it NG.
        /// </summary>
        public string Result { get; private set; } = "-";

        public static bool IsOutOfSpec(CoordinateRecord r)
        {
            return (r.Lsl.HasValue && r.Value < r.Lsl.Value) || (r.Usl.HasValue && r.Value > r.Usl.Value);
        }

        /// <param name="records">One point on one axis, oldest first.</param>
        public static CoordinateStatistics Of(IReadOnlyList<CoordinateRecord> records)
        {
            var s = new CoordinateStatistics();
            if (records == null || records.Count == 0)
                return s;

            CoordinateRecord latest = records[records.Count - 1];
            s.Count = records.Count;
            s.Nominal = latest.Nominal;
            s.Lsl = latest.Lsl;
            s.Usl = latest.Usl;
            s.NgCount = records.Count(IsOutOfSpec);

            double mean = records.Average(r => r.Value);
            s.Mean = mean;

            if (records.Count > 1)
            {
                double variance = records.Sum(r => (r.Value - mean) * (r.Value - mean)) / (records.Count - 1);
                s.Variance = variance;
                s.StdDev = Math.Sqrt(variance);
            }

            if (s.StdDev.HasValue && s.StdDev.Value > 0)
            {
                double sigma3 = 3 * s.StdDev.Value;
                double? upper = s.Usl.HasValue ? (s.Usl.Value - mean) / sigma3 : (double?)null;
                double? lower = s.Lsl.HasValue ? (mean - s.Lsl.Value) / sigma3 : (double?)null;
                s.Cpk = upper.HasValue && lower.HasValue ? Math.Min(upper.Value, lower.Value) : upper ?? lower;
            }

            bool hasLimits = records.Any(r => r.Lsl.HasValue || r.Usl.HasValue);
            s.Result = !hasLimits ? "-" : s.NgCount > 0 ? "NG" : "OK";
            return s;
        }

        public static string Format(double? value, string format)
        {
            return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "-";
        }
    }

    /// <summary>
    /// The Axis tab - S2.4.4.6 Coordinate Data Analysis: the coordinates of one point on
    /// one axis over the time window (left), the analysis of every point and axis in the
    /// window - set value, mean, standard deviation, variance, CPK, result - and the trend
    /// of the selected one against its set value and limits (right).
    /// </summary>
    //
    // PLC TODO (Axis tab) - the HMI side is complete; the tab says "the machine does not
    // report measured coordinates" until the PLC provides the variables below and they are
    // named in Data\PlcSymbols.json (read by Nova.Wpf.App\Services\Twincat\Unit\PlcUnitDoneWatcher
    // for each finished unit; no C# change, only the map). Docs\TwinCAT_Integration.md, PLC TODO row 16.
    //  - Status.UnitDoneCount (UDINT/DINT): +1 for every finished unit - the moment the HMI
    //    reads the coordinates (shared with production rows and HIVE unit data).
    //  - Status.UnitDoneSerial (STRING): that unit's SN (the SN column; blank without it).
    //  - Coordinates.Points: per point and axis, a REAL/LREAL with the axis's ACTUAL position
    //    at that point for this unit (latched from position feedback when the move is done,
    //    not the commanded target), held until the next unit, e.g. GVL_HMI.stUnit.aPos[1].rX.
    //    Each map entry also gives Point / Axis (names on the tab) and Nominal (set value),
    //    Lsl / Usl (tolerance: OK / NG and CPK) - those are decided with the process owner.
    //  Product and Station ID are the station profile's, saved with each coordinate.
    //  Open questions: which positions to record; once per unit or every visit.
    public partial class AudioDataViewModel
    {
        private const string AxisTab = "Axis";

        private readonly ICoordinateDataSource _coordinates;
        /// <summary>The Product / Station ID choice that shows every product or station.</summary>
        public const string AllChoice = "All";

        /// <summary>How a coordinate recorded without a product or station is listed.</summary>
        private const string BlankChoice = "-";

        /// <summary>Every coordinate in the time window.</summary>
        private IReadOnlyList<CoordinateRecord> _axisAll = new CoordinateRecord[0];

        /// <summary>The coordinates of the chosen Product and Station ID: what the tab shows and exports.</summary>
        private IReadOnlyList<CoordinateRecord> _axisRecords = new CoordinateRecord[0];
        private List<CoordinateRecord> _axisSelection = new List<CoordinateRecord>();
        private bool _syncingAxisSelection;
        private bool _fillingAxisSources;

        public bool IsAxisView => SelectedView == AxisTab;

        /// <summary>S2.4.4.6 "Product": the station profile's product type each coordinate was recorded under.</summary>
        public ObservableCollection<string> AxisProducts { get; } = new ObservableCollection<string> { AllChoice };

        /// <summary>S2.4.4.6 "Station ID": the station profile's station each coordinate was recorded under.</summary>
        public ObservableCollection<string> AxisStations { get; } = new ObservableCollection<string> { AllChoice };

        [ObservableProperty]
        private string _selectedAxisProduct = AllChoice;

        [ObservableProperty]
        private string _selectedAxisStation = AllChoice;

        partial void OnSelectedAxisProductChanged(string value) => ApplyAxisSourceFilter();

        partial void OnSelectedAxisStationChanged(string value) => ApplyAxisSourceFilter();

        public ObservableCollection<string> AxisPoints { get; } = new ObservableCollection<string>();

        public ObservableCollection<string> AxisNames { get; } = new ObservableCollection<string>();

        [ObservableProperty]
        private string _selectedAxisPoint;

        [ObservableProperty]
        private string _selectedAxisName;

        partial void OnSelectedAxisPointChanged(string value) => BuildAxis();

        partial void OnSelectedAxisNameChanged(string value) => BuildAxis();

        /// <summary>The coordinates of the selected point and axis, newest first.</summary>
        public ObservableCollection<CoordinateRow> AxisRows { get; } = new ObservableCollection<CoordinateRow>();

        /// <summary>The analysis table: every point and axis measured in the window.</summary>
        public ObservableCollection<CoordinateSummaryRow> AxisSummaries { get; } = new ObservableCollection<CoordinateSummaryRow>();

        /// <summary>Picking a row in the analysis table picks its point and axis, and the other way round.</summary>
        [ObservableProperty]
        private CoordinateSummaryRow _selectedAxisSummary;

        partial void OnSelectedAxisSummaryChanged(CoordinateSummaryRow value)
        {
            if (value == null || _syncingAxisSelection)
                return;

            _syncingAxisSelection = true;
            try
            {
                SelectedAxisPoint = value.PointName;
                SelectedAxisName = value.AxisName;
            }
            finally
            {
                _syncingAxisSelection = false;
            }

            BuildAxis();
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusText))]
        private string _axisStatus = string.Empty;

        [ObservableProperty]
        private bool _hasAxisData;

        [ObservableProperty]
        private ISeries[] _axisSeries = new ISeries[0];

        [ObservableProperty]
        private Axis[] _axisXAxes = new Axis[0];

        [ObservableProperty]
        private Axis[] _axisYAxes = new Axis[0];

        private async Task LoadAxisAsync()
        {
            if (_coordinates == null)
            {
                _axisAll = new CoordinateRecord[0];
                AxisStatus = "The machine does not report measured coordinates yet, so there are none to show. "
                             + "They are recorded for each finished unit once the PLC provides them (Coordinates in PlcSymbols.json).";
                FillAxisSources();
                return;
            }

            try
            {
                _axisAll = await _coordinates.QueryAsync(StartTime, EndTime) ?? new CoordinateRecord[0];
                AxisStatus = _axisAll.Count == 0
                    ? "No coordinates were measured in this window."
                    : _axisAll.Select(r => r.UnitSn).Distinct().Count() + " units, " + _axisAll.Count + " coordinates.";
            }
            catch (Exception ex)
            {
                _axisAll = new CoordinateRecord[0];
                AxisStatus = "Coordinate data could not be read: " + ex.Message;
            }

            FillAxisSources();
        }

        private static string ChoiceOf(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? BlankChoice : value.Trim();
        }

        /// <summary>The Product and Station ID choices: All, then every one recorded in the window.</summary>
        private void FillAxisSources()
        {
            string product = SelectedAxisProduct;
            string station = SelectedAxisStation;

            _fillingAxisSources = true;
            try
            {
                AxisProducts.Clear();
                AxisProducts.Add(AllChoice);
                foreach (string p in _axisAll.Select(r => ChoiceOf(r.Product)).Distinct().OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    AxisProducts.Add(p);

                AxisStations.Clear();
                AxisStations.Add(AllChoice);
                foreach (string s in _axisAll.Select(r => ChoiceOf(r.Station)).Distinct().OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
                    AxisStations.Add(s);

                // Keep the operator's choice when the new window still has it.
                SelectedAxisProduct = AxisProducts.Contains(product) ? product : AllChoice;
                SelectedAxisStation = AxisStations.Contains(station) ? station : AllChoice;
            }
            finally
            {
                _fillingAxisSources = false;
            }

            ApplyAxisSourceFilter();
        }

        /// <summary>Narrows the window's coordinates to the chosen Product and Station ID.</summary>
        private void ApplyAxisSourceFilter()
        {
            if (_fillingAxisSources)
                return;

            string product = SelectedAxisProduct ?? AllChoice;
            string station = SelectedAxisStation ?? AllChoice;

            _axisRecords = _axisAll
                .Where(r => product == AllChoice || ChoiceOf(r.Product) == product)
                .Where(r => station == AllChoice || ChoiceOf(r.Station) == station)
                .ToList();

            FillAxisFilters();
        }

        /// <summary>The Point Name and Axis choices, and the analysis table, come from the data itself.</summary>
        private void FillAxisFilters()
        {
            string point = SelectedAxisPoint;
            string axis = SelectedAxisName;

            AxisPoints.Clear();
            foreach (string p in _axisRecords.Select(r => r.Point).Distinct().OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                AxisPoints.Add(p);

            AxisNames.Clear();
            foreach (string a in _axisRecords.Select(r => r.Axis).Distinct().OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
                AxisNames.Add(a);

            AxisSummaries.Clear();
            foreach (var group in _axisRecords
                         .GroupBy(r => new { r.Point, r.Axis })
                         .OrderBy(g => g.Key.Point, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(g => g.Key.Axis, StringComparer.OrdinalIgnoreCase))
            {
                List<CoordinateRecord> ordered = group.OrderBy(r => r.Time).ToList();
                AxisSummaries.Add(new CoordinateSummaryRow(group.Key.Point, group.Key.Axis, CoordinateStatistics.Of(ordered)));
            }

            // Keep the operator's point and axis when the new window still has them,
            // else the first one measured. Built once, after both are set.
            CoordinateSummaryRow keep = AxisSummaries.FirstOrDefault(s => s.PointName == point && s.AxisName == axis)
                                        ?? AxisSummaries.FirstOrDefault();
            _syncingAxisSelection = true;
            try
            {
                SelectedAxisPoint = keep != null ? keep.PointName : AxisPoints.FirstOrDefault();
                SelectedAxisName = keep != null ? keep.AxisName : AxisNames.FirstOrDefault();
            }
            finally
            {
                _syncingAxisSelection = false;
            }

            BuildAxis();
        }

        private void BuildAxis()
        {
            if (_syncingAxisSelection)
                return;

            _axisSelection = _axisRecords
                .Where(r => r.Point == SelectedAxisPoint && r.Axis == SelectedAxisName)
                .OrderBy(r => r.Time)
                .ToList();

            AxisRows.Clear();
            foreach (CoordinateRecord record in Enumerable.Reverse(_axisSelection))
                AxisRows.Add(new CoordinateRow(record));

            // The analysis table follows the combo boxes (a point the window does not
            // have on that axis selects no row).
            _syncingAxisSelection = true;
            try
            {
                SelectedAxisSummary = AxisSummaries.FirstOrDefault(s => s.PointName == SelectedAxisPoint && s.AxisName == SelectedAxisName);
            }
            finally
            {
                _syncingAxisSelection = false;
            }

            HasAxisData = _axisSelection.Count > 0;
            ExportCommand.NotifyCanExecuteChanged();

            if (_axisSelection.Count == 0)
            {
                AxisSeries = new ISeries[0];
                AxisXAxes = new Axis[0];
                AxisYAxes = new Axis[0];
                return;
            }

            CoordinateStatistics stats = CoordinateStatistics.Of(_axisSelection);
            BuildAxisChart(_axisSelection.Select(r => r.Value).ToList(), stats.Lsl, stats.Nominal, stats.Usl);
        }

        private void BuildAxisChart(List<double> values, double? lsl, double? nominal, double? usl)
        {
            var points = new List<ObservablePoint>();
            var outOfSpec = new List<ObservablePoint>();
            for (int i = 0; i < values.Count; i++)
            {
                points.Add(new ObservablePoint(i + 1, values[i]));
                if ((lsl.HasValue && values[i] < lsl.Value) || (usl.HasValue && values[i] > usl.Value))
                    outOfSpec.Add(new ObservablePoint(i + 1, values[i]));
            }

            var series = new List<ISeries>();
            var limits = new List<double>();
            if (usl.HasValue) { series.Add(AxisSpecLine("USL", usl.Value, values.Count, AudioChartPalette.SpecLimit)); limits.Add(usl.Value); }
            if (nominal.HasValue) { series.Add(AxisSpecLine("Nominal", nominal.Value, values.Count, AudioChartPalette.SpecNominal)); limits.Add(nominal.Value); }
            if (lsl.HasValue) { series.Add(AxisSpecLine("LSL", lsl.Value, values.Count, AudioChartPalette.SpecLimit)); limits.Add(lsl.Value); }

            series.Add(new LineSeries<ObservablePoint>
            {
                Name = "Point " + SelectedAxisPoint + " " + SelectedAxisName,
                Values = points,
                Stroke = AudioChartPalette.Line(AudioChartPalette.SeriesPrimary, 1.5f),
                Fill = null,
                GeometrySize = values.Count > 200 ? 0 : 5,
                GeometryStroke = AudioChartPalette.Line(AudioChartPalette.SeriesPrimary, 1.5f),
                GeometryFill = AudioChartPalette.Fill(AudioChartPalette.Stroke),
                LineSmoothness = 0,
                XToolTipLabelFormatter = point => "#" + point.Coordinate.SecondaryValue.ToString("0"),
                YToolTipLabelFormatter = point => point.Coordinate.PrimaryValue.ToString("0.000"),
            });

            series.Add(new LineSeries<ObservablePoint>
            {
                Name = "NG",
                Values = outOfSpec,
                Stroke = null,
                Fill = null,
                GeometrySize = 9,
                GeometryStroke = AudioChartPalette.Line(AudioChartPalette.Fail, 2),
                GeometryFill = AudioChartPalette.Fill(AudioChartPalette.Fail),
                IsHoverable = false,
            });

            double low = Math.Min(values.Min(), limits.Count > 0 ? limits.Min() : values.Min());
            double high = Math.Max(values.Max(), limits.Count > 0 ? limits.Max() : values.Max());
            double pad = Math.Max(0.005, (high - low) * 0.1);

            AxisSeries = series.ToArray();
            AxisXAxes = new[]
            {
                new Axis
                {
                    MinLimit = 0,
                    MaxLimit = values.Count + 1,
                    Labeler = value => value.ToString("0", CultureInfo.InvariantCulture),
                    LabelsPaint = AudioChartPalette.Fill(AudioChartPalette.AxisLine),
                    TextSize = 11,
                    SeparatorsPaint = null,
                },
            };
            AxisYAxes = new[]
            {
                new Axis
                {
                    MinLimit = low - pad,
                    MaxLimit = high + pad,
                    Labeler = value => value.ToString("0.000", CultureInfo.InvariantCulture),
                    LabelsPaint = AudioChartPalette.Fill(AudioChartPalette.AxisLine),
                    TextSize = 11,
                    SeparatorsPaint = AudioChartPalette.Line(AudioChartPalette.GridLine, 1),
                },
                new Axis
                {
                    Position = AxisPosition.End,
                    MinLimit = low - pad,
                    MaxLimit = high + pad,
                    CustomSeparators = limits.ToArray(),
                    Labeler = value => SpecLabel(value, lsl ?? double.NaN, nominal ?? double.NaN, usl ?? double.NaN),
                    LabelsPaint = AudioChartPalette.Fill(AudioChartPalette.SpecLimit),
                    TextSize = 11,
                    SeparatorsPaint = null,
                },
            };
        }

        private static LineSeries<ObservablePoint> AxisSpecLine(string name, double value, int count, SkiaSharp.SKColor colour)
        {
            return new LineSeries<ObservablePoint>
            {
                Name = name,
                Values = new[] { new ObservablePoint(0, value), new ObservablePoint(count + 1, value) },
                Stroke = DashedLine(colour),
                Fill = null,
                GeometrySize = 0,
                LineSmoothness = 0,
                ScalesYAt = 1,
                IsHoverable = false,
            };
        }

        private IReadOnlyList<string> AxisExportHeaders()
        {
            return new[] { "Time", "Product", "Station ID", "Unit SN", "Point", "Axis", "Value", "LSL", "Nominal", "USL", "Result" };
        }

        /// <summary>Export writes every point and axis in the window of the chosen Product and Station ID, not only the one on screen.</summary>
        private IReadOnlyList<IReadOnlyList<string>> AxisExportRows()
        {
            return _axisRecords.Select(r => (IReadOnlyList<string>)new[]
            {
                r.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                r.Product ?? string.Empty,
                r.Station ?? string.Empty,
                r.UnitSn,
                r.Point,
                r.Axis,
                r.Value.ToString("0.000", CultureInfo.InvariantCulture),
                r.Lsl.HasValue ? r.Lsl.Value.ToString("0.000", CultureInfo.InvariantCulture) : string.Empty,
                r.Nominal.HasValue ? r.Nominal.Value.ToString("0.000", CultureInfo.InvariantCulture) : string.Empty,
                r.Usl.HasValue ? r.Usl.Value.ToString("0.000", CultureInfo.InvariantCulture) : string.Empty,
                new CoordinateRow(r).Result,
            }).ToList();
        }
    }
}
