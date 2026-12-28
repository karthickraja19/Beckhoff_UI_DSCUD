# SOP: Health tab (Data page) - how the code works

For developers who have to use, fix or extend the Health tab and the glue and nozzle warnings. Written from the code on 2026-12-28.

- **Part A**: the flows step by step. **Part C, at the end of this document**, has real negative scenarios as questions and answers. **Part B**: every class and method.

Related: [SOP_Glue.md](SOP_Glue.md) (the service both tabs share), [SOP_HIVE.md](SOP_HIVE.md), [SOP_Axes.md](SOP_Axes.md).

---

# Part A - How it works

## 1. What the tab shows

| Area | Content |
|---|---|
| Nozzle Health | hours left of each gantry's nozzle, with a bar |
| Glue Control | what each cartridge has used, what is left, estimated units |
| Pot life | hours until the open glue expires |
| Settings | dosages per gantry and the warning limits |

**The tab only shows. The warnings come from another class**, `GlueWarningMonitor`, which runs all the time on every page.

> Do not mix up two things called "health". This tab is glue and nozzle health (`[GlueHealthData]`). The table `[HealthData]` is the machine's run / idle / down time, written by `MachineHealthRecorder` and shown on the **Home** page (section 11).

## 2. The big picture

```
 PLC counters ----> PlcSubscriptions --+
 MES pot life ----> GluePotLifePoller -+--> TwincatDispenserDataService --> AudioDataViewModel.Health.cs --> screen
 MES nozzle ------> consumables store -+             |                \--> GlueWarningMonitor --> pop-ups, PLC, MES, HIVE
                                                     v
                                              [GlueHealthData]
```

## 3. Where the files are

| File | Role |
|---|---|
| `Nova.Wpf.App\Views\Pages\Audio\AudioDataView.xaml` | the screen; shown by `IsHealthView` |
| `Nova.ViewModels\Pages\Data\AudioDataViewModel.Health.cs` | the tab |
| `Nova.ViewModels\Pages\Data\DataPageRows.cs` | **the calculations**: `GlueCartridgeRow`, `PotLifeRow`, `NozzleHealthRow`, `GantryDosageRow` |
| `Nova.Wpf.App\Services\Twincat\Data\TwincatDispenserDataService.cs` | the data source (`IDispenserDataService`) |
| `Nova.Wpf.App\Services\Hive\GluePotLifePoller.cs` | asks MES for the pot life |
| `Nova.Wpf.App\Services\Hive\GlueWarningMonitor.cs` | the warnings |
| `Nova.Wpf.App\Views\Dialogs\GlueAlertWindow.xaml.cs` | the warning window |
| `Nova.Wpf.App\Services\Hive\NozzleHealthGuard.cs` | nozzle check before production |

## 4. Start-up (App.xaml.cs)

1. `GlueWarningMonitor.Start()`: does nothing without a data source; first check after 15 seconds, then every minute.
2. `TwincatDispenserDataService.Start()`: see [SOP_Glue.md](SOP_Glue.md) section 4.
3. `GluePotLifePoller.Start()`: asks MES once a minute; never asks when `MesUrl` is blank.

## 5. Flow: the tab loads

`RefreshAsync()` (see the Glue SOP, section 5) calls `LoadHealthAsync()`:

| Order | Call on `IDispenserDataService` | Returns |
|---|---|---|
| 1 | `GetGlueCartridgesAsync()` | one `GlueCartridgeStatus` per gantry in the map |
| 2 | `GetNozzleHealthAsync()` | one `NozzleHealthRecord` per gantry **that has a value** |
| 3 | `GetGlueControlSettingsAsync()` | `GlueControlSettings` |
| 4 | `GetSavedHealthAsync()` | null while the PLC is live or without a database; else a `GlueHealthSnapshot` with the last saved values |

If step 4 returns a snapshot, it replaces 1 and 2, and the status line says the values are saved ones. An exception gives "Query failed: ...".

Then `BuildHealth()` creates the rows, fills the settings (not while editing), builds the colour keys and calls `UpdateHealthStatus()`.

## 6. The calculations

### Cartridge (`GlueCartridgeRow` constructor)

```
used      = produced x glue per product
          + long purges  x long purge dose
          + short purges x short purge dose
          + weighings    x glue per product
remaining = cartridge weight - used            (never below 0)
percent   = round(remaining, 2) / cartridge weight x 100
units     = floor(remaining / glue per product)
```

