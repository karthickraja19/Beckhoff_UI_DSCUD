# SOP: Glue tab (Data page) - how the code works

For developers who have to use, fix or extend the Glue tab and the glue data behind it. Written from the code on 2026-12-28.

- **Part A**: the flows step by step. **Part C, at the end of this document**, has real negative scenarios as questions and answers. **Part B**: every class and method.

Related: [SOP_Health.md](SOP_Health.md) (cartridge, pot life, nozzle), [SOP_HIVE.md](SOP_HIVE.md), [SOP_Axes.md](SOP_Axes.md).

---

# Part A - How it works

## 1. What the tab shows

| Area | Content |
|---|---|
| Top | glue weight trend, one chart for Front and one for Rear, each with path buttons; USL, Nominal and LSL lines; out-of-spec points red |
| Bottom left | regression (weight against speed) of the last calibration: line, equation, R² |
| Bottom right | the raw weighings, and the weighing settings (when the scale weighs) |

## 2. The big picture

```
 PLC  --weighing counter--> PlcEventCounter --> TwincatDispenserDataService.OnWeighings
                                                     |--> CSV file (always, first)
                                                     |--> [GlueWeighingData] (GlueDataRepository)
 PLC  --W, B, R2----------> PlcSubscriptions --> GetGlueRegressionsAsync --> [GlueRegressionData]

 AudioDataView.xaml <--binding-- AudioDataViewModel.Glue.cs --IDispenserDataService--> TwincatDispenserDataService
```

The view model knows only the interface `IDispenserDataService`. It never sees the PLC or the database.

## 3. Where the files are

| File | Role |
|---|---|
| `Nova.Wpf.App\Views\Pages\Audio\AudioDataView.xaml` | the screen; the Glue part is shown by `IsGlueView` |
| `Nova.ViewModels\Pages\Data\AudioDataViewModel.cs` | the page: tabs, time window, Refresh, Export |
| `Nova.ViewModels\Pages\Data\AudioDataViewModel.Glue.cs` | the Glue tab |
| `Nova.ViewModels\Pages\Data\DataPageRows.cs` | `GlueWeighingRow` (one table row) |
| `Nova.Abstractions\Services\Plc\IDispenserDataService.cs` | the interface |
| `Nova.Abstractions\Data\Models\DispenserModels.cs` | the data classes |
| `Nova.Wpf.App\Services\Twincat\Data\TwincatDispenserDataService.cs` | the implementation: PLC, CSV, database, settings files |
| `Nova.Wpf.App\Services\Twincat\Unit\PlcEventCounter.cs` | turns a PLC counter into calls |
| `Nova.Wpf.App\Services\Logging\MachineRecordStore.cs` | the daily CSV files |
| `Master.Repository\Repositories\GlueDataRepository.cs`, `SQLDataAccess.Glue.cs` | the database |
| `Master.DB.Scripts\GlueData.sql` | creates the three tables |
| `Master.Scheduler\DeleteGlueDataJob.cs` | deletes old rows at 23:30 |

The view model's namespace is `Nova.ViewModels.Pages.Audio`, although the folder is `Pages\Data`. `AudioDataViewModel` is one class in five files (`partial`).

## 4. Start-up

1. `App.xaml.cs` registers `TwincatDispenserDataService` when `Glue` has a mapped PLC name **or** `Glue.Gantries` has entries. The shipped map names Front and Rear, so it is registered. If not, `_dispenser` is null and the tab says the machine does not report weighings.
2. `IGlueDataRepository` is registered only with a database. Without one, everything works from the CSV files.
3. `TwincatDispenserDataService.Start()`:
   - `Watch(symbol, type)` for every mapped counter (int), hours (float), and W, B, R2 (double). Blank names are skipped;
   - `_weighingCounter.Start()` when weighing is mapped;
   - `StartRecording()` when there is a database: starts a 5 second timer (`RecordChanges`);
   - each time the PLC comes back: writes the weighing settings again.
4. `AudioDataViewModel` is a singleton. It lives as long as the HMI.

## 5. Flow: the page opens or Refresh is pressed

1. `OnNavigatedTo()` -> `ResetWindowAndRefresh()` -> `SetDefaultWindow()`: Hourly = last 12 hours, Daily = last 7 days. The page always opens with this window.
2. `RefreshCommand` -> `RefreshAsync()`: sets `IsBusy`, then awaits one after another `LoadProductionAsync`, `LoadGlueAsync`, `LoadHealthAsync`, `LoadAxisAsync`. **All tabs load, not only the one on screen.**
3. `LoadGlueAsync()` asks the service:

| Call | Returns |
|---|---|
| `GetGlueWeighingsAsync(StartTime, EndTime)` | list of `GlueWeighingRecord`, start included, end excluded |
| `GetGlueRegressionsAsync()` | list of `GlueRegression`, the live PLC values |
| `GetWeighingSettingsAsync()` | a copy of `GlueWeighingSettings` |

4. An exception does not leave the method. The lists become empty and `GlueStatus` says "Query failed: ...".
5. `BuildGlue()` rebuilds everything: `BuildGlueTrend("Front")`, `BuildGlueTrend("Rear")`, `BuildRegression()` and the table.
6. `LoadWeighingFields()` fills the settings boxes, but not while the operator is editing.

All `Build...` methods return nothing: they set bound properties. They run on the UI thread.

## 6. Flow: the trend chart (`BuildGlueTrend(gantry)`)

1. `ForGantry(gantry, path)` returns that gantry's records for the chosen path.
2. `BucketStarts()` returns every hour (or day) of the window.
3. `GlueBucketOf(time)` gives each weighing its hour or day. One point = the **mean** weight of that bucket.
4. A point is red when the mean is outside the limits of the last weighing **in that bucket**. The three lines are the limits of the **latest** weighing in the window. So after a limit change a point can be red although it lies between the lines.
5. Buckets without a weighing have no point; the line goes across.

Changing a path button calls `OnFrontGluePathChanged` / `OnRearGluePathChanged`, which rebuild one chart without a new query.

## 7. Flow: the PLC finishes a weighing

1. The PLC adds 1 to `Glue.Weighing.Count` and holds the values until the next weighing.
2. `PlcEventCounter` calls `OnWeighings(count)` on a worker thread. The first value after a start is the baseline and is not a weighing.
3. `OnWeighings` reads the values. `WeightMg`, `NominalMg`, `LowerLimitMg` and `UpperLimitMg` are required; if one is missing it returns and nothing is saved.
4. `GantryOfStation(station)` returns "Front" or "Rear" from the map, or "Station n" when the number is unknown. Such a record is not drawn in either chart.
5. **CSV first**: `MachineRecordStore.Append(...)`. It throws if the file cannot be written.
6. Then `IGlueDataRepository.AddWeighingAsync(record)`. If it fails, the record goes into a queue (`Pend`, at most 1000) and `RetryPending` tries again every 5 seconds.
7. If more than one weighing finished between two notifications, only the last is saved, and an error is logged.

The tab does not refresh by itself. Press Refresh to see the new weighing.

`GlueWeighingRecord.IsPass` is true when the weight is between the lower and the upper limit, both included.

## 8. Flow: reading weighings back

`GetGlueWeighingsAsync(start, end)`:

1. Database present: `[GlueWeighingData]`, through `GlueDataRepository.GetWeighingsAsync` -> `SQLDataAccess.GetGlueWeighingData`.
2. No database, or the query fails: `WeighingsFromCsvAsync` reads the CSV files. Cut-off rows without limits are left out.

