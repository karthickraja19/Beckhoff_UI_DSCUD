# SOP: Axis tab (Data page) - how the code works

For developers who have to use, fix or extend the **Data > Axis** tab. Written from the code on 2026-12-28.

This tab shows the *measured coordinates* of finished units. It moves nothing and has no Move button.

- **Part A**: the flows step by step. **Part B**: every class and method. **Part C, at the end of this document**, has real negative scenarios as questions and answers.

Related: [SOP_Glue.md](SOP_Glue.md), [SOP_Health.md](SOP_Health.md), [SOP_HIVE.md](SOP_HIVE.md), [TwinCAT_Integration.md](TwinCAT_Integration.md).

---

# Part A - How it works

## 1. What the tab shows

For the chosen Product and Station, in the time window: every measured coordinate of one point on one axis, its trend with limits, and an analysis table (mean, standard deviation, variance, CPK, result) for all points and axes.

## 2. The big picture

```
 PLC: unit done --> PlcUnitDoneWatcher.RecordCoordinates --> MachineRecordStore "Coordinates" (daily CSV)
                                                                        |
 screen <-- AudioDataViewModel.Axis.cs <-- ICoordinateDataSource <-- RecordedCoordinateDataSource
```

There is **no database table** for coordinates. The CSV files are the only store.

## 3. Where the files are

| File | Role |
|---|---|
| `Nova.Wpf.App\Views\Pages\Audio\AudioDataView.xaml` | the screen; shown by `IsAxisView` |
| `Nova.ViewModels\Pages\Data\AudioDataViewModel.Axis.cs` | the tab, `CoordinateRow`, `CoordinateSummaryRow`, `CoordinateStatistics` |
| `Nova.Abstractions\Services\Plc\ICoordinateDataSource.cs` | the interface and `CoordinateRecord` |
| `Nova.Wpf.App\Services\Twincat\Unit\PlcUnitDoneWatcher.cs` | records the coordinates; also holds `RecordedCoordinateDataSource` |
| `Nova.Wpf.App\Services\Logging\MachineRecordStore.cs` | the CSV files |

## 4. Flow: recording

1. A unit finishes (`Status.UnitDoneCount` goes up) and `OnUnitsFinished` calls `RecordCoordinates(serial, now)` on a worker thread.
2. It returns at once when `Coordinates.Points` has no mapped entry.
3. Product and Station come from the station profile.
4. For each point: `PlcValues.Read` gets the value, and `MachineRecordStore.Append(time, values)` writes one CSV row. A value that cannot be read is logged and skipped; the other points are still saved.

Row: `UnitSn, Point, Axis, Value, Nominal, Lsl, Usl, Product, Station` after the time.

**The limits are saved with each row.** Changing them in the map affects only units made afterwards.

## 5. Flow: showing

`RefreshAsync()` calls `LoadAxisAsync()`:

| Step | Method | What it does |
|---|---|---|
| 1 | `ICoordinateDataSource.QueryAsync(StartTime, EndTime)` | returns the list of `CoordinateRecord`. An error becomes the text "Coordinate data could not be read: ..." |
| 2 | `FillAxisSources()` | fills Product and Station with "All" and what was found; keeps the operator's choice when it still exists |
| 3 | `ApplyAxisSourceFilter()` | keeps only the chosen Product and Station |
| 4 | `FillAxisFilters()` | fills Point and Axis, and one `CoordinateSummaryRow` per point and axis |
| 5 | `BuildAxis()` | the rows and chart of the chosen point and axis |
| 6 | `BuildAxisChart(values, lsl, nominal, usl)` | the trend and the limit lines |

A new choice in a combo box starts at the matching step, without reading the files again. A click in the analysis table selects that point and axis.

Two flags stop endless loops while the code itself changes the selections: `_fillingAxisSources` and `_syncingAxisSelection`. **Keep them in `try / finally`** if you change this code.

## 6. The calculations (`CoordinateStatistics.Of(records)`)

`records` must be in time order. It returns a filled object, never null.