| Condition, checked in this order | Level | Text |
|---|---|---|
| no dosage, or cartridge weight or glue per product is 0 | Unknown | Set the glue dosage for this gantry |
| remaining is 0 | Critical | Glue empty - change the cartridge |
| percent <= `EmptyGluePercent` (5) | Critical | Change glue now |
| percent <= `LowGluePercent` (20) | Warning | Low glue - staging requested |
| otherwise | Normal | Normal |

### Pot life (`PotLifeRow`)

| Condition | Level (colour) | Text |
|---|---|---|
| no value | Unknown | No answer from MES |
| hours <= 0 | Critical | Expired |
| hours < `PotLifeWarningHours` (0.5) | Critical (red, on purpose) | Warning |
| otherwise | Normal | Normal |

### Nozzle (`NozzleHealthRow`)

| Condition | Level |
|---|---|
| hours <= `NozzleCriticalHours` (12) | Critical |
| hours < `NozzleWarningHours` (24) | Warning |
| otherwise | Normal |

The bar is hours left divided by the nozzle's full life, between 0 and 1.

## 7. Where each value comes from

| Value | First choice | Second choice | None |
|---|---|---|---|
| produced, purges, weighings | PLC counters (`Count(symbol)`) | - | **0** |
| glue SN, time of change | consumables store, written by PD-02 | - | blank |
| pot life | MES: `GluePotLifePoller.HoursLeft(gantry, sn)` | PLC `RemainingPotLifeHours` | null |
| nozzle hours left | MES: consumables store, written by PD-12 and `NozzleHealthGuard` | PLC `NozzleHoursLeft` | no row |
| nozzle full life | MES maintain time | `NozzleLifeHours` in the map | 168 |

> **Take care: a counter that is not mapped, or not reported yet, counts as 0.** With a dosage set and no PLC counters, the tab shows 100 % and "Normal". That is the situation today. It does not mean the cartridge is full.

**Pot life from MES.** `Poll()` calls `AskAsync(gantry, sn)` for each gantry with a glue SN: MES command `GET_GLUE_TIME_LEFT`. `TryParseHours(text, out hours)` finds the number before "H" and returns false if there is none. `HoursLeft` counts down from the last answer. It returns null when the answer is older than 10 minutes or belongs to another glue SN.

## 8. Flow: saving the values

`TwincatDispenserDataService.RecordChanges()` runs every 5 seconds when there is a database. It writes one `[GlueHealthData]` row with `AddHealthAsync(time, cartridge, nozzle)` for a gantry when

- one of its PLC values changed, and
- its last row is at least one minute old, and
- every mapped value has been reported (so no false 0 is saved).

A change that comes only from MES does not start a row.

## 9. Flow: the settings

Edit (Level 2 or higher) -> Save calls `SaveGlueControlAsync()`:

1. `GantryDosageRow.TryBuild(out dosage)` for each row returns true or false; the reason is in the row's `Error`. Cartridge weight and glue per product must be above 0, purge doses 0 or more, glue per product not more than the cartridge.
2. Limits: percentages 0 to 100, "change glue" below "low glue", hours above 0, nozzle critical below warning.
3. `SaveGlueControlSettingsAsync` writes `Settings\GlueSettings.json`. **Nothing goes to the PLC.**
4. The tab is rebuilt and the change is written to the access log.

## 10. Flow: the warnings (`GlueWarningMonitor`)

`CheckAsync()` every minute, on the UI thread, whatever page is open:

| Case | Pop-up | Also | How often |
|---|---|---|---|
| glue low | yes | MES `GLUE_WARNING_SAVE` | once per cartridge |
| glue at "change now" or empty | yes, critical | the same MES request, if not sent yet | once per cartridge |
| pot life ending | yes | the same MES request, if not sent yet | once per cartridge |
| pot life expired | yes, critical | **HIVE downtime `G99DSOO-01`** through `HiveService.ReportFault` | once per cartridge |
| nozzle warning | yes | - | every 4 hours |
| nozzle critical | yes, critical | - | every 2 hours |