An empty database answer is **not** a failure: the CSV is not read then.

## 9. Flow: regression (calibration)

1. `GetGlueRegressionsAsync()` reads W, B and R2 from the values already pushed by the PLC. R2 is `NaN` when it is not mapped. A path without W or B yet is left out.
2. `SeenAt(key, w, b, out isNew)` returns when these values were first seen, kept in `Settings\GlueRegressionTimes.json`. Changed W or B means a new calibration.
3. A new calibration is saved with `SaveRegression` into `[GlueRegressionData]`. If that fails it is queued and tried again.
4. `BuildRegression()` picks the newest calibration for `RegressionGantry` and `RegressionPath`.

> **Known fault: the regression chart cannot appear with live data.** `BuildRegression` sets `HasRegression` only when `regression.Points` is not empty, but no code fills `Points`: not the PLC service, not the repository, and the map has no names for the points. See section 13 for the fix.

## 10. Flow: weighing settings

| Button | Method | Who |
|---|---|---|
| Edit | `EditWeighingSettings` | Level 2 or higher (`CanEditWeighing`) |
| Cancel | `CancelWeighingSettings` | puts the old values back |
| Save | `SaveWeighingSettingsAsync` | checks, then saves |

Save checks: interval in hours, at least one minute; units, shots and calibration whole numbers of 1 or more; at least one trigger chosen. The first problem is shown in `WeighingSettingsError` and nothing is saved.

Then `TwincatDispenserDataService.SaveWeighingSettingsAsync(settings)`:

1. If the PLC names are mapped: `WriteWeighingSettings` writes them. **It throws when the PLC is not connected, and then the file is not changed either.**
2. Writes `Settings\GlueSettings.json`.

Defaults: every 120 minutes, 3 shots, calibration every 24 hours. A change is written to the access log. A lower access level cancels an open edit.

## 11. Export

`Export()` writes the tab in front: `_csv.Export(headers, rows, "GlueWeight_" + time + ".csv")` with `GlueExportHeaders()` and `GlueExportRows()`. It contains all weighings of the window, not only the visible rows.

## 12. Data and settings

**PLC names** (`PlcSymbols.json`, section `Glue`; the machine uses the copy in `C:\TEAL\Data`)

| Entry | Type | Today |
|---|---|---|
| `Gantries.Front.Station`, `Gantries.Rear.Station` | number | 1, 2 |
| `Weighing.Count` | UDINT | blank |
| `Weighing.Station`, `Path` | INT | blank |
| `Weighing.Speed` (mm/s), `WeightMg`, `NominalMg`, `LowerLimitMg`, `UpperLimitMg` | REAL | blank |
| `Weighing.IsManual` | BOOL | blank; used for the PD-17 rule in HIVE |
| `Regressions[]`: `Gantry`, `Path`, `W`, `B`, `R2` | LREAL | W, B, R2 blank |
| `WeighingSettings`: `ByTime`, `IntervalMinutes`, `ByUnitCount`, `IntervalUnits`, `AtShiftStart`, `AtShiftEnd`, `ShotsPerWeighing`, `CalibrationIntervalHours` | BOOL / INT | blank |

**Database** (`TEAL_Master`; run `GlueData.sql` by hand once, safe to run again)

| Table | One row for | Columns |
|---|---|---|
| `GlueWeighingData` | each weighing | WeighingTime, Shift, Gantry, Path, Speed, WeightMg, NominalMg, LowerLimitMg, UpperLimitMg, Result |
| `GlueRegressionData` | each calibration | CalibratedAt, Gantry, Path, W, B, R2 (NULL = not reported) |
| `GlueHealthData` | see [SOP_Health.md](SOP_Health.md) | |

`DeleteGlueDataJob` deletes rows older than `RetentionDaysForGlueData` (100 today, never less than 7) at 23:30. The newest calibration of each gantry and path is always kept.

**Files**

| File | Content |
|---|---|
| `C:\TEAL_Log_Data\MachineData\GlueWeighing\GlueWeighing_yyyyMMdd.csv` | every weighing; deleted after `RetentionDaysForCSV` (30) days |
| `C:\TEAL\Data\Settings\GlueSettings.json` | weighing settings and the Health tab's dosages and limits |
| `C:\TEAL\Data\Settings\GlueRegressionTimes.json` | when each calibration was first seen |

**Who else uses this service**: `HiveUnitDataBuilder` (glue keys of each unit), `GlueWarningMonitor` (pop-ups), the Home page's glue panel. Check them before changing an interface method.

## 13. How to change things

**Connect the PLC.** Fill the `Glue.Weighing` names in `C:\TEAL\Data\PlcSymbols.json` and restart. No code change. The PLC must write the values first, then raise the counter, and hold them.

**Make the regression chart appear.**
- Simple: in `BuildRegression`, set `HasRegression = regression != null`, and choose a fixed speed range for the line when there are no points.
- Complete: add the ten points to the PLC, to `GlueRegressionSymbols`, and to `GetGlueRegressionsAsync`, which must fill `GlueRegression.Points`.

**Add a value to each weighing** (for example temperature). Change all of these:
1. `GlueWeighingRecord` in `DispenserModels.cs`;
2. `GlueWeighingSymbols` and the `Weighing` section of `PlcSymbols.json`;
3. `OnWeighings`: read it, set it, and add it to the CSV `Append`;
4. the column list where the `GlueWeighing` store is created in `App.xaml.cs`, in the same order as step 3;
5. `WeighingsFromCsvAsync`;
6. `GlueData.sql` plus an `ALTER TABLE` for existing machines, then `Master.Repository\Model\GlueData.cs`, `SQLDataAccess.Glue.cs` and `GlueDataRepository`;
7. `GlueWeighingRow`, the XAML table, `GlueExportHeaders` and `GlueExportRows`.

**Add a gantry.** The names "Front" and "Rear" are fixed in the view model (`FrontGantry`, `RearGantry`) and in the XAML. A third gantry in the map is recorded, but has no chart.

**Change the default window.** `SetDefaultWindow()` in `AudioDataViewModel.cs`. It applies to every tab.

## 14. Troubleshooting

| Problem | Look at |
|---|---|
| "No glue weighings from ... to ..." | `Glue.Weighing.*` blank? Right time window? |
| Weighings in the CSV but not on screen | The table is empty or missing. Error log: "Glue", "Database". The CSV is used only when the query **fails** |
| Database errors appear only once | Intended: `DbFailed` logs each kind once until it works again |
| Weighing in the table but not in a chart | Gantry is "Station n" (station number not in the map) or another path is selected |
| Regression area empty | Known fault, section 9 |
| "Could not save: the PLC at ... is not reachable" | Names are mapped but the PLC is not in Run. Nothing was saved |
| Edit is grey | Needs Level 2, and the settings must be loaded |

## 15. Known gaps on 2026-12-28

1. Every PLC name in `Glue` is blank, so there is no weighing or calibration on screen yet. Settings are saved in the file only.
2. The regression chart cannot appear (section 9).
3. `GetLatestRegressionsAsync` exists in the repository but nothing uses it: after a restart without PLC the last calibration is not shown.

---

# Part B - Every class and method

Taken from the source code. "Calls" lists the methods of this area each method uses. Text after the dash is the comment in the code.

#### File `Nova.ViewModels/Pages/Data/AudioDataViewModel.cs`