| Property | Rule |
|---|---|
| `Nominal`, `Lsl`, `Usl` | from the **latest** record |
| `Mean` | average |
| `Variance`, `StdDev` | sample formula, divided by n - 1; needs 2 or more records |
| `Cpk` | the smaller of (USL - mean) / 3σ and (mean - LSL) / 3σ; with one limit only that side; null when σ is 0 or there is no limit |
| `NgCount` | records outside **their own** saved limits |
| `Result` | "-" without limits, "NG" if any record is outside, else "OK" |

So the result can be NG although every value is inside the lines on the chart, when the limits changed during the window.

## 7. Settings and how to change things

**`PlcSymbols.json`, `Coordinates.Points`** - empty today. One entry per point and axis:

```json
"Coordinates": {
  "Points": [
    { "Symbol": "GVL_HMI.stUnit.rPoint1X", "Point": "P1", "Axis": "X", "Nominal": 10.0, "Lsl": 9.9, "Usl": 10.1 }
  ]
}
```

The symbol above is an example, not a real PLC name. The PLC must hold the values until the next unit. `Status.UnitDoneCount` and `Status.UnitDoneSerial` must be mapped too. No code change is needed.

**Files**: `C:\TEAL_Log_Data\MachineData\Coordinates\Coordinates_yyyyMMdd.csv`, deleted after `RetentionDaysForCSV` (30) days. That is also how far back the tab can look.

**Add a statistic**: a property in `CoordinateStatistics`, fill it in `Of`, show it in `CoordinateSummaryRow`, the XAML table, `AxisExportHeaders` and `AxisExportRows`.

**Store coordinates in the database**: write a class that implements `ICoordinateDataSource`, register it in `App.xaml.cs` instead of `RecordedCoordinateDataSource`, and add the insert to `RecordCoordinates`. The tab does not change.

**Export**: `Coordinates_...csv`, every point and axis for the chosen Product and Station.

## 8. Troubleshooting

| Problem | Reason |
|---|---|
| "The machine does not report measured coordinates yet" | `Coordinates.Points` is empty, so no data source is registered |
| "No coordinates were measured in this window" | wrong time window, or `Status.UnitDoneCount` is blank |
| CPK is "-" | fewer than 2 values, all values equal, or no limits |
| Old units missing | the CSV files were deleted after 30 days |

## 9. Known gaps on 2026-12-28

1. `Coordinates.Points` is empty and `Status.UnitDoneCount` is blank: the tab has no data yet.
2. A coordinate that cannot be written to the CSV is lost.
3. Limits, repeated serial numbers and unchanging values are not checked.
4. The table has no row limit, and a long query holds back the recording of new units.
5. "End time is before start time" is not shown on this tab.

---

# Part B - Every class and method

Taken from the source code. "Calls" lists the methods of this area each method uses; "Raises" lists the events. Text after the dash is the comment in the code.

#### File `Nova.ViewModels/Pages/Data/AudioDataViewModel.Axis.cs`

**class `CoordinateRow`** - One coordinate in the Axis tab's table.

- `public CoordinateRow(CoordinateRecord record)`
  - Calls: `CoordinateStatistics.IsOutOfSpec`
- property `string Time`
- property `string UnitSn`
- property `string Point`
- property `string Axis`
- property `string Value`
- property `string Result`
- property `bool IsFail` - Outside LSL / USL: red, as every failing row on the Data page is.

**class `CoordinateSummaryRow`** - One row of the Axis tab's analysis table (S2.4.4.6 "axis point overall trend analysis"): one point on one axis over the window - set value, mean, standard deviation, variance, CPK and the result.

- `public CoordinateSummaryRow(string point, string axis, CoordinateStatistics stats)`
  - Calls: `CoordinateStatistics.Format`
- property `string PointName`
- property `string AxisName`
- property `CoordinateStatistics Statistics`
- property `string SetValue`
- property `string Count`
- property `string Mean`
- property `string StdDev`
- property `string Variance`
- property `string Cpk`
- property `string Ng`
- property `string Result`
- property `bool IsFail`

**class `CoordinateStatistics`** - The statistics of one point on one axis. The set value and limits are the latest coordinate's (the newest recipe / map values win if they were changed in the window).