- A new glue SN starts everything again, and `GLUE_WARNING_REMOVE` is sent for the old one.
- Warnings use the same `GlueCartridgeRow` as the tab, so the screen and the pop-up always agree.
- `ShowNext()` shows one window at a time. It writes `Process.GlueAlertLevel` (1 warning, 2 critical, 0 closed) and, on Mute, `Process.GlueBuzzerMute`.
- Only a Level 2 or 3 badge closes `GlueAlertWindow`.
- What was already shown is kept in memory only: after a restart it is shown again.

**Nozzle check before production.** `NozzleHealthGuard` runs when HIVE goes to Running. `CheckAsync()` returns true when production may go on. If not, it calls `ReportFault` with PD-12.

## 11. The other "health": machine run / idle / down time

`MachineHealthRecorder` follows the PLC's `E_MachineState` and writes `[HealthData]`:

| PLC state | Category |
|---|---|
| AutoRunning | RunTime |
| Alarm | DownTime |
| Idle, Pause, Homing, Manual, Stop | IdleTime |
| PLC not live | nothing |

`HealthStateHistory.GetStateChangesAsync(start, end)` reads it back for the Home page's State Changes chart. The shift status and OEE use it too. It starts only with a database, after the scheduler. It has nothing to do with this tab.

## 12. Export

`Export()` writes one CSV, `GlueHealth_...csv`, with a `Section` column that says which table each row belongs to (`HealthExportHeaders`, `HealthExportRows`).

## 13. Data and settings

**PLC names** (`Glue.Gantries.Front` and `.Rear`): `ProducedQty`, `LongPurgeCycles`, `ShortPurgeCycles`, `WeighingCycles` (DINT, reset by the PLC at a glue change), `RemainingPotLifeHours`, `NozzleHoursLeft` (REAL). **All blank today.** `NozzleLifeHours` is 168.

`Process.GlueAlertLevel` and `Process.GlueBuzzerMute`: **blank today**, so there is no buzzer or light.

**Table `[GlueHealthData]`**: RecordTime, Gantry, GlueSn, GlueChangedAt, ProducedQty, LongPurgeCycles, ShortPurgeCycles, WeighingCycles, RemainingPotLifeHours, ValveSn, NozzleId, NozzleHoursLeft, NozzleLifeHours. Created by `Master.DB.Scripts\GlueData.sql`, deleted after `RetentionDaysForGlueData` days.

**App.config**: `MesUrl` (blank = no pot life, no nozzle data, no staging), `RetentionDaysForGlueData` (100), `RetentionDaysForHealthData` (10, only for `[HealthData]`).

**File**: `C:\TEAL\Data\Settings\GlueSettings.json`, shared with the Glue tab's weighing settings.

## 14. How to change things

**Change a limit.** On the screen, with Level 2. The defaults for a new machine are in `GlueControlSettings` (`DispenserModels.cs`).

**Change the glue formula or a colour rule.** Only in `DataPageRows.cs`. The tab and the pop-ups both follow. The colour keys are in `BuildLegends()`; change them too.

**Add a new limit.**
1. a property in `GlueControlSettings`;
2. a bound field, `LoadGlueControlFields` and the check in `SaveGlueControlAsync`;
3. a box in the XAML;
4. use it in the row class, and in `GlueWarningMonitor` if it should warn.

**Add a new warning.** In `GlueWarningMonitor`: a flag in `CartridgeState` so it shows once, a condition in `CheckCartridgeAsync`, and `Enqueue(new Alert(title, message, detail, critical))`.

**Change how often it checks.** `CheckEvery`, `NozzleWarningEvery`, `NozzleCriticalEvery` in `GlueWarningMonitor`.

**Show "unknown" instead of 100 % when the counters are missing.** Make the counters in `GlueCartridgeStatus` nullable (`int?`), let `Count(symbol)` return null, and handle null in `GlueCartridgeRow`. Then follow the compiler to `HiveUnitDataBuilder`, `GlueDataRepository` and the Home page.

**Connect the PLC.** Fill the names in `C:\TEAL\Data\PlcSymbols.json` and restart. No code change.

## 15. Troubleshooting