**class `AudioDataViewModel`** - The Data page - Audio SW DFM v5.4 slides 59 (I/O) and 60 (Tossing), with the Yield, Health and Glue tabs of S2.4.4 Data page X4 for a dispenser. The slide's three key requirements are Filter time, IO/Tossing and Data Export. Layout is 4/5 width for the tab's own content and 1/5 for the summary column (unit SN, Hourly/Daily, I/O Summary, Tossing Summary, Export), which every tab but Health keeps - S2.4.4.4 draws Health across the full width. I/O, Tossing and Yield are three projections of one query: switching between them re-projects the same records rather than re-querying, so they can never show different windows. Glue reads the weighings in the same window. Health is the cartridges and nozzles as they are now, so it has no time filter. The page is split over four files: this one (tabs, filter, loading, export), and one each for the production tabs, Glue and Health.

- property `override AppPageNames PageName`
- property `static double? TargetYieldPercent` - The yield target drawn on the Yield tab, in percent. Set by the host from App.config (TargetYieldPercent) before the page is built; null draws no line.
- property `ObservableCollection<string> Views`
- property `bool IsIoView`
- property `bool IsTossingView`
- property `bool IsYieldView`
- property `bool IsHealthView`
- property `bool IsGlueView`
- property `bool IsProductionView` - I/O, Tossing and Yield: the tabs built from unit records, with the unit table and Hourly/Daily.
- property `bool IsTimeFiltered` - Health shows the machine as it is now, so it has no From/To.
- property `bool HasBuckets` - Hourly | Daily: the production tabs, and Glue's trend (S2.4.4.5 slides 3 and 4).
- property `bool HasSummaryColumn` - The 1/5 summary column (unit SN, I/O and Tossing Summary, Export). S2.4.4.4 draws Health across the full width without it, so its Export moves up to the filter row.
- property `string QueryButtonText`
- `partial void OnSelectedViewChanged(string value)`
- property `ObservableCollection<string> Buckets`
- bindable property `string SelectedBucket`
- property `bool IsDaily`
- `partial void OnSelectedBucketChanged(string value)`
  - Calls: `SetDefaultWindow`, `RefreshCommand.Execute`
- `private void SetDefaultWindow()` - Hourly shows the latest 12 hours, as S2.4.4.3 asks ("The latest 12-hour data is displayed by default") and slide 59's twelve hourly columns show. Daily shows the latest seven days.
- bindable property `DateTime StartTime`
- bindable property `DateTime EndTime`
- bindable property `bool IsBusy`
- bindable property `string ProductionStatus`
- bindable property `string GlueStatus`
- bindable property `string HealthStatus`
- property `string StatusText` - The status line for the tab in front.
- property `IAsyncRelayCommand RefreshCommand`
- property `IRelayCommand ExportCommand`
- `partial void OnIsBusyChanged(bool value)`
- `private async Task RefreshAsync()`
  - Calls: `LoadGlueAsync`
- `private bool CanExport()`
- `private void Export()` - Slide 59's Export: writes the tab in front, all of it, not just the rows on screen.
  - Calls: `_csv.Export`, `GlueExportHeaders`, `GlueExportRows`
- property `bool CanEditSettings` - The Glue and Health settings are OSS settings (S2.4.4.4: "OSS may configure"), so Level 2 and up may change them.
- `protected override void OnAccessLevelChanged(Nova.Abstractions.Data.AccessLevel level)`
  - Calls: `CancelWeighingSettings`, `ResetWindowAndRefresh`
- `public AudioDataViewModel( IAppSession session, IProductionRepository production = null, ICsvExportService csv = null, IDialogService dialog = null, IDispenserDataService dispenser = null, IAccessLog accessLog = null, ICoordinateDataSource coordinates = null)`
  - Calls: `SetDefaultWindow`, `BuildGlue`
- `public override void OnNavigatedTo()` - FAM 2 RPT_PS_05: the page opens on its default window every time, rather than on whatever range the last operator left (the view model lives for the whole HMI).
  - Calls: `base.OnNavigatedTo`, `ResetWindowAndRefresh`
- `private void ResetWindowAndRefresh()`
  - Calls: `SetDefaultWindow`, `RefreshCommand.Execute`
- `private static IReadOnlyList<T> Empty<T>()`
- `private void LogAction(string action)` - Slide 44: "All L1/L2/L3 actions are recorded in machine log".

#### File `Nova.ViewModels/Pages/Data/AudioDataViewModel.Glue.cs`

**class `AudioDataViewModel`** - The Glue tab - S2.4.4.5 Glue Weight (slides 2 to 4). Layout the slides': the glue weight SPC trend chart across the top, one chart per gantry, each with its own glue path buttons; below, on the left the glue weight / speed regression diagram (its own gantry and path buttons) over the regression function, and on the right the raw data over the weighing settings. The trend follows the summary column's Hourly | Daily switch, as slides 3 and 4 show: one point per hour of the latest 12, or per day of the latest seven, each the mean of the weighings in it.

- property `ObservableCollection<string> GluePaths` - "Path 1", "Path 2", ... as found in the weighings and calibrations.
- bindable property `string FrontGluePath`
- bindable property `string RearGluePath`
- `partial void OnFrontGluePathChanged(string value)`
  - Calls: `BuildGlueTrend`
- `partial void OnRearGluePathChanged(string value)`
  - Calls: `BuildGlueTrend`
- bindable property `ISeries[] FrontGlueSeries`
- bindable property `ISeries[] RearGlueSeries`
- bindable property `Axis[] FrontGlueXAxes`
- bindable property `Axis[] RearGlueXAxes`
- bindable property `Axis[] FrontGlueYAxes`
- bindable property `Axis[] RearGlueYAxes`
- bindable property `string GlueTrendDateText` - The date(s) the hourly trend covers, shown beside each gantry's name. Slide 3 prints the date under every hour, but a chart label here is one line, and twelve repeats of one date is clutter. Empty in Daily, whose labels are dates.
- bindable property `bool HasFrontGlue`
- bindable property `bool HasRearGlue`
- property `ObservableCollection<GlueWeighingRow> GlueWeighings` - The raw data table, newest first.
- property `ObservableCollection<string> RegressionGantries`
- bindable property `string RegressionGantry`
- bindable property `string RegressionPath`
- `partial void OnRegressionGantryChanged(string value)`
  - Calls: `BuildRegression`
- `partial void OnRegressionPathChanged(string value)`
  - Calls: `BuildRegression`