- property `int Count`
- property `int NgCount`
- property `double? Nominal`
- property `double? Lsl`
- property `double? Usl`
- property `double? Mean`
- property `double? StdDev` - Sample standard deviation (n - 1); none for a single value.
- property `double? Variance`
- property `double? Cpk` - min(USL - mean, mean - LSL) / 3 sigma; one-sided with one limit; none without limits or spread.
- property `string Result` - "NG" when a coordinate lies outside LSL / USL, "OK" when none does, "-" when no limit is set. The SOP gives no CPK threshold, so CPK alone never makes it NG.
- `public static bool IsOutOfSpec(CoordinateRecord r)`
- `public static CoordinateStatistics Of(IReadOnlyList<CoordinateRecord> records)`
- `public static string Format(double? value, string format)`

**class `AudioDataViewModel`** - The Axis tab - S2.4.4.6 Coordinate Data Analysis: the coordinates of one point on one axis over the time window (left), the analysis of every point and axis in the window - set value, mean, standard deviation, variance, CPK, result - and the trend of the selected one against its set value and limits (right).

- property `bool IsAxisView`
- property `ObservableCollection<string> AxisProducts` - S2.4.4.6 "Product": the station profile's product type each coordinate was recorded under.
- property `ObservableCollection<string> AxisStations` - S2.4.4.6 "Station ID": the station profile's station each coordinate was recorded under.
- bindable property `string SelectedAxisProduct`
- bindable property `string SelectedAxisStation`
- `partial void OnSelectedAxisProductChanged(string value)`
  - Calls: `ApplyAxisSourceFilter`
- `partial void OnSelectedAxisStationChanged(string value)`
  - Calls: `ApplyAxisSourceFilter`
- property `ObservableCollection<string> AxisPoints`
- property `ObservableCollection<string> AxisNames`
- bindable property `string SelectedAxisPoint`
- bindable property `string SelectedAxisName`
- `partial void OnSelectedAxisPointChanged(string value)`
  - Calls: `BuildAxis`
- `partial void OnSelectedAxisNameChanged(string value)`
  - Calls: `BuildAxis`
- property `ObservableCollection<CoordinateRow> AxisRows` - The coordinates of the selected point and axis, newest first.
- property `ObservableCollection<CoordinateSummaryRow> AxisSummaries` - The analysis table: every point and axis measured in the window.
- bindable property `CoordinateSummaryRow SelectedAxisSummary` - Picking a row in the analysis table picks its point and axis, and the other way round.
- `partial void OnSelectedAxisSummaryChanged(CoordinateSummaryRow value)`
  - Calls: `BuildAxis`
- bindable property `string AxisStatus`
- bindable property `bool HasAxisData`
- bindable property `ISeries[] AxisSeries`
- bindable property `Axis[] AxisXAxes`
- bindable property `Axis[] AxisYAxes`
- `private async Task LoadAxisAsync()`
  - Calls: `FillAxisSources`, `_coordinates.QueryAsync`
- `private static string ChoiceOf(string value)`
- `private void FillAxisSources()` - The Product and Station ID choices: All, then every one recorded in the window.
  - Calls: `ChoiceOf`, `ApplyAxisSourceFilter`
- `private void ApplyAxisSourceFilter()` - Narrows the window's coordinates to the chosen Product and Station ID.
  - Calls: `ChoiceOf`, `FillAxisFilters`
- `private void FillAxisFilters()` - The Point Name and Axis choices, and the analysis table, come from the data itself.
  - Calls: `CoordinateStatistics.Of`, `BuildAxis`
- `private void BuildAxis()`
  - Calls: `CoordinateStatistics.Of`, `BuildAxisChart`
- `private void BuildAxisChart(List<double> values, double? lsl, double? nominal, double? usl)`
  - Calls: `AxisSpecLine`, `AudioChartPalette.Fill`
- `private static LineSeries<ObservablePoint> AxisSpecLine(string name, double value, int count, SkiaSharp.SKColor colour)`
- `private IReadOnlyList<string> AxisExportHeaders()`
- `private IReadOnlyList<IReadOnlyList<string>> AxisExportRows()` - Export writes every point and axis in the window of the chosen Product and Station ID, not only the one on screen.

#### File `Nova.Abstractions/Services/Plc/ICoordinateDataSource.cs`

**class `CoordinateRecord`** - One measured coordinate: a point of a unit on one axis (S2.4.4.6 Coordinate Data Analysis), e.g. point 3 of unit FVMDJ20X6G on X = 140.013 mm.