| Problem | Look at |
|---|---|
| "Set the glue dosage for this gantry" | Dosages were never saved |
| Always 100 % | The counters are not mapped (section 7), or the PLC does not count |
| Percentage not reset after a glue change | The PLC must reset its counters; the HMI only gets the new SN |
| "No answer from MES" | `MesUrl` blank, no glue SN scanned (PD-02), or MES refused; see the error log |
| No nozzle row | No answer from MES yet (PD-12) and `NozzleHoursLeft` not mapped |
| Values are old and the status line says saved | The PLC is not live |
| Pop-up, but no buzzer | `Process.GlueAlertLevel` is blank |
| Pot life expired but the machine keeps running | HIVE is suspended in manual, or `Process.HmiStopRequest` is blank |

## 16. Known gaps on 2026-12-28

1. All PLC counters are blank, and `MesUrl` is blank: there is no real cartridge, pot life or nozzle value yet.
2. Missing counters count as 0 and look like a full cartridge (section 7).
3. `Process.*` is blank: the pop-ups work, but the PLC gives no buzzer or light and does not stop on an expired pot life, although the pop-up text says the machine halts.

---

# Part B - Every class and method

Taken from the source code. The service methods (`TwincatDispenserDataService`) are in Part B of [SOP_Glue.md](SOP_Glue.md). Text after the dash is the comment in the code.

#### File `Nova.ViewModels/Pages/Data/AudioDataViewModel.Health.cs`

**class `AudioDataViewModel`** - The Health tab - S2.4.4.4 Health & Early-warning: Nozzle Health (a bar per gantry, the nozzle table and its colour key), then Glue Control & Early Warning (a bar per gantry, pot life, the consumption table and its colour key), and below them the dosages and thresholds OSS sets. This tab shows the state and its thresholds. The warnings themselves - the low-glue and pot-life pop-ups, the buzzer and tower light, the staging request to MES - belong to the service that watches these values while the machine runs, not to a page that is only open when someone looks at it.

- property `ObservableCollection<GlueCartridgeRow> GlueCartridges`
- property `ObservableCollection<PotLifeRow> PotLife`
- property `ObservableCollection<NozzleHealthRow> Nozzles`
- property `bool HasCartridges`
- property `bool HasNozzles`
- property `ObservableCollection<HealthLegendRow> NozzleLegend`
- property `ObservableCollection<HealthLegendRow> GlueLegend`
- `private void BuildLegends()`
- property `ObservableCollection<GantryDosageRow> DosageRows`
- bindable property `bool HasGlueControl`
- bindable property `bool IsEditingGlueControl`
- bindable property `string LowGluePercent`
- bindable property `string EmptyGluePercent`
- bindable property `string PotLifeWarningHours`
- bindable property `string NozzleWarningHours`
- bindable property `string NozzleCriticalHours`
- bindable property `string GlueControlError`
- property `IRelayCommand EditGlueControlCommand` - Level 2 and up, once the settings have been read.
- `private bool CanEditGlueControl()`
- `private void EditGlueControl()`
- `private void CancelGlueControl()` *(button command `CancelGlueControlCommand`)*
  - Calls: `LoadGlueControlFields`
- `private async Task SaveGlueControlAsync()` *(button command `SaveGlueControlCommand`)*
  - Calls: `row.TryBuild`, `TryParsePercent`, `GantryDosageRow.TryParsePositive`, `BuildHealth`
- `private static bool TryParsePercent(string text, out double value)`
  - Calls: `GantryDosageRow.TryParseNonNegative`
- `private void LoadGlueControlFields()` - One dosage row per gantry in the settings, plus any gantry that has a cartridge but no dosage yet, so OSS can fill it in.
  - Calls: `DosageFor`, `GantryDosageRow.Format`
- `private GantryGlueDosage DosageFor(string gantry)`
- `private async Task LoadHealthAsync()`
  - Calls: `BuildHealth`
- `private void UpdateHealthStatus()` - The status line: when the values were read and how many are past a threshold. Re-counted on every rebuild, so saving new thresholds updates it too.
- `private void BuildHealth()`
  - Calls: `DosageFor`, `LoadGlueControlFields`, `BuildLegends`, `UpdateHealthStatus`
- `private static IReadOnlyList<string> HealthExportHeaders()` - One CSV for the whole tab: a Section column says which of the three tables a row came from, and the columns are the tables' own, in the spec's order.
- `private IReadOnlyList<IReadOnlyList<string>> HealthExportRows()`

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

#### File `Nova.Wpf.App/Services/Hive/GluePotLifePoller.cs`