- bindable property `ISeries[] RegressionSeries`
- bindable property `Axis[] RegressionXAxes`
- bindable property `Axis[] RegressionYAxes`
- bindable property `string RegressionEquation` - "y = -0.0538x + 3.0521", printed on the diagram as slide 3 does.
- bindable property `string RegressionR2Text` - "R² = 0.9552".
- bindable property `string RegressionCalibratedText`
- bindable property `bool HasRegression`
- property `string WeighingFrequencyText` - "2 hours/one time", or "Off".
- property `string WeighingTimesText` - Shots per weighing - the slide's "Weighing times".
- property `string CalibrationFrequencyText` - "24 hours/one time".
- property `bool HasUnitTrigger` - The SOP's extra triggers - shown only when one is on, so the table is the slide's three rows otherwise.
- property `string UnitTriggerText`
- property `bool HasShiftTrigger`
- property `string ShiftTriggerText`
- bindable property `bool HasWeighingSettings`
- bindable property `bool IsEditingWeighing`
- property `bool ShowUnitTriggerRow` - The unit-count row: when that trigger is on, or while editing so it can be switched on.
- property `bool ShowShiftTriggerRow`
- bindable property `bool WeighByTime`
- bindable property `string WeighIntervalHours` - Edited in hours, as the slide states it; kept in minutes.
- bindable property `bool WeighByUnitCount`
- bindable property `string WeighIntervalUnits`
- bindable property `bool WeighAtShiftStart`
- bindable property `bool WeighAtShiftEnd`
- bindable property `string WeighShots`
- bindable property `string CalibrationHours`
- bindable property `string WeighingSettingsError`
- property `IRelayCommand EditWeighingSettingsCommand` - Level 2 and up, once the settings have been read (built by hand: the toolkit's CanExecute needs C# 9).
- `private bool CanEditWeighing()`
- `private void EditWeighingSettings()`
- `private void CancelWeighingSettings()` *(button command `CancelWeighingSettingsCommand`)*
  - Calls: `LoadWeighingFields`
- `private async Task SaveWeighingSettingsAsync()` *(button command `SaveWeighingSettingsCommand`)*
  - Calls: `TryParseHours`, `TryParseCount`, `_dispenser.SaveWeighingSettingsAsync`, `LoadWeighingFields`, `LogAction`, `WeighingSummary`
- `private void LoadWeighingFields()`
- `private static string WeighingSummary(GlueWeighingSettings s)`
- `private static string FormatMinutesPerTime(int minutes)` - "2 hours/one time"; minutes when the interval is not whole hours.
  - Calls: `FormatHoursPerTime`
- `private static string FormatHoursPerTime(int hours)`
- `private static bool TryParseCount(string text, out int value)`
- `private static bool TryParseHours(string text, out double hours)`
  - Calls: `GantryDosageRow.TryParsePositive`
- `private async Task LoadGlueAsync()`
  - Calls: `Empty`, `BuildGlue`, `LoadWeighingFields`, `_dispenser.GetGlueWeighingsAsync`, `_dispenser.GetGlueRegressionsAsync`, `_dispenser.GetWeighingSettingsAsync`
- `private void BuildGlue()`
  - Calls: `BuildGlueTrend`, `BuildRegression`
- `private static int PathNumber(string pathText)`
- `private List<GlueWeighingRecord> ForGantry(string gantry, int path)`
- `private void BuildGlueTrend(string gantry)` - One gantry's trend for its chosen path: the mean weight of each hour (or day) as a point with its value printed over it, out-of-spec points red, and USL, Nominal and LSL as dashed lines named on the right, as slides 3 and 4 draw them.
  - Calls: `ForGantry`, `PathNumber`, `GlueTrendXAxes`, `GlueBucketOf`, `SpecLine`, `GlueBucketLabel`, `SpecLabel`
- `private static LineSeries<ObservablePoint> SpecLine(string name, double value, int buckets, SKColor colour)` - A dashed spec line across the whole chart, on the right-hand axis.
- `private static string SpecLabel(double value, double lsl, double nominal, double usl)`
- `private Axis[] GlueTrendXAxes(List<DateTime> buckets)` - One label per bucket: "08:00-09:00" hourly, "2024/11/18" daily. Hourly, the date goes beside the gantry's name (`GlueTrendDateText`) rather than in an axis title, which would take chart height the tab cannot spare.
  - Calls: `GlueBucketLabel`
- `private string GlueBucketLabel(List<DateTime> buckets, int i)`
- `private DateTime GlueBucketOf(DateTime time)` - A weighing's hour, or its calendar day in Daily.
- `private void BuildRegression()` - The chosen gantry and path's last calibration: its ten points in red, the fitted line, and the equation and R² printed on the diagram (slide 3).
  - Calls: `PathNumber`, `BuildRegressionAxes`
- `private void BuildRegressionAxes(GlueRegression regression)` - The weight axis leaves the top third of the diagram clear, so the equation printed there (slide 3) never sits on a calibration point; the speed axis starts at 0, as the slide's does.
- `private static IReadOnlyList<string> GlueExportHeaders()`
- `private IReadOnlyList<IReadOnlyList<string>> GlueExportRows()`

#### File `Nova.ViewModels/Pages/Data/DataPageRows.cs`

**enum `HealthLevel`** - How a Health tab value stands against its thresholds. Drives the row colour.

**class `GlueWeighingRow`** - One glue weighing in the Glue tab's raw data table - S2.4.4.5's columns: Date, Time, Shift, Gantry, Path, Speed, then Value, LSL, USL and Result under "Glue weight SPEC".

- `public GlueWeighingRow(GlueWeighingRecord record)`
- property `string Date`
- property `string Time`
- property `string Shift`
- property `string Gantry`
- property `string PathNumberText`
- property `string SpeedText`
- property `string WeightText`
- property `string LowerLimitText`
- property `string UpperLimitText`
- property `string ResultText`
- property `bool IsFail` - Drives the red row tint, as for a failing unit.

**class `HealthLegendRow`** - One row of a Health tab colour key - S2.4.4.4's "Color | Explain and Detail | Threshold (Minimum, Maximum)" tables beside the nozzle and glue tables.

- `public HealthLegendRow(HealthLevel level, string detail, string minimum, string maximum)`
- property `HealthLevel Level`
- property `string Detail`
- property `string Minimum`
- property `string Maximum`

**class `GlueCartridgeRow`** - One gantry's glue cartridge on the Health tab (S2.4.4.4 section 2.1): what has been used since the glue change, what is left, and how that stands against the low-glue thresholds. The arithmetic is the spec's own. Remaining = cartridge - produced x glue per product - long purges - short purges - weighings, where one weighing uses the glue of one finished product. The spec's example gives front 278.24 g, 92.75 % and 4637 more products; rear 2.69 g, 8.97 % and 449. The share is taken from the grams as displayed (2.69, not 2.694), so the bar's percentage is the one the table's grams give - and the one the spec prints.

- `public GlueCartridgeRow(GlueCartridgeStatus status, GantryGlueDosage dosage, GlueControlSettings settings)`
- property `string Gantry`
- property `string GlueSn`
- property `bool HasDosage`
- property `double RemainingPercent` - 0 to 100.
- property `double RemainingRatio` - 0 to 1, for the gauge bar's two star columns.
- property `string CartridgeText`
- property `string TheoreticalOutputText`
- property `string GluePerProductText`
- property `string ProducedText`
- property `string ProductGlueText`
- property `string LongPurgeCyclesText`
- property `string LongPurgeDoseText`
- property `string LongPurgeTotalText`
- property `string ShortPurgeCyclesText`
- property `string ShortPurgeDoseText`
- property `string ShortPurgeTotalText`
- property `string WeighingCyclesText`
- property `string WeighingTotalText`
- property `string RemainingText`
- property `string RemainingPercentText`
- property `string EstimatedOutputText`
- property `HealthLevel Level`
- property `string StatusText`

**class `PotLifeRow`** - One gantry's glue pot life on the Health tab (S2.4.4.4 section 2.2). MES is polled for it; at zero the machine stops and HIVE goes to downtime.

- `public PotLifeRow(GlueCartridgeStatus status, double warningHours)`
- property `string Gantry`
- property `string GlueSn`
- property `string RemainingText`
- property `string ThresholdText`
- property `HealthLevel Level`
- property `string StatusText`

**class `NozzleHealthRow`** - One nozzle on the Health tab (S2.4.4.4 section 1, thresholds from PD-12).

- `public NozzleHealthRow(NozzleHealthRecord record, double warningHours, double criticalHours)`
- property `string Gantry`
- property `string ValveSn`
- property `string NozzleId`
- property `string ValueText`
- property `string LowerLimitText`
- property `string UpperLimitText`
- property `double Ratio` - 0 to 1, for the health bar's two star columns.
- property `HealthLevel Level`
- property `string StatusText`

**class `GantryDosageRow`** - One gantry's glue dosages in the Health tab's settings card, edited as text and checked on Save - the same approach as the Config page's spec limits.

- `public GantryDosageRow(GantryGlueDosage dosage)`
  - Calls: `Format`
- property `string Gantry`
- bindable property `string CartridgeWeight`
- bindable property `string GluePerProduct`
- bindable property `string LongPurgeDose`
- bindable property `string ShortPurgeDose`
- bindable property `string Error` - Why Save refused this row, or null.
- `public bool TryBuild(out GantryGlueDosage dosage)` - Parses the row. Sets `Error` and returns false when it cannot be saved.
  - Calls: `TryParsePositive`, `TryParseNonNegative`
- `internal static string Format(double value)`
- `internal static bool TryParseNonNegative(string text, out double value)`
- `internal static bool TryParsePositive(string text, out double value)`
  - Calls: `TryParseNonNegative`

#### File `Nova.Abstractions/Services/Plc/IDispenserDataService.cs`

**interface `IDispenserDataService`** - The glue side of a dispenser, for the Data page's Glue and Health tabs (S2.4.4.4 Health & Early-warning, S2.4.4.5 Glue Weight). Weighings and the regression come from the machine (the weighing scale and the calibration); pot life and nozzle health come from MES. The two settings objects are owned by the HMI and edited by OSS.

- `Task<IReadOnlyList<GlueWeighingRecord>> GetGlueWeighingsAsync(DateTime start, DateTime end)`
- `Task<IReadOnlyList<GlueRegression>> GetGlueRegressionsAsync()` - The regression from each gantry's last calibration.
- `Task<IReadOnlyList<GlueCartridgeStatus>> GetGlueCartridgesAsync()` - The glue in each gantry's cartridge since the last glue change.
- `Task<IReadOnlyList<NozzleHealthRecord>> GetNozzleHealthAsync()`
- `Task<GlueHealthSnapshot> GetSavedHealthAsync()` - The Health figures last saved in the database, only while the PLC is not live (null otherwise, and without a database). For the Health tab only: the getters above stay live.
- `Task<GlueWeighingSettings> GetWeighingSettingsAsync()`
- `Task SaveWeighingSettingsAsync(GlueWeighingSettings settings)`
- `Task<GlueControlSettings> GetGlueControlSettingsAsync()`
- `Task SaveGlueControlSettingsAsync(GlueControlSettings settings)`

#### File `Nova.Abstractions/Data/Models/DispenserModels.cs`

**class `GlueWeighingRecord`** - One automatic glue weighing: one gantry, one glue path (S2.4.4.5 Glue Weight, raw data table). Weights are in milligrams, as HIVE's last_glue_weight.

- property `DateTime Time`
- property `string Shift` - "DS" or "NS".
- property `string Gantry` - "Front" or "Rear".
- property `int Path` - Glue path number, from 1.
- property `double DispenseSpeed` - Dispensing speed of the weighing, mm/s (the raw data table's Speed column).
- property `double WeightMg`
- property `double NominalMg`
- property `double LowerLimitMg`
- property `double UpperLimitMg`
- property `bool IsPass`

**class `GlueCalibrationPoint`** - One calibration point behind a glue regression.

- `public GlueCalibrationPoint(double x, double y)`
- property `double X`
- property `double Y`

**class `GlueRegression`** - The linear regression from one gantry and glue path's last calibration - HIVE keys w, b and R2 (Audio SW DFM v5.4 slide 18). S2.4.4.5 fits it by least squares to ten points: glue weight (mg) = a x dispensing speed (mm/s) + b, where a is W.

- property `string Gantry`
- property `int Path` - Glue path number, from 1.
- property `double W`
- property `double B`
- property `double R2`
- property `DateTime? CalibratedAt`
- property `string InputName` - What the regression's input is, e.g. "Dispensing speed (mm/s)".
- property `IReadOnlyList<GlueCalibrationPoint> Points`

**class `GlueWeighingSettings`** - When the automatic weighing scale runs (SOP-35401735 "Automatic Weighing Scale": time, count of cycles, start or end of shift) and how (S2.4.4.5: weighing times, calibration frequency).

- property `bool ByTime`
- property `int IntervalMinutes`
- property `bool ByUnitCount`
- property `int IntervalUnits`
- property `bool AtShiftStart`
- property `bool AtShiftEnd`
- property `int ShotsPerWeighing` - Shots dispensed onto the scale for one weighing.
- property `int CalibrationIntervalHours` - Hours between glue calibrations (the regression's refresh) - S2.4.4.5's "Calibration frequency".
- `public GlueWeighingSettings Copy()`

**class `GlueCartridgeStatus`** - The glue in one gantry's cartridge, as the machine counted it since the last glue change (S2.4.4.4 section 2.1). Every glue change resets the counts.

- property `string Gantry`
- property `string GlueSn`
- property `DateTime? ChangedAt`
- property `int ProducedQty`
- property `int LongPurgeCycles`
- property `int ShortPurgeCycles`
- property `int WeighingCycles`
- property `double? RemainingPotLifeHours` - Remaining pot life from MES, in hours. Null when MES has not answered.

**class `GantryGlueDosage`** - One gantry's glue dosages, set by OSS (S2.4.4.4 section 2.1). Grams.

- property `string Gantry`
- property `double CartridgeWeightG`
- property `double GluePerProductG`
- property `double LongPurgeDoseG`
- property `double ShortPurgeDoseG`
- `public GantryGlueDosage Copy()`

**class `GlueControlSettings`** - The dosages and warning thresholds behind the Health tab (S2.4.4.4). OSS set them to suit the station.

- property `List<GantryGlueDosage> Gantries`
- property `double LowGluePercent` - Remaining glue at or below this share is "low" and staging is requested. Default 20 %.
- property `double EmptyGluePercent` - Remaining glue at or below this share must be changed now. Default 5 %.
- property `double PotLifeWarningHours` - Remaining pot life at or below this many hours is a warning. Default 0.5 h.
- property `double NozzleWarningHours` - Nozzle health below this is a warning, prompted every 4 hours (PD-12). Default 24.
- property `double NozzleCriticalHours` - Nozzle health at or below this is critical, prompted every 2 hours (PD-12). Default 12. At, not below: S2.4.4.4 draws its 12 h rear nozzle red.
- `public GlueControlSettings Copy()`
  - Calls: `g.Copy`

**class `GlueHealthSnapshot`** - The Health tab's figures as last saved in the database (TEAL_Master [GlueHealthData]): shown, labelled with `SavedAt`, while the PLC is not live. Never handed to HIVE or the glue warnings, which take only live values.

- property `DateTime SavedAt` - The newest of the rows below.
- property `IReadOnlyList<GlueCartridgeStatus> Cartridges`
- property `IReadOnlyList<NozzleHealthRecord> Nozzles`

**class `NozzleHealthRecord`** - One nozzle's health as MES reports it (S2.4.4.4 section 1). The valve SN and nozzle ID must match what is fitted on the machine.

- property `string Gantry`
- property `string ValveSn`
- property `string NozzleId`
- property `double Value` - Remaining health, in hours.
- property `double LowerLimit`
- property `double UpperLimit`

#### File `Nova.Wpf.App/Services/Twincat/Data/TwincatDispenserDataService.cs`

**class `TwincatDispenserDataService`** - `IDispenserDataService` on the PLC: the Data page's Glue and Health tabs, Home's glue panel and the glue warnings. Every PLC variable comes from the symbol map, section Glue. Weighings. The PLC counts finished weighings up (Glue.Weighing.Count) and holds the last one's values; each is saved to the Glue weighing records (`MachineRecordStore`), which the Glue tab reads back.; Cartridges and nozzles. Live counters and hours per gantry, as ADS notifications. The glue SN, valve SN and when the cartridge was changed are the HMI's own (`IConsumableStore`, written by the planned-downtime procedures).; Regressions. W, B and R² per gantry and glue path from the PLC; when they were calibrated is the time the HMI first saw them change, kept in `Data\Settings\GlueRegressionTimes.json`.; Settings. The weighing settings and glue control settings are the HMI's (`Data\Settings\GlueSettings.json`). The weighing settings are also written to the mapped PLC variables on Save and each time the PLC comes back.; A figure whose variable is blank in the map is left out (shown as unknown), never made up. Database (TEAL_Master, when there is one: `IGlueDataRepository`, Master.DB.Scripts\GlueData.sql). Each weighing is also saved in [GlueWeighingData] and the Glue tab reads it from there (the CSV is kept, and read when the database fails); each new calibration goes to [GlueRegressionData]; each gantry's cartridge and nozzle figures go to [GlueHealthData] when they change, at most once a minute per gantry, and only once every mapped figure has been reported. The getters stay live-only (HIVE and the glue warnings use them); the stored health is offered only through `GetSavedHealthAsync`.

- `public TwincatDispenserDataService( TwincatPlcConnection plc, PlcSubscriptions subscriptions, GlueSymbols glue, IConsumableStore consumables, MachineRecordStore weighings, string dataDirectory, Func<string> currentShift, IGlueDataRepository glueData = null, Func<string, string, double?> potLifeFromMes = null)`
- `public void Start()` - Follows the live glue figures and the weighing counter, for the life of the HMI.
  - Calls: `Watch`, `_weighingCounter.Start`, `StartRecording`, `WriteWeighingSettings`, `Settings`
- `private void Watch(string symbol, Type type)`
  - Calls: `_subscriptions.Watch`
- `private void OnWeighings(int count)` - Runs on a worker thread: the PLC still holds the last weighing.
  - Calls: `PlcValues.Number`, `GantryOfStation`, `_weighings.Append`, `MachineRecordStore.Number`, `_glueData.AddWeighingAsync`, `DbOk`, `Pend`, `DbFailed`
- `private string GantryOfStation(double? station)` - The gantry name the map gives a station number; the number itself when none does.
- `public async Task<IReadOnlyList<GlueWeighingRecord>> GetGlueWeighingsAsync(DateTime start, DateTime end)` - From [GlueWeighingData] when there is a database; from the CSV without one, or when the database fails.
  - Calls: `_glueData.GetWeighingsAsync`, `DbOk`, `DbFailed`, `WeighingsFromCsvAsync`
- `private Task<IReadOnlyList<GlueWeighingRecord>> WeighingsFromCsvAsync(DateTime start, DateTime end)`
  - Calls: `_weighings.Query`, `MachineRecordStore.Field`, `MachineRecordStore.ParseNumber`
- `public Task<IReadOnlyList<GlueRegression>> GetGlueRegressionsAsync()` - Live from the PLC only (HIVE sends these with every unit); each new one is also saved in [GlueRegressionData].
  - Calls: `SeenAt`, `SaveRegression`
- `private DateTime? SeenAt(string key, double w, double b, out bool isNew)` - When the HMI first saw this regression; a changed W or B is a new calibration.
  - Calls: `WriteJson`
- `public Task<IReadOnlyList<GlueCartridgeStatus>> GetGlueCartridgesAsync()`
  - Calls: `Gantries`, `Consumable`, `Count`, `PotLife`
- `public Task<IReadOnlyList<NozzleHealthRecord>> GetNozzleHealthAsync()` - S2.4.4.4 section 1.1: the nozzle health is MES's (GET_RUBBER_VALVE_STATUS: REMAINING_TIME out of MAINTAIN_TIME, kept with the consumables by PD-12 and NozzleHealthGuard). The PLC's NozzleHoursLeft is used only for a gantry MES has not answered for, when it is mapped.
  - Calls: `Gantries`, `Consumable`, `Hours`
- `public async Task<GlueHealthSnapshot> GetSavedHealthAsync()`
  - Calls: `_glueData.GetLatestHealthAsync`, `DbOk`, `DbFailed`
- `private double? PotLife(string gantry, GantryConsumables consumable, GlueGantrySymbols map)` - MES's pot life for the gantry's glue (GET_GLUE_TIME_LEFT); the PLC's only when MES gives none.
  - Calls: `Hours`
- `private IEnumerable<KeyValuePair<string, GlueGantrySymbols>> Gantries()`
- `private GantryConsumables Consumable(string gantry)`
- `private int Count(string symbol)` - A live counter; 0 when not mapped or not reported.
- `private double? Hours(string symbol)` - A live REAL; null when not mapped or not reported, so the page shows it as unknown.
- `private void StartRecording()` - Notes which gantry's figures (or which regression) changed; a timer writes them.
  - Calls: `Gantries`, `RecordChanges`
- `private void OnRecordedValueChanged(object sender, string symbol)` - Runs on the ADS thread: only notes the change.
- `private void RecordChanges()` - On the timer: one [GlueHealthData] row per changed gantry (not within a minute of its last), and any new calibration.
  - Calls: `RetryPending`, `GetGlueRegressionsAsync`, `Gantries`, `GetGlueCartridgesAsync`, `GetNozzleHealthAsync`, `_glueData.AddHealthAsync`, `DbOk`, `DbFailed`
- `private void SaveRegression(GlueRegression regression)`
  - Calls: `_glueData.AddRegressionAsync`, `DbOk`, `Pend`, `DbFailed`
- `private static void Pend<T>(System.Collections.Concurrent.ConcurrentQueue<T> queue, T row)`
- `private void RetryPending()` - Inserts held back by a database fault, oldest first; stops at the first that fails again.
  - Calls: `_glueData.AddWeighingAsync`, `DbFailed`, `DbOk`, `_glueData.AddRegressionAsync`
- `private void DbOk(string kind)` - The next failure of this kind is reported again.
- `private void DbFailed(string kind, string message, Exception ex)` - Reported once per kind until it works again, so a missing table cannot fill the error log.
- `public Task<GlueWeighingSettings> GetWeighingSettingsAsync()`
  - Calls: `Settings`, `Weighing.Copy`
- `public Task SaveWeighingSettingsAsync(GlueWeighingSettings settings)` - Written to the PLC first (when mapped), then saved; a PLC that refuses them leaves the saved ones as they were.
  - Calls: `WriteWeighingSettings`, `Settings`, `settings.Copy`, `WriteJson`
- `private void WriteWeighingSettings(GlueWeighingSettings settings)`
  - Calls: `Write`
- `private void Write(string symbol, object value)`
- `public Task<GlueControlSettings> GetGlueControlSettingsAsync()`
  - Calls: `Settings`, `GlueControl.Copy`
- `public Task SaveGlueControlSettingsAsync(GlueControlSettings settings)`
  - Calls: `Settings`, `settings.Copy`, `WriteJson`
- `private SettingsFile Settings()`
  - Calls: `ReadJson`, `DefaultWeighing`, `Gantries`
- `private static GlueWeighingSettings DefaultWeighing()` - S2.4.4.5's settings: weigh every 2 hours, 3 times, calibrate every 24 hours.
- `private static T ReadJson<T>(string path) where T : class`
- `private static void WriteJson(string path, object value)` - Written through a temp file, so a power cut mid-save cannot leave a half-written file.

**class `SettingsFile`**

- property `GlueWeighingSettings Weighing`
- property `GlueControlSettings GlueControl`

**class `RegressionSeen`**

- property `double W`
- property `double B`
- property `DateTime At`

#### File `Nova.Wpf.App/Services/Twincat/Unit/PlcEventCounter.cs`

**class `PlcEventCounter`** - An event the PLC reports by counting one variable up (a finished unit, a finished weighing). Each step up is handed on, in order, on a worker thread, where the handler may read the PLC: the PLC holds the event's data until it counts the next one. The counter is an ADS notification watched for the life of the HMI. The value it has when first seen is the starting point, not that many events, and a counter that goes down (a PLC restart) is a new starting point. A DINT or a UDINT both read as 32 bits.

- `public PlcEventCounter(PlcSubscriptions subscriptions, string symbol, string what, Action<int> handler)`
- property `bool IsWired`
- `public void Start()`
  - Calls: `Report`, `_subscriptions.Watch`
- `private void Report()` - Runs on the ADS thread: nothing slow, the handler runs on a worker.
  - Calls: `Deliver`
- `private void Deliver(int events)`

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

#### File `Nova.Abstractions/Data/Repositories/IGlueDataRepository.cs`

**interface `IGlueDataRepository`** - The Data page's Glue and Health figures in TEAL_Master: [GlueWeighingData] (one row per weighing), [GlueRegressionData] (one row per calibration) and [GlueHealthData] (one row per gantry each time its counters change, at most one a minute). Every call faults when the database cannot be reached or the table is missing (Master.DB.Scripts\GlueData.sql).

- `Task AddWeighingAsync(GlueWeighingRecord weighing)`
- `Task<IReadOnlyList<GlueWeighingRecord>> GetWeighingsAsync(DateTime start, DateTime end)` - The weighings from start up to end, oldest first.
- `Task AddRegressionAsync(GlueRegression regression)` - Saves one calibration; its CalibratedAt is the row's time (now when null).
- `Task<IReadOnlyList<GlueRegression>> GetLatestRegressionsAsync()` - The newest calibration of each gantry and path.
- `Task AddHealthAsync(DateTime time, GlueCartridgeStatus cartridge, NozzleHealthRecord nozzle)` - One gantry's cartridge and, when known, nozzle figures at `time`.
- `Task<GlueHealthSnapshot> GetLatestHealthAsync()` - The newest row of each gantry; null when there is none.

#### File `Master.Repository/Repositories/GlueDataRepository.cs`

**class `GlueDataRepository`** - `IGlueDataRepository` over [GlueWeighingData], [GlueRegressionData] and [GlueHealthData] (Master.DB.Scripts\GlueData.sql), the same way `ProductionRecorder` works over [ProductionData].

- `public GlueDataRepository(IDataAccess dataAccess)`
- `public Task AddWeighingAsync(GlueWeighingRecord weighing)`
  - Calls: `_dataAccess.AddGlueWeighingData`
- `public Task<IReadOnlyList<GlueWeighingRecord>> GetWeighingsAsync(DateTime start, DateTime end)`
  - Calls: `_dataAccess.GetGlueWeighingData`
- `public Task AddRegressionAsync(GlueRegression regression)`
  - Calls: `_dataAccess.AddGlueRegressionData`
- `public Task<IReadOnlyList<GlueRegression>> GetLatestRegressionsAsync()`
  - Calls: `_dataAccess.GetLatestGlueRegressionData`
- `public Task AddHealthAsync(DateTime time, GlueCartridgeStatus cartridge, NozzleHealthRecord nozzle)`
  - Calls: `_dataAccess.AddGlueHealthData`
- `public Task<GlueHealthSnapshot> GetLatestHealthAsync()`
  - Calls: `_dataAccess.GetLatestGlueHealthData`

#### File `Master.Repository/SQLDataAccess.Glue.cs`

**class `SQLDataAccess`** - The glue tables of the Data page's Glue and Health tabs (Master.DB.Scripts\GlueData.sql).

- `private static object DbValue(object value)`
- `public void AddGlueWeighingData(GlueWeighingData weighing)`
- `public List<GlueWeighingData> GetGlueWeighingData(DateTime start, DateTime end)`
- `public void AddGlueRegressionData(GlueRegressionData regression)`
  - Calls: `DbValue`
- `public List<GlueRegressionData> GetLatestGlueRegressionData()`
- `public void AddGlueHealthData(GlueHealthData health)`
  - Calls: `DbValue`
- `public List<GlueHealthData> GetLatestGlueHealthData()`
- `public void DeleteGlueDataBefore(DateTime retentionDate)`

#### File `Master.Repository/Model/GlueData.cs`

**class `GlueWeighingData`** - One row of [GlueWeighingData]: one automatic glue weighing.

- property `DateTime WeighingTime`
- property `string Shift`
- property `string Gantry`
- property `int Path`
- property `double Speed`
- property `double WeightMg`
- property `double NominalMg`
- property `double LowerLimitMg`
- property `double UpperLimitMg`
- property `bool Result`

**class `GlueRegressionData`** - One row of [GlueRegressionData]: one glue calibration of a gantry and path.

- property `DateTime CalibratedAt`
- property `string Gantry`
- property `int Path`
- property `double W`
- property `double B`
- property `double? R2` - Null when the PLC does not report R².

**class `GlueHealthData`** - One row of [GlueHealthData]: one gantry's cartridge and nozzle figures at a time.

- property `DateTime RecordTime`
- property `string Gantry`
- property `string GlueSn`
- property `DateTime? GlueChangedAt`
- property `int ProducedQty`
- property `int LongPurgeCycles`
- property `int ShortPurgeCycles`
- property `int WeighingCycles`
- property `double? RemainingPotLifeHours`
- property `string ValveSn` - The nozzle columns are null when the nozzle hours were not known.
- property `string NozzleId`
- property `double? NozzleHoursLeft`
- property `double? NozzleLifeHours`

#### File `Master.Scheduler/DeleteGlueDataJob.cs`

**class `DeleteGlueDataJob`** - Deletes the glue weighing and glue health rows older than App.config RetentionDaysForGlueData (100 when missing). At least 7 days are kept: HIVE reads the last week's weighings for every unit. The newest calibration of each gantry and path stays.

- `public Task Execute(IJobExecutionContext context)`
  - Calls: `DataAccess?.DeleteGlueDataBefore`

---

# Part C - Negative scenarios: questions and answers

Each scenario is a situation that can really happen on the line: the question, what the software does, and what to do. The answers come from reading the code; they were not tested on the machine. **GAP** means the software has no protection for this case today.

The PLC's weighing signals are not connected yet, so most of these can only happen after that is done.

## C1. Real scenarios

**Scenario 1: An engineer opens today's weighing CSV in Excel to check it. Later, weighings are missing for that time.**
- **What happens:** Excel locks the file. The HMI cannot write the row, and then it does not write to the database either (**GAP**). Those weighings are lost.
- **How to see it:** The error log says "A ... could not be handled".
- **What to do:** Copy the file and open the copy, or use Export on the tab.

**Scenario 2: The nozzle is slowly blocking. The weight falls every hour. Does the HMI stop the machine?**
- **What happens:** No. The point turns red and the status line counts it as out of spec, but there is no alarm and no stop from this tab. The PLC has to do that.
- **What to do:** Watch the trend, clean or change the nozzle, and calibrate again. Ask for a PLC alarm if the machine must stop.

**Scenario 3: The process engineer changes the weight limits at noon. Now a point is red although it is between the lines.**
- **What happens:** The lines show the newest limits. Each point is judged by the limits at the time of its own weighing.
- **What to do:** Nothing is wrong. Choose a time window that starts after the change.

**Scenario 4: SQL Server was stopped over the weekend. Is the data lost?**
- **What happens:** No. Every weighing is in the CSV. Up to 1000 are also waiting in memory and go into the database when it is back. While it is down, the tab shows the CSV data.
- **What to do:** Start SQL Server **before** closing the HMI. If the HMI is closed first, the waiting rows never reach the table; they stay only in the CSV. The tab then shows a gap for the weekend.

**Scenario 5: The PLC program was changed and the rear scale now reports station 3. The Rear chart is empty.**
- **What happens:** The map knows only stations 1 and 2. The weighings are saved as "Station 3" and shown in the table, but in no chart.
- **What to do:** Correct the station number in the PLC, or `Gantries.Rear.Station` in `PlcSymbols.json`. Rows already saved keep the wrong name.

**Scenario 6: To weigh less often, somebody types a unit interval of 40000.**
- **What happens:** The HMI accepts it, but the PLC value can only hold 32767 and would get -25536 (**GAP**). The scale would then weigh at the wrong time or not at all.
- **What to do:** Stay below 32767. To switch the trigger off, untick it instead of typing a big number.

**Scenario 7: The operator saves new settings while the PLC is stopped.**
- **What happens:** When the PLC names are mapped: "Could not save: the PLC at ... is not reachable or not in Run". Nothing is changed, neither in the PLC nor in the file.
- **What to do:** Save again when the PLC runs.

**Scenario 8: The scale fails and sends a value that is not a number.**
- **What happens:** The CSV gets the row, but the database does not accept it. It stays first in the waiting list and holds back all later rows that are waiting (**GAP**).
- **What to do:** Repair the scale, then restart the HMI to empty the waiting list.

**Scenario 9: The calibration was done, but the regression chart stays empty.**
- **What happens:** This is a known fault in the software, not in the calibration: the chart needs the measured points, and nothing provides them. See Part A, section 9.
- **What to do:** Read W, B and R2 in `[GlueRegressionData]` until it is corrected.

**Scenario 10: The PC clock is one day wrong after a battery change.**
- **What happens:** Weighings are saved with the PC time, so they appear on the wrong day. The HMI does not notice.
- **What to do:** Correct the clock first. Look for the rows under the wrong date.

**Scenario 11: The customer asks for the weighings of 5 months ago.**
- **What happens:** They are deleted: after 100 days in the database and 30 days in the CSV files.
- **What to do:** Export every month, or raise `RetentionDaysForGlueData` in App.config before the data is needed.

## C2. More questions: what if...?

### C2.1 What the operator types (weighing settings)

| Input | Accepted | Otherwise |
|---|---|---|
| Weighing frequency (hours) | a number, at least 1 minute | message, nothing is saved |
| Unit interval | whole number, 1 or more | message, nothing is saved |
| Weighing times | whole number, 1 or more | message, nothing is saved |
| Calibration frequency (hours) | whole number, 1 or more | message, nothing is saved |
| Triggers | at least one | "Choose at least one trigger, or the scale never weighs." |

**What if the number is very large?**
**GAP: there is no upper limit.** The PLC values are INT, with 32767 as the maximum. `WriteWeighingSettings` converts with `(short)`, which does not report an overflow: a unit interval of 40000 would reach the PLC as **-25536**. For the frequency the limit is about 546 hours. It does no harm today because the PLC names are blank. Add an upper limit in `TryParseCount` and `TryParseHours` **before** mapping them.

**What if a comma is typed instead of a dot (1,5)?**
The box does not take a comma, letters or a minus sign (`NumericInput`). Only digits and one dot can be typed.

**What if the PLC is not reachable while saving?**
If the PLC names are mapped: "Could not save: the PLC at ... is not reachable or not in Run". The file is not changed either. If they are blank, only the file is saved.

**What if the PLC refuses one value in the middle?**
The values before it are already in the PLC, the rest is not, and the file is unchanged. Save again. The HMI writes the file's settings to the PLC again when the PLC reconnects.

**What if the user's level drops while editing?**
The edit is cancelled and the old values come back.

### C2.2 Weighing data

**What if the weight is outside the limits?**
It is saved like any other, with `Result` 0, and counted in "N out of spec". This tab gives no alarm, no pop-up and no machine stop: that is the PLC's job.

**What if the PLC does not give the weight or a limit?**
If one of weight, nominal, lower or upper is not mapped, nothing is saved, **and nothing is logged**. If the name is mapped but cannot be read, the weighing is lost and logged as "could not be handled".

**What if the CSV file is open in Excel?**
**GAP: the weighing can be lost completely.** The CSV is written first; if Excel has locked the file, writing fails and the database step is not reached. The error log says "A ... could not be handled". Copy the file before opening it. To fix it, put `_weighings.Append` in its own `try / catch` so the database is still written.

**What if two weighings finish very quickly?**
Only the last one is saved, because the PLC holds only one. The log says how many finished.

**What if the station number is unknown?**
The weighing is saved as "Station n". It is in the table, but not in a chart.

**What if the lower limit is above the upper limit?**
**GAP: not checked.** Every weighing is then out of spec.

**What if the weight is NaN?**
**GAP: not checked.** The CSV row is written, but SQL Server does not accept NaN, so the record goes to the waiting list and fails each time. It stays first and **blocks all later waiting records** until the HMI restarts. Check with `double.IsNaN` in `OnWeighings`.

**What if the HMI was closed during a weighing?**
It is not recorded. The first counter value after a start is only the starting point.

### C2.3 Database and files

**What if the database is down?**
New weighings go to the CSV and to a waiting list, tried again every 5 seconds. The tab reads the CSV instead. The error is logged once, not every time.

**What if it stays down for long?**
The waiting list holds 1000 records; after that the oldest is dropped without a message. The CSV still has all of them.

**What if the HMI closes while records are waiting?**
**GAP:** the waiting list is only in memory. Those weighings stay in the CSV, but are never added to the table. A waiting calibration is lost, because it is already marked as seen.

**What if `GlueData.sql` was never run?**
The same as a database that is down: CSV only, and an error in the log.

**What if the table is empty but the CSV has data?**
The tab shows nothing. The CSV is used only when the query **fails**.

**What if a CSV row is cut off (power failure)?**
A row without limits or without a valid time is skipped.

**What if `GlueSettings.json` is damaged?**
It is logged and the default settings are used. **The dosages of the Health tab are gone too**, because they are in the same file. The next save replaces it; restore a copy first if you have one.

### C2.4 Screen

**What if the end time is before the start time?**
"End time is before start time." Nothing is loaded; the old data stays on screen.

**What if there is a lot of data?**
The table shows the newest 500 rows. Charts and export use all of them. **GAP:** the length of the time window is not limited, so a very long one can be slow.

**What if an hour has no weighing?**
It has no point; the line goes across.

**What if export fails (file open, no permission)?**
"Failed to save the CSV: ..." is shown and nothing is lost. With no data the Export button is off.