- property `DateTime Time`
- property `string UnitSn`
- property `string Point` - The point's name, e.g. "3" or "Dispense start".
- property `string Axis` - "X", "Y", "Z", "A", ...
- property `double Value`
- property `double? Nominal`
- property `double? Lsl`
- property `double? Usl`
- property `string Product` - The station profile's product type when the coordinate was recorded (Data > Axis "Product").
- property `string Station` - The station profile's station ID when the coordinate was recorded (Data > Axis "Station ID").

**interface `ICoordinateDataSource`** - The coordinates behind the Data page's Axis tab (S2.4.4.6): the positions the machine measured for each point of each unit.

- `Task<IReadOnlyList<CoordinateRecord>> QueryAsync(DateTime start, DateTime end)` - Every coordinate measured in the window, oldest first.

#### File `Nova.Wpf.App/Services/Twincat/Unit/PlcUnitDoneWatcher.cs`

**class `PlcUnitDoneWatcher`** - What happens when the PLC finishes a unit. The PLC counts finished units up in one variable (symbol map: Status.UnitDoneCount) and holds the unit's data until the next one; for each step up this saves the unit's production row (UnitRecord) into TEAL_Master - the rows the Home I/O summary and the Data page's I/O, Tossing and Yield tabs read,; saves its measured coordinates (Coordinates) for the Data page's Axis tab,; sends it to HIVE as machine_data (`HiveUnitDataBuilder`, `HiveService.SendUnit`),; hands it to HIVE (`HiveService.UnitProcessed`) for the debug-unit limits and the audit rounds.; Each part runs only when its variables are mapped. With the counter blank nothing is watched - the PLC has no such signal yet - and the startup warnings say so. When the counter jumps by more than one (several units in one notification) only the last unit's data is still in the PLC: that one is saved, and every one is counted for HIVE.

- `public PlcUnitDoneWatcher( TwincatPlcConnection plc, PlcSubscriptions subscriptions, HiveService hive, PlcSymbolMap map, IProductionRecorder production, MachineRecordStore coordinates, HiveUnitDataBuilder unitData = null, NgStatistics ngStatistics = null, Action<HiveUnitData> beforeSend = null, Action<string, bool> unitPassed = null, Func<StationProfile> stationProfile = null)`
- property `bool IsWired` - False while the PLC has no finished-unit counter in the map.
- `public void Start()`
  - Calls: `_counter.Start`
- `private void OnUnitsFinished(int units)` - Runs on a worker thread, in order: the PLC still holds the last unit's data.
  - Calls: `RecordProduction`, `RecordCoordinates`, `SendToHive`, `CountForNgRule`
- `private bool? CountForNgRule(string serial)` - T6: the unit's final result goes to the 3 consecutive / 5 total NG count, with the station that dispensed it and its failure code. Needs UnitRecord.Pass.
  - Returns: The unit's result, or null when the PLC does not give one.
  - Calls: `PlcValues.Number`, `PlcValues.Text`
- `private void SendToHive(string serial, DateTime now, int units)` - The unit's machine_data payload (DFM S1.2). The values are read here, while the PLC still holds them; the upload itself runs behind, so it does not hold up the next unit. Before `HiveService.UnitProcessed`, so an audit unit carries the operator it was tested by.
- `private void RecordProduction(string serial, DateTime now)`
  - Calls: `PlcValues.Number`, `PlcValues.Text`
- `private void RecordCoordinates(string serial, DateTime now)`
  - Calls: `PlcValues.Number`, `_coordinates.Append`, `MachineRecordStore.Number`
  - Raises: `_stationProfile`

**class `RecordedCoordinateDataSource`** - `ICoordinateDataSource` over the coordinates `PlcUnitDoneWatcher` saved for each finished unit.

- `public RecordedCoordinateDataSource(MachineRecordStore store)`
- `public System.Threading.Tasks.Task<IReadOnlyList<CoordinateRecord>> QueryAsync(DateTime start, DateTime end)`
  - Calls: `_store.Query`, `MachineRecordStore.Field`, `MachineRecordStore.ParseNumber`

#### File `Nova.Wpf.App/Services/Logging/MachineRecordStore.cs`