**class `GluePotLifePoller`** - S2.4.4.4 section 2.2 (Pot Life Expiry Warning): once the HMI has started, MES is asked every minute, glue by glue, how long each open cartridge has left - `GET_GLUE_TIME_LEFT` with the gantry's glue SN as serial_Number (page 4). The answer `{"Result":true,"RetMsg":"胶水剩余有效时间47.12H"}` is 47.12 hours; `Result:false` ("NG,胶水未上线或已下线": the glue is not on line) leaves the pot life unknown. `HoursLeft` counts the last answer down by the time since it came, and gives nothing once no answer has come for `StaleAfter` or the gantry's glue SN changed: an old figure is never shown as if it were current. The Health tab, the glue warnings and the pot-life downtime read it through the dispenser service's cartridges. No MesUrl, no query.

- `public GluePotLifePoller(IMesClient mes, IConsumableStore consumables)`
- `public void Start()`
  - Calls: `Poll`
- `public void Dispose()`
  - Calls: `_timer?.Dispose`
- `public double? HoursLeft(string gantry, string glueSn)` - The gantry's remaining pot life in hours, counted down from MES's last answer for this glue SN; null when MES has not answered for it lately or said the glue is not on line.
- `private void Poll()`
  - Calls: `AskAsync`, `Problem`
- `private async Task AskAsync(string gantry, string glueSn)`
  - Calls: `Problem`, `TryParseHours`
- `public static bool TryParseHours(string message, out double hours)` - "胶水剩余有效时间47.12H" -> 47.12.
- `private void Problem(string key, string message)` - Logged once per gantry until it changes, so an MES outage does not fill the log every minute.

**class `Reading`**

- `public Reading(string glueSn, double? hours, DateTime at)`
- property `string GlueSn`
- property `double? Hours`
- property `DateTime At`

#### File `Nova.Wpf.App/Services/Hive/GlueWarningMonitor.cs`

**class `GlueWarningMonitor`** - Watches the glue and nozzles while the machine runs and raises the warnings of S2.4.4.4 Health & Early-warning. The Health tab only shows the state; this is what acts on it, whatever page is on screen. Low glue: pop-up, alternating buzzer, flashing green light; production continues.; Glue empty (or at the "change now" line): pop-up, continuous buzzer, flashing red light.; Pot life under the warning threshold: pop-up. Pot life expired: pop-up, the machine halts and HIVE goes to downtime.; The first of low glue or pot-life warning sends one staging request to MES (GLUE_WARNING_SAVE) per cartridge; a new cartridge clears it (GLUE_WARNING_REMOVE).; Nozzle health (PD-12): a warning prompts every 4 hours, critical every 2 hours.; Each pop-up can mute the buzzer; closing it needs a Level 2 or 3 badge.; The buzzer and lights are the PLC's: the alert level (0 none, 1 warning, 2 critical) and the mute go to the PLC variables named in App.config, when they are named.

- `public GlueWarningMonitor( IDispenserDataService dispenser, IBadgePrompt badges, IMesClient mes, Func<string> station, Func<string> project, Action<string> raiseDowntime, Action<int> alertLevelToPlc, Action<bool> muteToPlc)`
- `public void Start()` - Starts watching; does nothing when there is no glue data source.
  - Calls: `CheckAsync`, `_timer.Start`
- `public void Stop()`
  - Calls: `_timer.Stop`
- `public void Dispose()`
  - Calls: `Stop`
- `private async Task CheckAsync()`
  - Calls: `CheckCartridgeAsync`, `CheckNozzle`, `ShowNext`
- `private async Task CheckCartridgeAsync(GlueCartridgeStatus cartridge, GlueControlSettings settings)`
  - Calls: `StagingAsync`, `Enqueue`, `RequestStagingOnceAsync`
- `private void CheckNozzle(NozzleHealthRecord nozzle, GlueControlSettings settings)` - PD-12: a warning every 4 hours, critical every 2 hours, while the nozzle stays there.
  - Calls: `Enqueue`
- `private async Task RequestStagingOnceAsync(CartridgeState state, string gantry)`
  - Calls: `StagingAsync`
- `private async Task StagingAsync(string command, string gantry, string glueSn)` - serial_Number GLUE=sn$Machine=STATION_FRONT, empNo AUTO + project (S2.4.4.4).
  - Calls: `Safe`
- `private void Enqueue(Alert alert)`
  - Calls: `_pending.Enqueue`
- `private void ShowNext()` - One pop-up at a time; the PLC gets the highest level on screen.
  - Calls: `Push`
- `private static void Push<T>(Action<T> write, T value)`
- `private static string Safe(Func<string> value)`

**class `CartridgeState`**

**class `Alert`**

- `public Alert(string title, string message, string detail, bool critical)`
- property `string Title`
- property `string Message`
- property `string Detail`
- property `bool Critical`

#### File `Nova.Wpf.App/Views/Dialogs/GlueAlertWindow.xaml.cs`

**class `GlueAlertWindow`** - One glue or nozzle alert (S2.4.4.4). Production goes on while it is open; Mute silences the buzzer, and only a Level 2 or 3 badge closes it.

- `public GlueAlertWindow(string title, string message, string detail, bool critical, IBadgePrompt badges)`
- event `EventHandler Muted` - Raised when the operator mutes the buzzer.
- property `string ClosedBy` - Who closed the alert, for the machine log.
- `private void MuteButton_Click(object sender, RoutedEventArgs e)`
  - Raises: `Muted`
- `private void CloseButton_Click(object sender, RoutedEventArgs e)`
- `protected override void OnClosing(CancelEventArgs e)` - Only the Close button, with its badge, closes the alert.
  - Calls: `base.OnClosing`

#### File `Nova.Wpf.App/Services/Hive/NozzleHealthGuard.cs`

**class `NozzleHealthGuard`** - The health check before the first unit after a nozzle change (S3.3 PD-12, "MES check Nozzle / tunnel Health status data (Input of the first product)"). Every switch of HIVE to Running asks MES for the health of each nozzle changed since the last check (`PlannedDowntimeProcedures.CheckChangedNozzlesAsync`). A nozzle MES fails, or one with no health left, puts the machine back into Nozzle Change (PD-12) through `HiveService.ReportFault`, which also asks the PLC to stop feeding. With no MES configured the check is skipped and logged; an MES that does not answer leaves the check pending for the next switch to Running.

- `public NozzleHealthGuard(HiveService hive, PlannedDowntimeProcedures procedures)`
- `public void Start()`
- `public void Dispose()`
- `private void OnStateChanged(object sender, int state)`
  - Calls: `CheckAsync`
- `public async Task<bool> CheckAsync()` - One check; true when production may go on.

#### File `Nova.Wpf.App/Services/Logging/MachineHealthRecorder.cs`

**class `MachineHealthRecorder`** - Feeds [HealthData] - the run, down and idle time the shift status and OEE are worked out from - from the PLC's E_MachineState, pushed through the shared subscriptions. AUTO_RUNNING: RunTime.; ALARM: DownTime.; IDLE, PAUSE, HOMING, MANUAL, STOP: IdleTime.; PLC not live, an unknown value, or the HMI closed: nothing is counted.; Each change closes the segment before it, written as one row by `ShiftStatusHelper.SetHealthCategory`; the segment under way is counted into the totals as it goes, and split at a shift change by Master.Scheduler. Started after Master.Scheduler, which gives the helper its data access and shift; does nothing without a database or a shift.

- `public MachineHealthRecorder(PlcSubscriptions subscriptions, string symbol)`
- `public void Start()`
  - Calls: `Report`
- `public void Stop()` - Closes the segment under way, so the time up to now is kept, and waits for it to be written.
  - Calls: `Enqueue`
- `public void Dispose()`
  - Calls: `Stop`
- `private void OnValueChanged(object sender, string symbol)` - Runs on the ADS thread: no ADS calls, and nothing slow.
  - Calls: `Report`
- `private void OnLiveChanged(object sender, EventArgs e)`
  - Calls: `Report`
- `private void Report()`
  - Calls: `CategoryOf`, `Enqueue`
- `private void Enqueue(string category, DateTime at)` - Under `_sync`.
  - Calls: `Write`
- `private static void Write(string category, DateTime at)`
- `private static string CategoryOf(PlcMachineState state)`

#### File `Master.Repository/Repositories/HealthStateHistory.cs`

**class `HealthStateHistory`** - The Home page's State Changes chart from [HealthData]: the run / idle / down segments MachineHealthRecorder writes from the PLC's E_MachineState, read back as state changes (RunTime = 1 running, IdleTime = 2 idle, DownTime = 5 downtime). A time no segment covers (HMI closed, PLC not live) is state 0, which the chart shows as "No record". The segment under way is not in the table until it ends, so it comes from `openSegment` (ShiftStatusHelper.OpenHealthSegment), up to now - today's column would otherwise stop at the last state change.