**class `MachineRecordStore`** - The machine's event records that are not in TEAL_Master - glue weighings and measured coordinates - as one CSV file per kind and day: `{folder}\{kind}\{kind}_yyyyMMdd.csv`. The PLC keeps only the last event; the HMI keeps the history the Data page shows. Plain files, so they are readable without the HMI and survive a database outage. Appends are serialised per store. Values are written with the invariant culture; a field holding a comma, quote or line break is quoted. Files older than RetentionDaysForCSV are deleted by Master.Scheduler's DeleteFilesJob (it is under LogFilePath).

- `public MachineRecordStore(string rootFolder, string kind, params string[] columns)`
- property `string Folder`
- `public void Append(DateTime time, IReadOnlyList<string> values)` - Appends one record, dated `time`. Throws when the file cannot be written.
  - Calls: `FileFor`
- `public IReadOnlyList<KeyValuePair<DateTime, Dictionary<string, string>>> Query(DateTime start, DateTime end)` - Every record between `start` and `end`, oldest first: its time and its fields by column.
  - Calls: `FileFor`, `Split`
- `private string FileFor(DateTime day)`
- `public static string Number(double? value)`
- `public static double? ParseNumber(Dictionary<string, string> row, string column)`
- `public static string Field(Dictionary<string, string> row, string column)`
- `private static string Quote(string value)`
- `private static List<string> Split(string line)`
  - Calls: `current.Append`

#### File `Nova.Wpf.App/Services/Twincat/Unit/PlcUnitDoneWatcher.cs`

**class `PlcUnitDoneWatcher`** - What happens when the PLC finishes a unit. The PLC counts finished units up in one variable (symbol map: Status.UnitDoneCount) and holds the unit's data until the next one; for each step up this saves the unit's production row (UnitRecord) into TEAL_Master - the rows the Home I/O summary and the Data page's I/O, Tossing and Yield tabs read,; saves its measured coordinates (Coordinates) for the Data page's Axis tab,; sends it to HIVE as machine_data (`HiveUnitDataBuilder`, `HiveService.SendUnit`),; hands it to HIVE (`HiveService.UnitProcessed`) for the debug-unit limits and the audit rounds.; Each part runs only when its variables are mapped. With the counter blank nothing is watched - the PLC has no such signal yet - and the startup warnings say so. When the counter jumps by more than one (several units in one notification) only the last unit's data is still in the PLC: that one is saved, and every one is counted for HIVE.

- `public PlcUnitDoneWatcher( TwincatPlcConnection plc, PlcSubscriptions subscriptions, HiveService hive, PlcSymbolMap map, IProductionRecorder production, MachineRecordStore coordinates, HiveUnitDataBuilder unitData = null, NgStatistics ngStatistics = null, Action<HiveUnitData> beforeSend = null, Action<string, bool> unitPassed = null, Func<StationProfile> stationProfile = null)`
- property `bool IsWired` - False while the PLC has no finished-unit counter in the map.
- `public void Start()`
  - Calls: `_counter.Start`
- `private void OnUnitsFinished(int units)` - Runs on a worker thread, in order: the PLC still holds the last unit's data.
  - Calls: `RecordProduction`, `RecordCoordinates`, `SendToHive`, `CountForNgRule`
- `private bool? CountForNgRule(string serial)` - T6: the unit's final result goes to the 3 consecutive / 5 total NG count, with the station that dispensed it and its failure code. Needs UnitRecord.Pass.
  - Returns: The unit's result, or null when the PLC does not give one.
  - Calls: `PlcValues.Number`, `PlcValues.Text`
- `private void SendToHive(string serial, DateTime now, int units)` - The unit's machine_data payload (DFM S1.2). The values are read here, while the PLC still holds them; the upload itself runs behind, so it does not hold up the next unit. Before `HiveService.UnitProcessed`, so an audit unit carries the operator it was tested by.
- `private void RecordProduction(string serial, DateTime now)`
  - Calls: `PlcValues.Number`, `PlcValues.Text`
- `private void RecordCoordinates(string serial, DateTime now)`
  - Calls: `PlcValues.Number`, `_coordinates.Append`, `MachineRecordStore.Number`
  - Raises: `_stationProfile`

**class `RecordedCoordinateDataSource`** - `ICoordinateDataSource` over the coordinates `PlcUnitDoneWatcher` saved for each finished unit.

- `public RecordedCoordinateDataSource(MachineRecordStore store)`
- `public System.Threading.Tasks.Task<IReadOnlyList<CoordinateRecord>> QueryAsync(DateTime start, DateTime end)`
  - Calls: `_store.Query`, `MachineRecordStore.Field`, `MachineRecordStore.ParseNumber`

---

# Part C - Negative scenarios: questions and answers

Each scenario is a situation that can really happen with the **Data > Axis** tab: the question, what the software does, and what to do. The answers come from reading the code; they were not tested on the machine. **GAP** means the software has no protection for this case today.

The PLC does not send coordinates yet, so only scenario 1 can happen today. The others apply once `Coordinates.Points` and the finished-unit counter are connected.

## C1. Real scenarios

### No data, or data missing

**Scenario 1: The tab is empty although the machine makes units. Why?**
- **What happens:** The tab says "The machine does not report measured coordinates yet". `Coordinates.Points` in `PlcSymbols.json` is empty, so nothing is recorded.
- **What to do:** Get the PLC names from the PLC programmer and enter them (section 7). Units made before that cannot be added later.

**Scenario 2: The points are connected, but the tab says "No coordinates were measured in this window".**
- **What happens:** Either the time window is wrong, or `Status.UnitDoneCount` is blank or does not count. Without the counter the HMI does not know when to read the values.
- **What to do:** Choose Daily and press Query. Then look for today's file in `C:\TEAL_Log_Data\MachineData\Coordinates`. No file means nothing was recorded.

**Scenario 3: Quality opens today's coordinates file in Excel during production. Later, units are missing.**
- **What happens:** Excel locks the file. The coordinates of every unit finished in that time are lost (**GAP**: no second try and no second store).
- **How to see it:** The error log says "Coordinate ... of unit ... could not be saved".
- **What to do:** Copy the file and open the copy, or use Export on the tab.

**Scenario 4: The HMI was closed for 20 minutes while the machine went on.**
- **What happens:** Those units have no coordinates. After the start the HMI takes the counter as its new starting point and does not go back.
- **What to do:** Keep the HMI open during production.

**Scenario 5: Two units finish almost together and only one is in the table.**
- **What happens:** The PLC holds only the last unit's values, so only that one can be saved.
- **What to do:** The PLC must hold each unit's values long enough, or keep a list of units.

**Scenario 6: A customer complaint needs the coordinates of a unit made 2 months ago.**
- **What happens:** They are deleted. The CSV files are kept for 30 days and there is no database table.
- **What to do:** Raise `RetentionDaysForCSV` in App.config, or copy the files to an archive every month.

**Scenario 7: One sensor fails. Point P3 is missing for some units, the other points are there.**
- **What happens:** A value that cannot be read is skipped and logged; the rest of the unit is saved. The Count column is then lower for P3.
- **What to do:** Compare the Count column. A lower number shows which point has the problem.

### Wrong results

**Scenario 8: The tab shows NG, but the machine goes on producing.**
- **What happens:** This tab only records and shows. It gives no alarm, no pop-up and no stop, and it does not change the unit's pass result.
- **What to do:** Inform quality. If the machine must stop, the PLC has to check the coordinate.

**Scenario 9: CPK was 1.5 yesterday and is 0.8 today, but the values look the same.**
- **What happens:** CPK uses the limits of the newest unit for all units in the window. If the tolerance was made smaller, CPK falls for the old units too.
- **What to do:** Choose a window that starts after the change.

**Scenario 10: A result is NG, but every point on the chart is between the lines.**
- **What happens:** The lines and the red points use the newest limits. The OK / NG result uses the limits saved with each unit. After the limits were made wider, an old unit stays NG.
- **What to do:** Nothing is wrong. Export the data: each row has its own limits.

**Scenario 11: Two products run on the same day and CPK is very bad for both.**
- **What happens:** Product is set to "All", so the values of both are calculated together, with the limits of the newest unit.
- **What to do:** Choose one product and one station first. Only then read CPK.

**Scenario 12: The line changed to another product, but nobody changed the station profile.**
- **What happens:** Product and station come from the profile, not from the unit. All units are saved under the old product (**GAP**: no check).
- **What to do:** Change the profile before the first unit. Rows already saved keep the wrong name.