- `public HealthStateHistory(IDataAccess dataAccess, Func<HealthData> openSegment)`
- `public Task<IReadOnlyList<HiveStateChangeRecord>> GetStateChangesAsync(DateTime start, DateTime end)`
  - Calls: `Read`
- `private IReadOnlyList<HiveStateChangeRecord> Read(DateTime start, DateTime end)`
  - Calls: `StateOf`
- `private static int StateOf(string category)` - ShiftStatusHelper's categories as the chart's HIVE states.

---

# Part C - Negative scenarios: questions and answers

Each scenario is a situation that can really happen on the line: the question, what the software does, and what to do. The answers come from reading the code; they were not tested on the machine. **GAP** means the software has no protection for this case today.

The PLC counters and MES are not connected yet, so most of these can only happen after that is done.

## C1. Real scenarios

**Scenario 1: A new cartridge is in, but the tab says "Glue empty - change the cartridge".**
- **What happens:** The PLC did not reset its counters at the glue change. The new cartridge is calculated with the old usage. The pop-up comes again too.
- **What to do:** Reset the counters in the PLC. The HMI cannot do it.

**Scenario 2: The cartridge is really empty and units come out without glue, but the tab shows 100 % "Normal".**
- **What happens:** The PLC counters are not connected or stay at 0. The HMI counts a missing value as 0 (**GAP**), so nothing seems to be used.
- **What to do:** Look at the produced quantity on the tab. If it stays 0 while the machine runs, check `Glue.Gantries` in `PlcSymbols.json`. Do not rely on this tab until the counters work.

**Scenario 3: In a hurry the operator changes the glue without using PD-02 Glue Change.**
- **What happens:** The HMI still has the old serial number. The pot life is that of the old glue, warnings already shown do not come again, and the units go to HIVE with the wrong `glue_sn`.
- **What to do:** Run PD-02 afterwards and scan the new cartridge. Units already sent keep the wrong number.

**Scenario 4: The line stops for a long break and the glue expires.**
- **What happens:** The pop-up opens and HIVE goes to downtime `G99DSOO-01`. The machine itself is not stopped, because `Process.HmiStopRequest` is not connected (**GAP**).
- **What to do:** Change the glue with PD-02 before starting. Do not only close the pop-up.

**Scenario 5: The glue expires while maintenance is working in manual.**
- **What happens:** The pop-up opens, but HIVE is off in manual and does not take the downtime. It is not raised again afterwards for this cartridge (**GAP**).
- **What to do:** Check the pot life on this tab after every manual work.

**Scenario 6: MES is down during the night shift.**
- **What happens:** The pot life counts down for 10 minutes, then shows "No answer from MES" (or the PLC's value, if connected). There is no warning and no stop while it is unknown.
- **What to do:** Write down when the glue was opened and watch the time by hand until MES is back.

**Scenario 7: The cartridge weight is typed as 300 instead of 30.**
- **What happens:** It is accepted (**GAP**). When the real 30 g are used up, the tab still shows about 90 %. No warning comes.
- **What to do:** Correct the dosage. After every change, check that the theoretical output (number of units per cartridge) is believable.

**Scenario 8: The low-glue pop-up came, but the warehouse never brought a new cartridge.**
- **What happens:** The request to MES failed or MES is not connected. It is only logged and not sent again for this cartridge. The pop-up says "requested" in every case.
- **What to do:** Call the warehouse. Look for `GLUE_WARNING_SAVE` in the log.

**Scenario 9: A pop-up stays open over the shift change because nobody has a Level 2 badge.**
- **What happens:** Later alerts wait behind it, for example "pot life expired" behind "low glue". The HIVE downtime for the expired glue still comes at once.
- **What to do:** Close pop-ups quickly. Have a Level 2 badge holder on every shift.

**Scenario 10: The nozzle is critical for two days and everybody closes the pop-up.**
- **What happens:** It comes back every 2 hours, but the machine never stops for it.
- **What to do:** Plan PD-12 Nozzle Change. If the machine must stop, this has to be added.

**Scenario 11: The PLC is off and the tab still shows values. Are they live?**
- **What happens:** No. They are the last saved values; the status line says "The PLC is not connected: showing the values saved at ...".
- **What to do:** Always read the status line first.

**Scenario 12: After an HMI restart the same warnings come again.**
- **What happens:** The HMI keeps in memory only what it has already shown. The staging request can also go to MES a second time.
- **What to do:** Close them, and tell the warehouse that the second request is for the same cartridge.

## C2. More questions: what if...?

### C2.1 What the operator types (dosages and limits)

| Input | Accepted | Otherwise |
|---|---|---|
| Cartridge weight, glue per product | a number above 0 | the row turns red, "Correct the dosages marked in red." |
| Long and short purge dose | a number, 0 or more | the same |
| Glue per product | not more than the cartridge weight | "Glue per product is more than the cartridge holds." |
| Low and change-glue thresholds | 0 to 100 %, change-glue below low | message, nothing is saved |
| Pot life warning, nozzle limits | hours above 0, nozzle critical below warning | message, nothing is saved |

**What if a very large number is typed?**
**GAP: weights and hours have no upper limit.** A cartridge weight of 30000 instead of 30 is accepted; the tab then stays near 100 % and no low-glue warning comes. Check the values after saving.

**What if a purge dose is more than the cartridge?**
**GAP: accepted.** One purge then shows the cartridge as empty.

**What if a comma is typed instead of a dot?**
The box does not take a comma, letters or a minus sign (`NumericInput`). Only digits and one dot can be typed.

**What if saving fails?**
"Could not save: ..." with the reason. The old settings stay active. The PLC is not involved.

### C2.2 Cartridge figures

**What if more glue is used than the cartridge holds?**
Remaining is set to 0, never negative: "Glue empty - change the cartridge". **The machine does not stop for this**; the pop-up says it keeps running.

**What if the PLC counters are missing?**
**GAP: they count as 0, so the tab shows 100 % "Normal".** See Part A, section 7.

**What if the PLC sends a negative counter?**
**GAP: not checked.** The remaining glue can then be more than 100 %.

**What if the PLC does not reset its counters after a glue change?**
The new cartridge immediately shows the old usage, perhaps as empty, and the pop-up comes again because the serial number is new. The reset must be done in the PLC.

**What if the glue is changed without PD-02?**
The HMI does not know the new serial number. Warnings already shown do not come again, and the pot life is still that of the old glue.

**What if no glue serial number is recorded?**
The percentage still works. There is no pot life from MES and no staging request. The pop-up says "(no glue SN)".

**What if the glue jumps from normal to empty?**
Only the critical pop-up comes; the low-glue one is skipped.

### C2.3 Pot life and nozzle

**What if MES does not answer?**
The last value counts down for 10 minutes, then the PLC value is used if it is mapped, else "No answer from MES". **There is no warning and no stop while the pot life is unknown.**

**What if MES answers without a number?**
The pot life is unknown at once, and the answer is logged.

**What if the pot life runs out?**
Critical pop-up and HIVE downtime `G99DSOO-01`. **The machine itself does not stop** while `Process.HmiStopRequest` is blank. During manual operation HIVE does not take the downtime, and it is **not raised again** afterwards for this cartridge.

**What if the nozzle has negative hours left?**
Critical; the bar is at 0. The pop-up comes every 2 hours. The machine keeps running.

**What if nobody closes the pop-up?**
It stays open and the next alerts wait behind it. The checks go on. Only a Level 2 or 3 badge closes it.

**What if the staging request to MES fails?**
It is logged and **not sent again** for that cartridge. Ask for the glue by hand.

**What if the HMI restarts?**
What was already shown is forgotten: the pop-ups come again, and the staging request is sent again.

### C2.4 PLC and database

**What if the PLC is not connected?**
With a database, the last saved values are shown and marked as saved. Without one the counters count as 0. The pop-up check does **not** use the saved values, so no low-glue warning comes from them.

**What if the database is down?**
The tab works. Health rows are not saved; the next try is one minute later. Values in between are not kept.

**What if a serial number is longer than 100 characters?**
**GAP: it is cut to 100 characters in the database without a message** (`AddGlueHealthData` limits the parameter). The saved serial number is then wrong; the live one on screen is complete.

**What if one of the checks fails with an error?**
It is logged as "The glue check failed" and tried again a minute later.