**Scenario 13: One value is 0 and the mean and CPK are suddenly wrong.**
- **What happens:** Either the PLC really sent 0, or a cell in the CSV is empty or damaged: the HMI reads that as 0 (**GAP**).
- **What to do:** Find the row in the table and compare it with the CSV file.

**Scenario 14: The sensor hangs. Every unit has exactly the same value.**
- **What happens:** The result is "OK", because the value is inside the limits. The standard deviation is 0, so CPK shows "-" (or, through rounding, an impossibly large number). There is no warning (**GAP**).
- **What to do:** Treat CPK "-" or a huge CPK with many units as a sign of a fault. Real measurements always change a little.

**Scenario 15: LSL and USL were entered the wrong way round.**
- **What happens:** Every unit is NG and CPK is negative. The HMI does not check the limits (**GAP**).
- **What to do:** Correct `Lsl` and `Usl` in `PlcSymbols.json` and restart. Units already saved keep the wrong limits and stay NG.

**Scenario 16: A unit is measured again after rework.**
- **What happens:** Both measurements are saved and both count in the mean and CPK. The HMI does not look for a repeated serial number (**GAP**).
- **What to do:** Search the serial number in the export and use the later time.

**Scenario 17: The 24-hour dry run was done yesterday. Are its units in the statistics?**
- **What happens:** Yes, if the finished-unit counter also counts in the dry run. The recording does not check for the dry run (**GAP**).
- **What to do:** Choose a window without the dry run.

### Using the screen

**Scenario 18: The machine stood still for 3 hours, but the chart shows no gap.**
- **What happens:** The chart is drawn by unit number (1, 2, 3, ...), not by time.
- **What to do:** Look at the Time column in the table.

**Scenario 19: A new unit is finished, but it is not on the screen.**
- **What happens:** The tab does not refresh by itself, and the end time is fixed.
- **What to do:** Move the end time forward and press Query, or leave the page and open it again.

**Scenario 20: The end time is before the start time. Query does nothing.**
- **What happens:** Nothing is loaded and the old data stays. The message appears on the Production and Glue tabs only (**GAP**).
- **What to do:** Correct the times.

**Scenario 21: Somebody queries a whole month during production and the screen is slow.**
- **What happens:** All rows of the chosen point are put in the table; there is no limit as on the Glue tab (**GAP**). While the files are being read, new units wait to be recorded, and their message to HIVE waits too.
- **What to do:** Use short windows during production. Do long reports in a break.

**Scenario 22: A chosen point disappears after changing the station.**
- **What happens:** The other station has no such point, so the tab selects the first one it finds.
- **What to do:** Check point and axis again after each change of product or station.

**Scenario 23: The export has more rows than the table.**
- **What happens:** Export writes every point and axis of the chosen product and station. The table shows one point and one axis.
- **What to do:** Filter the columns Point and Axis in Excel.

## C2. More questions: what if...?

**What if a coordinate is exactly on the limit?**
It is OK. Only values below LSL or above USL are NG.

**What if there is only one unit in the window?**
The mean is shown. Standard deviation, variance and CPK are "-".

**What if a point has no limits?**
The result is "-" and there are no limit lines. The values are still shown.

**What if only one limit is given?**
CPK uses that side only.

**What if the unit has no serial number?**
The coordinates are saved with an empty serial number.

**What if product or station is empty in the profile?**
They appear as "-" in the drop-down.

**What if a CSV row is damaged?**
A row without a valid time is skipped without a message. A damaged number is read as 0, see scenario 13.

**What if a CSV file is deleted?**
That day is simply missing. The HMI makes a new file for the next unit.

**What if the CSV file cannot be read?**
"Coordinate data could not be read: ..." with the reason, and the tab is empty until the next successful Query.

**What if the disk is full?**
New coordinates are lost and logged. Old ones can still be shown.

**What if the export file is open in Excel?**
"Failed to save the CSV: ...". Nothing is lost; choose another name.

**What if the PLC sends more points than the map names?**
Only the points in the map are recorded. Nothing warns about the others.

**What if a point in the map does not exist in the PLC?**
`PlcSymbolCheck` reports it after connecting, and each unit logs an error for it. The other points work.
