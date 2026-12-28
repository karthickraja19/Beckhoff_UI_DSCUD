# TwinCAT integration - Odyssey Master (Beckhoff) HMI

How the WPF HMI talks to the D-SCUD TwinCAT project, where every PLC variable name
lives, and what the PLC still has to provide.

Basis: `TwincatStandardDSCUD-master\BeckhoffSTD\BeckhoffTwincatSDBlocks`, read on
10 Nov 2026. Nothing here was run against a PLC: it is from reading both code bases.

## 1. Who does what

The PLC owns the machine: sequences, motion, interlocks, alarms, modes. The HMI is
presentation, recipes and persistence. The HMI never decides whether something may
move; it asks, and shows what the PLC reports.

Three ways of talking, all over one ADS connection (`Data\CardsConfiguration.json`):

| Pattern | Used for | How |
|---|---|---|
| Pulse | Start, Pause, Stop, Reset | BOOL set TRUE, then FALSE after `Commands.PulseMilliseconds`. The PLC acts on the rising edge. |
| Level | Manual mode, bypasses, maintenance stations | BOOL the HMI holds, read back after writing. |
| Set and wait | Storing the calibration teach tables | HMI sets `GVL_CalTeach.bSave`; the PLC clears it and answers with `bSaveDone` or `bSaveError`. |

Status comes back as ADS notifications (`PlcSubscriptions`), never by polling. The one
exception is the digital I/O image, read every 200 ms only while a screen shows it.

## 2. The one place for PLC names

**`Nova.Wpf.App\Data\PlcSymbols.json`** holds every TwinCAT variable name the HMI uses.
Rename or implement a PLC variable and only this file changes.

- An entry left `""` means "the PLC has no variable for this yet". The function it
  belongs to shows itself as not available, with the reason. Nothing is faked.
- At startup, once the PLC is live, `PlcSymbolCheck` looks every name up and lists the
  ones the PLC does not have (a warning dialog and the Error log).
- The file is read by `Services\Twincat\Mapping\PlcSymbolMap.cs`; `App.xaml.cs` hands
  each service only the section it needs. View models never see a PLC name.

| Section | Direction | What it drives | Service |
|---|---|---|---|
| `Commands` | HMI to PLC | Start / Pause / Stop / Reset, manual mode, home command, HMI heartbeat | `TwincatMachineOrchestrator`, `TwincatHomingService`, `TwincatHmiHeartbeat` |
| `Status` | PLC to HMI | Machine state, homing done, unit entered, unit done | orchestrator, `Nova.Hive`, `PlcUnitDoneWatcher` |
| `RunMode` | both | Config > Device Settings mode | `TwincatMachineModeLink` |
| `Bypass` | both | Bypass switches, maintenance stations | `TwincatMachineModeLink` |
| `Alarms` | PLC to HMI | Alarm list | `Nova.Alarm\PlcAlarmReader` |
| `Sequences` | PLC to HMI | HIVE machine state by sequence (DFM v5.6 pp.12-13). PLC TODO: confirm modules 11 / 12 and `Maintenance_Station_1` / `_2` are gantry 1 / 2; give the L/UL modules' numbers and a manual-workaround BOOL | `HiveSequenceTracker`, `PlcSequenceFlags` (BOOL) |
| `SequenceLog` | PLC to HMI | Running Log | `PlcSequenceLog` (`ST_SeqLog`) |
| `CustomLog` | PLC to HMI | One CSV row per struct the PLC logs (production, calibration, ...) | `PlcCustomLogBridge` (`FB_CustomLog`) |
| `Recipe` | HMI to PLC | Gantry and CNC positions | `TwincatRecipeService` |
| `Calibration` | both | Config > Calibration: teach tables and the nine point | One class per tab in `Nova.Wpf.App\Calibrations\` (`NinePointCalibration`, `CameraNeedleCalibration`, `NeedleModuleCalibration`, `StaticDynamicCalibration`; `FiveAxisCalibrationTab` reads nothing here) |
| `Cnc` | both | Setting > CNC: the CNC channel interface (`GVL_Channel_Interface.CNCData.CNC_Ch[n]`) and each axis's own block (`MAIN.cnccall`, FB_CncSD): enable, jog, move, teach, positions; the 5 axis calibration's moves | `TwincatCncChannelService`, `TwincatCncAxisAdapter`, `TwincatFiveAxisMotion`, `TwincatRecipeService` |
| `Io` | both | I/O Diagnostics, sensor dashboard | `TwincatDeviceIOService` |
| `Process` | HMI to PLC | Glue alert level, buzzer mute, picture-check stop | `GlueWarningMonitor`, `PictureQuantityCheck` |
| `Devices` | - | PLC type names of the device status structs | `HmiDisplays` |
| `UnitRecord` | PLC to HMI | One [ProductionData] row per finished unit, and its HIVE machine_data payload | `PlcUnitDoneWatcher`, `ProductionRecorder`, `HiveUnitDataBuilder` |
| `Coordinates` | PLC to HMI | Data > Axis, recorded per finished unit | `PlcUnitDoneWatcher`, `RecordedCoordinateDataSource` |
| `Glue` | both | Data > Glue and Health, Home glue panel, glue warnings | `TwincatDispenserDataService` |
| `ThirdPartyDevices` | both | Manual > Dispenser, Weighing, Vibration | `TwincatPlcDeviceService` |
| `Parameters` | PLC to HMI | Home > Parameter Dashboard | `TwincatParameterValueSource` |
| `SensorDisable` | HMI to PLC | Home > Sensor Dashboard disable switch | `TwincatSensorService` |

Not in that file, because the prebuilt Beckhoff library owns them:

- `Data\CardsConfiguration.json`: AMS Net Id, port, and the mapping block of each
  device kind (`MAIN.servocall`, `MAIN.cylindercall`, ...).
- Member names inside those blocks (`hmicmd.home`, `servoItf[n].HMI_CMD`, ...) are
  compiled into `References\Beckhoff\Teal.Library.*.dll`.

## 3. What changed in the HMI against this PLC

| Area | Before | Now |
|---|---|---|
| Start / Pause / Reset | `MAIN.modecall.bStartPb` etc. MAIN overwrites those inputs every cycle, so the writes were lost. | `MAIN.bStartPb`, `MAIN.bPausePb`, `MAIN.bResetPb` |
| Stop | Pulsed the Pause bit | `MAIN.bStopPb` |
| Homing done | Not mapped | `MAIN.modecall.fbMode.bHomed` |
| Sequence log | Struct did not match; no symbols | `ST_SeqLog`, `MAIN.seqlog.aLog[1..10]` |
| Digital I/O | Library names (`GVL.Inputs`), which this PLC does not declare | Through the library card: `GVL_Inputs.Inputs` / `GVL_Outputs.Outputs` named in `CardsConfiguration.json` (`InputArray`, `OutputArray`, `IOFirstIndex` 1, 225 / 188 points) |
| Device Settings | Saved in HMI memory only | Written to `MAIN.runmode.eRequest`, door bypass and `BypassVariables.Maintenance_Station_n`, read back; the tab follows the PLC |
| Calibration | `MAIN.calibcall` command/status structs that do not exist; then the 9 point programs `NinePointCalibration_StationN` | The teach tables `GVL_CalTeach`, written from `Data\Calibration\*.csv`; the 9 point runs through `GVL_NinePoint` (`NinePoint`); no calibration manager |
| CNC tab | Axes unmapped; `ST_CncRecipe` that does not exist; then `CNCData.Ch[n]`, which the PLC does not declare | Setting > CNC: the `UiToPlc` members of `GVL_Channel_Interface.CNCData.CNC_Ch[n]`, one axis through its `FB_CncSD` in `MAIN.cnccall`, the whole `PlcToUi` as one notification; positions into `MAIN.recipe.Recipe[4/5]` (section 4b) |
| HIVE unit counting | Never called | `PlcUnitDoneWatcher` on `Status.UnitDoneCount` (blank until the PLC has it) |
| HIVE unit data (machine_data) | Not sent | One payload per finished unit: `HiveUnitDataBuilder` reads `Status.UnitDoneSerial`, `UnitRecord` and every `Parameters` entry while the PLC holds them; `HiveService.SendUnit` posts it (multipart, 2 s x 3; no 200/201 = downtime `X03IPOO-01`) |
| Production history | Nothing wrote [ProductionData] | One row per finished unit from `UnitRecord`, on `Status.UnitDoneCount` |
| Data > Axis | Sample coordinates only | Recorded per finished unit from `Coordinates` |
| Data > Glue / Health, glue warnings | Sample glue data only | `TwincatDispenserDataService`: weighings recorded on `Glue.Weighing.Count`, live cartridge and nozzle counters, regressions, weighing settings written to the PLC |
| Sample data | `SampleData=true` showed generated alarms, units, glue and coordinates | Removed. Every page shows what the machine recorded or says it has nothing |
| No database | CSV fallback that threw on every call | No repositories; the pages say there is no history |
| Retention | Keys read by nothing | Master.Scheduler (Quartz, as in V3): every CSV under `LogFilePath` past `RetentionDaysForCSV` every 2 min, the database rows past `RetentionDaysFor*` and the OEE rows before today at 23:30 |
| Shift status / OEE | Not calculated | Master.Scheduler's `ShiftStatusRefresherJob` every `StatusRefreshSeconds`: shift row, OEE, shift change (final status and `ProductionData.csv`) |
| Removed | Config > Calibration Camera/Robot sub-tabs, Manual > Dispenser tab (placeholders with no PLC side); Setting > Calibration with its routine pages, parameters and run history | - |

### Calibration (Config > Calibration)

The section is `Views\Pages\Calibration\CalibrationView.xaml` on `CalibrationViewModel`: a
manual-mode switch and one tab per calibration. Each calibration is one class of its own, with
its view beside it, in `Nova.Wpf.App\Calibrations\<name>\`: `NinePointCalibration`,
`FiveAxisCalibrationTab`, `CameraNeedleCalibration`, `NeedleModuleCalibration`,
`StaticDynamicCalibration`. Everything a tab does - reading and saving its file, each button
(`EditButton` -> `EditButtonPressed`, ...), writing its teach table and following its PLC status -
is written out in that one file; no two calibrations share code, by decision, so that the file can
be read on its own by someone who does not write code. Needle Module and Camera Needle have Edit /
Cancel / Save, a station's **Taught** flag and the PLC manager's Start / Abort / Reset; 9-Point
(run through `GVL_NinePoint`) and 5-Axis (run by the HMI) are described below.

| Tab | File in `Data\Calibration` | Columns | PLC teach table (`Calibration.Teach`) | E_Calibration |
|---|---|---|---|---|
| 9-Point | `NinePoint.csv` | one row per station: start X, start Y, X channel, Y channel, FOV Z (the PLC makes the other 8 points from the grid step) | `GVL_CalTeach.aNinePoint[station]` : `ST_TeachNinePoint` (`rX, rY, XchannelNo, YchannelNo, rFovZ`, 28 bytes, no `bTaught`) | not used (run through `GVL_NinePoint`, see below) |
| 5-Axis | `FiveAxisTranslation.csv`, `FiveAxisRotation.csv` | stations 1 and 2: translation point1 .. point11 (X, Y, Z), rotation point12 .. point36 (A, C, X, Y, Z) | not written to the PLC (HMI-owned) | - |
| Camera Needle | `CameraNeedle.csv` | per station, points 1..9: glue X / Y and vision X / Y | `GVL_CalTeach.aCameraNeedle[station].aGlue[n]` / `.aVision[n]` : `ST_TeachXY` | 4 |
| Needle Module | `NeedleModule.csv` | one row per station: X, Y, Z | `GVL_CalTeach.aNeedleModule[station]` : `ST_TeachNeedleModule` | 3 |

- The files are the HMI's. **Save** writes the file, then one whole station record per ADS
  write into the teach table (the `ST_Teach...` types are `pack_mode 1`: `bTaught`, then
  LREALs, no padding), then sets `GVL_CalTeach.bSave` and waits for `bSaveDone` or
  `bSaveError` - `FB_CalTeachStore` writes the PLC's persistent data.
- Before writing, the size of a record is compared with what the PLC declares; a mismatch
  writes nothing and says which type differs. A cell that is not a number is named and
  nothing is saved; every station is checked before any is written.
- The teach tables are written only on Save. They are persistent in the PLC, so they are
  not sent again when the PLC comes back - and a table already in the PLC is not replaced
  by the file's values until someone saves.
- **5 axis is not run by the PLC at all.** The HMI runs it itself (`Master.Sequences\FiveAxisCalibration`,
  with its own Start / Stop, no pause; SOP "Kinematic calibration SOP", the 36 image version). It is independent of every other
  calibration: it does not read the PLC's teach tables (`GVL_CalTeach` has no
  `aFiveAxis`; `Calibration.Teach.FiveAxis` is blank), and Camera Needle / Needle Module no longer look at it. The 5 axis
  tables (translation point1..11 with X / Y / Z, rotation point12..36, stations 1 to 4: 1 and 3 move channel 1, 2 and 4 channel 2) are HMI-only files (`FiveAxisTranslation.csv`,
  `FiveAxisRotation.csv`) and are not written to the PLC. A0 = 0 and C0 = 0 unless `FiveAxisSettings.json` sets
  them (TO CONFIRM: older notes say A0 = the mean A of the rotation table and C0 = its first row's C). Z0 is point5's Z of the translation table; point10 and point11 are Z0 + 1 mm and Z0 - 1 mm (the SOP's new Z images), and Start refuses otherwise.
  - **Moves** (`TwincatFiveAxisMotion`): every pose is the five axes enabled one by one (their FB_CncSD blocks, section 4b), the station's channel put in Auto mode, then
    five single-axis absolute moves one after the other, X, Y, Z, B, C (`ICncChannelService.MoveAxisToAsync`: the axis's
    FB_CncSD block with `AxisVelocity` / `AxisAcceleration` / `AxisDeceleration`, section 4b), each waited on until the axis
    rests at its target and checked within `InPositionTolerance` (0 = 0.05) on the ACS position. Refused unless
    the PLC reports the machine in MANUAL (switch manual mode on in the Calibration section). Stop cancels the run, sends
    `bSTOP` to the moving axis, releases every jog and pulses `bCycleStop` and `bReset`; the E-stop is the hard stop. Until 2026-12-05 the calibration had its own MDI / Auto move, then a `G90 G01` block through
    `MoveInAutoAsync` - both replaced.
    **To confirm**: the channel's axis names. `DSCUD3_1.tsproj` names them X, Y, Z, B, C, X2, Z2, but the older
    `D:\TwincatStandardDSCUD-master\BeckhoffSTD\CNC\Seq_NC_Program.nc` writes `Y1=`, `B1=`, `C1=` (and `X100 Y100 B90` in its test lines).
  - **Vision** (`FiveAxisVision`, own TCP connection to `VisionIp:VisionPort`, 127.0.0.1:8000): images 1-11
    `Calib_9P_5X,X,Y,<1..11>,2` (positions 10 and 11 are new: TO CONFIRM with the vision supplier), images 12-36 and the validation `Calib_Rotate_5X,X,Y,A,<1..25>,3` (X / Y / A = the axes' actual
    position). The parser takes the answer as `<header>,X,Y,OK|NG,<position>,u1,v1,u2,v2,...` (49 pairs); the file's header comment
    gives another layout (`<header>,<position>,OK|NG`, 49 u then 49 v). TO CONFIRM with the vision supplier which one is real.
    No command terminator: `VisionTerminator` in the settings is empty.
  - **Settings** `Data\Calibration\FiveAxisSettings.json` (copied to the data folder only if missing - copy it by hand to a machine that has
    the old folder): `PlateSpacingMm`, `ImageWidth` and `ImageHeight` have no source: they are edited on the 5-Axis tab (Setup row) and Start refuses while they are 0. Motion settings: `AxisVelocity` (required, above 0), `AxisAcceleration` / `AxisDeceleration` / `AxisJerk` (0 = the axis's default), `SettleMs`, `MoveTimeoutMs`, `InPositionTolerance` and the axis names `AxisX`..`AxisC` (HMI names, or the G-code names B / C).
  - **Result** `Data\Calibration\FiveAxisResult_Station{n}.json`: K, D, M_hand_eye, Y_C0, rx, ry, X_A, Z_A, Lx, Lz, E per validation image,
    E max / average and warnings. The SOP gives no limit for E. Nothing is written to the PLC or to the CNC kinematics.
- **9 point.** Its tab (`Calibrations\NinePoint\NinePointCalibration` and `NinePointView.xaml`, symbol map
  `Calibration.NinePoint`) drives the PLC's `PROGRAM NinePoint` (called from `MAIN`) through `GVL_NinePoint`.
  NinePoint takes the station's `GVL_CalTeach.aNinePoint[station]` (`rX, rY, rZ`), makes the nine points with its own path
  (`x` / `y`, 5 mm), moves X, Y, then Z to each, triggers the vision and goes on when the answer contains '1'.
  Added to NinePoint for the HMI (2026-12-21, nothing else in the sequence changed):
  - step 100: the rising edge of `bStart` sends it once more through step 0 (so it takes the `nStation` just written), sets
    `stStatus.bBusy`, clears `bDone` / `bFailed`; a Start while the station's module is not in AUTO_RUNNING with the run mode
    CALIBRATION sets `bFailed` and `sFailReason`;
  - step 1001: `bDone`, `nPointsOk` 9, back to step 0 for the next Start;
  - `bStop` (while busy): `FUN_AuxCncSDStop` on X, Y and Z, back to step 0, `bFailed` "Stopped by the operator";
  - `bReset` (not busy): clears the result;
  - while busy: `nStepNo`, `nCurrentPoint` (`loop + 1`), `nPointsOk` (`loop`), `sState` (running / held).
  The HMI writes `nStation`, pulses `bStart` / `bStop` / `bReset` (200 ms), waits up to 1.5 s after Start for `bBusy` or
  `bFailed` (no answer is an error, never taken as a start), and follows `stStatus` (`ST_NinePointStatus`, 102 bytes): the
  PLC's state text (point, step, "n / 9 points Vision OK") and, in red, `sFailReason`. There is no picture of the nine points
  (removed by decision, 2026-12-22). The station data is `NinePoint.csv` only (`Station,X,Y,Z`, comma or tab separated), written on
  Save as the 24-byte `ST_TeachNinePoint` (pack_mode 1).
  PLC TODO: in NinePoint's `calibrationCheck` the `ELSIF` has no condition (it should be `ELSE`); a vision answer without '1'
  waits for ever; a Stop during step 700 leaves the vision trigger open; `NinePoint_Calibration.TcPOU` is gone from the
  folder but still in the `.plcproj`.
- **There is no calibration manager.** `GVL_Calibration` / `FB_CalibrationManager` are not in the PLC and the HMI no longer
  uses them: the Camera Needle and Needle Module tabs only Edit / Save their teach tables (no Start / Abort / Reset).
- A new calibration: its `ST_Teach...` type and array in `GVL_CalTeach` and its entry in
  `E_Calibration` (PLC); a new folder in `Nova.Wpf.App\Calibrations\` with its class (copy the
  nearest one, e.g. `NeedleModuleCalibration`, and change its record layout), its view, its file,
  its `Calibration.Teach` entry, a DataTemplate in `CalibrationView.xaml` and a line in
  `App.CalibrationTabs` (HMI).

### Static & Dynamic (Config > Calibration)

The tab after the four tables (`Calibrations\StaticDynamic\StaticDynamicCalibration` and `StaticDynamicView.xaml`,
design from the BAA_SQT reference) is the CCD verification the PLC's `Static_Seq` / `Dynamic_Seq`
run (`Calibration\StaticDynamic` in the TwinCAT project, interface `GVL_StaticDynamic`, symbol map
`Calibration.StaticDynamic`).

- The PLC owns everything: the camera's working position (a row of its recipe), the axis
  moves, the vision command and its answer. The HMI writes `nMode` (1 static, 2 dynamic,
  0 none), `nCcd` (1 / 2 = `Cameras`) and `nIteration`, and pulses `bStart` / `bEnd` / `bStop`
  (200 ms, rising edges: End finishes after the running vision command, Stop aborts).
- It shows `bBusy`, `bDone`, `bError`, `nStep`, `nCount`, `sStatus` (CURRENT STATUS) and the last
  `rVisionX/Y/Z`, followed with ADS notifications only while the tab is on screen. The
  reference design's Start / End X / Y inputs and its CCD 3 are not there: the PLC takes no
  coordinates, and serves two cameras.
- **`nMode` is not a UI preference.** `Dispensing_Stn_A_Auto` reads it for every unit and, while it
  is not 0, skips dispensing and the CNC cycle (the station requests `aRequest[n]` instead). So the
  tab always shows the PLC's mode, asks before leaving Off, and has an Off choice that gives the
  machine back to production. Mode, camera and iteration are written as soon as they change
  (locked during a run), as the main sequence uses them without an HMI Start.
- A run needs the machine in AUTO (`AUTO_RUNNING` of the station's module): the tab says so, and
  the PLC answers "Machine must be in AUTO (press START)". That is the opposite of the tables'
  Manual-mode switch.
- "Command Not Received" (vision answered another command) raises a MODULE alarm; after RESET
  and START the PLC sends the command again.
- One row per vision command goes to `MAIN.sdlog` (`ST_SDLog`), written by the HMI to
  `C:\TEAL_Log_Data\StaticDynamic\...csv` (`StaticDynamicLogModel`, `CustomLogs.StaticDynamic`,
  `StaticDynamicTarget` in NLog.config).
- PLC placeholders still to fill in: the vision commands and expected answers
  (`TODO_STATIC_CMD_CCD1`, ...), the recipe rows (`aRow`, `aHomeRow`, `aUnloadRow`) and the
  vision answer's field layout (`FB_SDWork` `IDX_*`).

### Calibration flow

1. Config > Calibration, the calibration's tab. **Edit**, pick the station, enter its
   positions, tick **Taught**, **Save**. The message says whether the PLC took and stored them.
2. Tick **Manual mode** (or run the machine in auto, for a calibration that runs there).
3. Pick the station and press **Start**. The status line under the table is the PLC's own
   text: the step it is in, or why it did not start.

## 4. What the PLC still has to provide

Each is marked `PLC TODO` beside its entry in `PlcSymbols.json`.

| # | Missing in the PLC | Effect in the HMI today | Map entry to fill |
|---|---|---|---|
| 1 | Home command bit. `MAIN.modecall.bMachineInHome` is never set, so `bHomed` never becomes TRUE. | Homing button disabled; homing-done never shown. | `Commands.HomingStart` |
| 2 | Module sequences are not called from `MAIN` (only the two calibration programs are). | Auto run does nothing. | - |
| 3 | `GVL_Module.MAX_MODULES` is 10 but modules are numbered up to 15 (dispensing stations 11/12, backflow 13-15): out of range in `aModule` and `aLog`. | Those modules have no state and no sequence log. | add to `SequenceLog.Entries` |
| 4 | `FB_CylinderMapping.NUM_CYLINDERS` is 3; `E_Cylinders` lists 25. | Cylinders above 3 are outside the array. | - |
| 5 | Unit-entered signal (BOOL pulse or counter; the dry run needs the counter). `Scanning_Dry.i` is mapped now, but it only counts in the dry run sequence. PLC TODO: one counter that the auto sequence raises too - with `Scanning_Dry.i` mapped, HIVE goes to Idle after 90 s in production because no unit is ever reported. | HIVE Running/Idle follows the PLC mode and a 90 s rule; the 24-hour dry run (remote qualification) cannot be enabled. In the dry run it must also come for each cycle without product, one per row of the DryRun custom log (`CustomLog.Logs.DryRun`, each row = a finished unit). The row's `Barcode` must end with a colon and the counter's value when that unit entered (`Trai1 : 7`), as it does today; the order does not matter. The dry run does not need row 6. PLC TODO for that log: write exactly one row per unit that entered; `Result` must be OK or PASS for a good unit; and its struct must equal `DryRunLogModel` (`S_NO`, `Machine_Name` STRING(20), `Barcode`, `Station`, `CycleTime`, `Result`), as a row of another size is dropped and the unit is then missing from the log. | `Status.UnitEntered` |
| 6 | Finished-unit counter (DINT/UDINT) and serial number. | HIVE debug-unit limits and audit rounds do not count; no unit data (machine_data) is sent to HIVE. | `Status.UnitDoneCount`, `Status.UnitDoneSerial` |
| 7 | Dynamic test run mode in `E_RunMode`. | "Dynamic Test Mode" chip is locked. | `RunMode.Values.Dynamic` |
| 8 | Bypass variables for scanner, buzzer, SFC/PDCA, vision. `FB_TowerLampMapping` passes `bMuteBuzzer := FALSE`. | Those switches are locked. | `Bypass.Devices.*` |
| 9 | Glue alert level, buzzer mute, dispensing stop after a short picture count, and a stop request while the HMI itself has put HIVE into downtime (`HmiStopRequest`: PLC finishes the unit in process and stops). | Glue warnings and the picture check write nothing to the PLC; a hash key error or an unconfirmed HIVE upload changes the HIVE state only, the machine keeps running. | `Process.*` |
| 9a | Whether the last glue weighing was done by hand. | PD-17 cannot follow PD-10 (DFM slide 31). | `Glue.Weighing.IsManual` |
| 10 | Process values for the parameter dashboard, held per unit and named as HIVE's machine_data keys (`front_nozzle_temperature`, `front_valve_unit_count`, ...). | No live values beside the spec limits; HIVE unit data goes out without the process parameters. | `Parameters` |
| 11 | An ARRAY OF BOOL that disables the sensors, one element per `ESensor` member in the enum's order (`SensorDisable.Array`, lower bound in `FirstIndex`). The HMI writes TRUE to disable, FALSE to enable; only non-critical sensors are disabled. | Sensors cannot be disabled from the dashboard. | `SensorDisable` |
| 13 | Dispenser interface (purge, valve on/off, weighing). Valve on/off in `Dispensing_Stn_A_Auto` is a comment. | No dispenser screen. | new section |
| 14 | Station 2 sequence (`Dispensing_Stn_B_Auto` is empty) and its recipe table. | Channel 2 positions go to `Recipe[5]`, which nothing reads. | `Cnc.Channels.2.RecipeGantry` |
| 14a | Recipe tables for the Pre-Inspection / Post-Inspection positions: the sequences must read `Recipe[6]` (Pre) and `Recipe[7]` (Post), one table each for both channels. | The HMI writes both tables and nothing reads them. | `Cnc.PreInspectionRecipeGantry`, `Cnc.PostInspectionRecipeGantry` |
| 15 | The finished unit's result, cycle time, tossing, station, failure code and fixture id, held until the next unit. | No production rows: Home I/O summary, Data I/O / Tossing / Yield empty. No HIVE unit data without the result and the cycle time. | `UnitRecord` |
| 16 | Measured coordinates of the finished unit (S2.4.4.6): per point and axis, the axis's actual position there as a REAL/LREAL, held with the unit record. The set value and limits are the map entry's `Nominal` / `Lsl` / `Usl`. | Data > Axis empty (no coordinate table, analysis table or trend chart). | `Coordinates.Points` |
| 17 | Glue weighing (counter, station, path, speed, weight, nominal, limits), glue counters per gantry, pot life and nozzle hours, regressions, weighing settings. | Data > Glue / Health and Home's glue panel say not connected; no glue warnings. | `Glue` |
| 18 | NG divert: a BOOL the HMI pulses, with the unit's serial number written first, when HIVE failed a unit or did not confirm it (S12). The PLC sends that unit to the NG conveyor; whether it holds the unit for the answer is the PLC's decision. | The unit is only logged; it goes on to the next station. | `Process.UnitUploadNg`, `Process.UnitUploadNgSerial` |
| 19 | NG warning buzzer: a BOOL pulsed at an NG below the 3 / 5 limits (T6). | The NG pop-up shows without the buzzer. The stop at 3 consecutive / 5 total uses `HmiStopRequest` (row 9). | `Process.NgWarningBuzzer` |
| 20 | Early warning (S17): tower light red, and the buzzer 2 s on / 1 s off timed by the PLC, each held TRUE by the HMI while a warning pop-up is open (the buzzer goes FALSE on Mute). | The pop-up shows without light or buzzer. | `Process.EarlyWarningLamp`, `Process.EarlyWarningBuzzer` |
| 21 | The vision software's glue path AOI state code of each dispensing pose, a DINT of seven digits held with the unit (S16). | No `poseN_aoi_inspection_state` key goes to HIVE. | `UnitRecord.AoiStates` |
| 22 | The valve SN the dispenser controller reports, as a STRING member of the dispenser block (S3.1 point 4). | The 5 minute valve SN check is not available for a valve model with an internal SN. | `ThirdPartyDevices.Dispenser.Members.SerialNumber` |
| 23 | CCD repeatability captures: a counter per capture, with the capture's X and Y, its station and the SN under the CCD, held until the next capture (S3.4). | PD-13 only changes the HIVE state: no delta is uploaded. | `Calibration.Repeatability` |
| 25 | CNC jog bits (`FB_CncSD`, `uJOG_CMD.bSERVO_JOG_FOR` / `bSERVO_JOB_BAC`): levels the PLC never clears itself; there is no watchdog on the HMI. | The HMI holds a bit TRUE while the key is pressed, writes it FALSE on release, and clears them all when the PLC connects. A lost HMI does not stop a jog: only the E-stop or a soft limit. | `Cnc.AxisBlock.JogForward/JogBackward` |
| 28 | HMI heartbeat: `MAIN.nHmiHeartbeat : UDINT` and a 3 s off-delay on its changes (`fbHmiAlive(IN := nHmiHeartbeat <> nLast, PT := T#3S); nLast := nHmiHeartbeat; bHmiRunning := fbHmiAlive.Q;`, `fbHmiAlive : TOF`), with what the PLC does when `bHmiRunning` drops (suggested: release a jog, clear manual mode). | The HMI writes the counter every 500 ms from its UI thread while the PLC is live, so a closed, crashed or frozen HMI stops it. Until the variable exists, the write fails and is logged once. | `Commands.Heartbeat` |
| 26 | `FB_PLCOpenAxisControl` passes `rAccelration` as deceleration and `rDeAccelration` as acceleration. | The 5 axis calibration's moves ramp with the two swapped (the CNC tab's moves no longer use it). | `Cnc.AxisCommand` |
| 27 | The dispensing POU addresses `GVL_Channel_Interface.CNCData.Ch[ch]`; the array is `CNC_Ch`. | Nothing in the HMI: the map names `CNC_Ch`. The PLC project does not build as it is. | - |
| 24 | Pose calibration: the flatness and pose routines, a counter raised when a whole calibration has finished, and every result held (S3.5 P-12). The pop-up to change the laser module's mounting between flatness and pose is the routine's own operator prompt. | PD-14 only changes the HIVE state: nothing is checked or uploaded. | `Calibration.Pose` |

### What the HMI does with rows 18 to 24

- **Unit hand-off.** For each step of `Status.UnitDoneCount`, `PlcUnitDoneWatcher` now also (a) has
  `UnitImagePackager` count and zip the unit's AOI images before the payload goes to HIVE (T5; App.config
  `UnitImageFolder`), (b) gives the unit's result, station and failure code to `NgStatistics` (T6), and
  (c) asks MES for an early warning (`EarlyWarningService`, S17). (b) needs `UnitRecord.Pass`.
- **Pulses.** `PlcPulse` writes TRUE, waits `Commands.PulseMilliseconds`, writes FALSE; pulses of one
  signal never overlap. `UnitUploadNgSerial` is written before its pulse.
- **Audit results.** `AuditResultWatcher` reads a capture or a calibration only while HIVE is in PD-13 /
  PD-14 with that audit run active; outside it the counters are ignored. Deltas are
  `{gantry}_delta_x_test{n}` (n: 1 static, 2 dynamic with the CCD static, 3 dynamic with the UC static),
  the gantry name from `Calibration.Repeatability.Gantries` by station. Limits are the Spec Limits row
  of the same name (the CPK or GRR table first, then Production).
- **Valve SN.** Read once per check with a plain ADS read, not a subscription: every
  `ValveSnCheckMinutes` on the clock, gantry n against dispenser instance n.

## 5. To confirm on the machine

- **CNC axis numbers.** `Cnc.AxisIndex` is the channel's axis order in the CNC configuration
  (`DSCUD3_1.tsproj`, `gruppe[0].achse[0..6]` = X, Y, Z, B, C, X2, Z2 = `S1_X1` ... `S1_Z2`):
  X1 = 1, Y1 = 2, Z1 = 3, B = 4, C = 5, X2 = 6, Z2 = 7. `F_ReadChannelData`
  (`stAxisCmdStatus[i]` = `coord_r[i-1]`), `FB_PLCOpenFunctions` and the jog
  (`coord_r[nJogAxisIndex-1]`) all follow it. Before 2026-12-05 it held the recipe column order,
  so status, jog and the 5 axis in-position check used the wrong axis. Jog one axis once and
  watch which moves. The recipe column is `Cnc.RecipeColumn` (X1 1, Y1 2, Z1 3, B 4, C 5, X2 6,
  Z2 7: the CNC recipe screen's order, decided 2026-12-11). PLC TODO, unconfirmed:
  `NinePointCalibration_StationN` assumes X2, Z2, X1, Z1, Y1, B, C, and the CNC program reading the
  VE variables has not been seen; both have to match (see CNC positions below).
- **Axis names.** The channel names its axes X, Y, Z, B, C, X2, Z2 (`Cnc.GCodeAxis`). The 5 axis
  calibration's `FiveAxisSettings.json` still names X1, Y1, Z1, B1, C1.
- **I/O order.** A point's `Id` in `Data\Config.csv` is taken as its place in
  `GVL_Inputs.Inputs` / `GVL_Outputs.Outputs` (`E_Input` / `E_Outputs` order), counted
  from the card's `IOFirstIndex`. Config.csv
  lists 208 inputs and 160 outputs; the PLC arrays hold 225 and 188.
- **Recipe tables.** Every write of a `Recipe[n]` is read back before `bLoaded` is set,
  and read once more 3 s later. The Running Log's "holds ... written and read back
  unchanged" and "still holds what was written" lines say the table is as sent; "read back
  differently" means the ADS write did not land, and "within 3 s the PLC holds something
  else" means the PLC changed or re-initialised the table after the HMI wrote it - look
  there for `FB_Recipe` / `FB_RecipeMapping` code that clears `Step` or `bLoaded`. A CNC
  table's cells read (position, 1, 1, 1) and its columns past axis 7 zeros, by design.
- **Gantry recipe layout.** A gantry's recipe is `{Name}.xlsx` (or `{Name}.csv`) in the
  data folder, `Name` and `PlcGantry` from `Gantry.json`: row 1 a servo name over each
  group of four columns (Value, Speed, Acceleration, Deceleration), the positions from
  row 3. It goes over as `FB_Recipe`'s comment says: row = position, numbered as
  `E_Servo_Pos_Loading` / `E_Servo_Pos_Unloading` (`Safe_Pos` = 1, `Pick_Pos` = 2,
  `Place_Pos_Station_1` = 3, `Place_Pos_Station_2` = 4), column = axis, numbered as
  `E_Servo` (X = 1, Z = 2 on every gantry). Position p of the file's axis a is
  `Step[p, a]`, `Name[p]` the position, `nPosUsed` = positions, `nAxisUsed` = axes, every
  other cell zero. The file's column groups must therefore be in `E_Servo` order and its
  rows in `E_Servo_Pos_*` order. A servo named in two gantries' files is refused. Speed 0
  is "not taught": `FUN_AuxServoMoveToPos` then waits for ever, with no alarm. PLC TODO
  (`DSCUD_Twincat\DSCUD3_1`, 2026-11-26): the enums are now one row per position, but
  `Loading_Gantry_Auto` / `Unloading_Gantry_Auto` still name the old members
  (`Z_Axis_Safe_Pos`, `X_Axis_Pick_Pos`, `X_Axis_NG_Place_Pos` ...), so the project does
  not build until they use `Safe_Pos`, `Pick_Pos`, `Place_Pos_Station_1/2`.
- **CNC positions.** `Load_Pos` copies `Recipe[4].Step[position, axis]` into V.E.
  variables as `(axis - 1) * 10 + position`, but `Seq_NC_Program.nc` reads `V.E.VALUE[1..3]`
  as three axes of one position. One of the two has to change in the PLC. The CNC recipe
  holds position, speed, acceleration and deceleration per axis and the HMI writes all four
  into `Step` (one of the last three left at 0 is sent as `Cnc.TaughtVelocity`), but
  `Load_Pos` passes only `rPos` on: nothing in the PLC moves at those speeds yet.
  **PLC TODO:** `Recipe[4]` / `[5]` hold X1, Y1, Z1, B and C only. Columns 6 and 7 (X2, Z2) are sent
  untaught (speed 0), so `Load_Pos` no longer writes their V.E. variables (51-70), which keep
  whatever they held. It has to take X2 and Z2 from `Recipe[6]` (Pre-Inspection) and `Recipe[7]`
  (Post-Inspection), where X2 is column 1 and Z2 column 2 (`nAxisUsed` = 2).
- **Device lists.** `Servos.json`, `Vacuums.json`, `Steppers.json`, `Robots.json` and
  `Gantry.json` still describe the earlier pressing/inspection machine. The PLC
  has five PTP servos (loading X/Z, unloading X/Z, weighing) in gantries 1-3, three
  steppers, one vacuum, one scanner, two CCDs and no robot.
- **I/O stepper enable.** FB_StepperSD takes the HMI's jog, stop and reset only while
  `stepperdata[n].hmicmd.benable` has latched its HMI enable (`hmicmd.bdisable` drops it).
  The Stepper tab's Enable switch writes them, named in the symbol map's `Devices.IoStepper`
  relative to the stepper's block, because the library has no enable command yet. The
  latch holds in every mode (the mode check is commented out), so a stepper left enabled
  from the HMI keeps `status.benable` TRUE in auto and a `FUN_AuxStepperDisable` then waits
  forever: the HMI disables what it enabled when it closes. PLC TODO: `FB_StepperMapping`
  sets the default velocities only `IF check`, which nothing sets, so `par.fMvelocity` is 0
  after a start (the first scan, with `bBlockEnable` still FALSE, zeroes it).
- **Struct sizes.** `ST_SeqLog`, `ST_NinePointStatus` (102 bytes) and `ST_NinePointPoint` (168 bytes) are laid
  out by hand to match the PLC; a mismatch is reported when the symbol is subscribed.

## 4b. CNC channel interface (Setting > CNC)

`GVL_Channel_Interface.CNCData.CNC_Ch[1..2]` (`ST_ChannelData`), symbol map `Cnc`: `Channel` is the
channel's path, `Members` every `UiToPlc` member (and the `PlcToUi` members the CNC axis adapters
read), `Status` = `PlcToUi`, `AxisCommand` the members of `ST_PLCOpenAxisCmd`. `{channel}`, `{axis}`
and `{index}` are filled in; `Cnc.Channels` gives each HMI channel (= station) its PLC channel and recipe
table. `PlcSymbolCheck` looks every member up for every channel.

- **Status**: one ADS notification of the whole `PlcToUi` per channel (C# mirror `ST_PLC_To_UI`,
  1488 bytes: nine flags, `MCodeOn[31..99]`, feeds, stop condition, the running program,
  `stAxisCmdStatus[1..7]` of 72 bytes, `stVEVar[1..100]`), followed only while the tab (or a Move,
  a 5 axis move, or a jog start) needs it.
- **Commands** (every `UiToPlc` member: the four mode requests, reset, cycle start / stop, feed
  override, program path, jog, M-code acks, VE variables, the axis commands; `sMDIProgram` is mapped but nothing writes it now) are written
  member by member. Every request bit - mode requests, cycle start / stop, reset, M-code acks, reference
  set / clear - is a 200 ms pulse (`FB_WriteCNCData` acts on rising edges) except `bAutoMode`, which stays TRUE until `bAutoModeEnabled` and is written FALSE whenever both are TRUE, whoever set it (by decision, 2026-12-13). A mode request waits for its
  `b...ModeActive`. Single block, optional stop, feed hold and resume are status only: `UiToPlc` has no
  command for them.
- **One axis: `FB_CncSD`** (symbol map `Cnc.AxisBlock`, since 2026-12-22). Enable, jog, move, stop and
  clear error of one axis go to its own block in `MAIN.cnccall` (`FB_CncMapping`): commands
  `cncItf[n].HMI_CMD` (`CNC_HMI`), status `cnc[n].HMI_DISPLAY` (C# mirror `CNC_SD_HMI_DISPLAY`, 48 bytes,
  followed with the channel's), alarm `cncItf[n].ALARM.bALARM_ACTIVE`; n = (PLC channel - 1) x 7 +
  `Cnc.AxisIndex`, so 1..14. The PLC clears every command bit itself, taken or not, except the two jog
  bits, so a command is written once and confirmed from the status. Commands are taken only while the
  axis's module is MANUAL (stop always). A refused jog or move raises an alarm that blocks the axis until
  the machine RESET, so the HMI checks first. There is no fallback to the older interface: with
  `Cnc.AxisBlock` blank the tab says that no CNC axis can be enabled, jogged or moved.
- **Enable** (a switch for the selected axis on Control, one per axis on Axes; also what Jog & Teach and
  the 5 axis calibration ask for): `bAXIS_ENABLE` / `bAXIS_DISABLE`. On is reported only when the block's
  `bAXIS_ENABLE` and the channel's `stAxisCmdStatus[axis].bEnabled` (the control loop) are both TRUE,
  within 5 s; an enable that fails is taken back with `bAXIS_DISABLE`, because the PLC keeps it and would
  switch the axis on when the STO closes. `CNCData.bEnable`, one BOOL for all 14 axes, is no longer written.
- **Jog** (Control view, and the Jog & Teach, Pre-Inspection and Post-Inspection keys): the velocity (mm/s),
  `nJOG_MODE` (1 rapid, 2 user speed, 3 inching), `rJOG_INC` (mm), then `bSERVO_JOG_FOR` or
  `bSERVO_JOB_BAC` TRUE; release writes it FALSE. The PLC selects the channel's manual mode itself and
  `bJOG_ACTIVE` confirms the start (3 s). A per-channel lock and stop counter keep a quick tap from
  leaving a bit TRUE, and every jog bit is cleared each time the PLC connects (row 25).
- **Move** (Control view, feed in mm/min; Axes view, absolute or relative, velocity in mm/s): refused unless
  the PLC reports the machine in MANUAL, the axis is enabled, referenced and without alarm, no program
  runs, the channel is not in error, no jog key is held and `nFeedOverride` is above 0. Auto mode is
  selected, then target, velocity, acceleration, deceleration and `bABS_MOVE_CMD` are written. The block
  has no "done": the move is done when the axis rests within 0.05 of the target (ACS). An error, the
  timeout (twice the move's time plus 15 s), Stop or leaving the tab or channel sends `uHOME_CMD.bSTOP`.
  A relative move is an absolute one from the live position. A move that would take longer than 20 s
  (`tMoveTimeout` in FB_CncSD, fixed: alarm E219 and a machine RESET) is refused before it is sent. **PLC TODO:** make that
  timeout follow the distance and velocity, then raise or drop `PlcMoveTimeoutSeconds` in `TwincatCncChannelService`.
- **The PLC program must have `MAIN.cnccall`.** Programs from before FB_CncMapping enable every axis through `PLCAxisEnable`
  (Beckhoff's CNC HMI), so there that HMI works and this tab does not; the tab says at once that the block is missing. In the
  2026-12-29 program `PRG_CNCAxesHandler` uses `PLCAxisEnableAx[]` (FB_CncSD); an edge of `CNCData.bEnable` still switches the
  axes, through FB_CncSD (`Enable_Disable_CNC`).
- **PLC TODO, channel reset:** `MAIN` writes `UiToPlc.bReset` from the RESET button every scan while the dispensing station is
  neither in AUTO_RUNNING nor HOMING, so the HMI's 200 ms pulse lasts about one scan. It should be OR-ed with the button, not
  overwritten.
- **Stop** sends `bSTOP` to the channel's seven axes and pulses `bCycleStop`; **Clear Error** pulses `bReset`,
  then the selected axis's `bCLEAR_ERROR` (an axis alarm needs the machine RESET).
- **The 5 axis calibration's moves** use the same block move (`MoveAxisToAsync`) since 2026-12-26; nothing calls
  `stAxisCmd[axis].stAbsCmd` (`MoveAxisAsync`) any more. Reference set / clear need MDI mode.
- **Axis swap** (`PRG_Axis_Release` / `PRG_Axis_Call`, since 2026-12-26): FB_CncSD looks up the drive that is in
  its channel place now, so its commands and `HMI_DISPLAY` follow a swap. `F_ReadAxisData` (the ACS position,
  velocity and drive flags of `stAxisCmdStatus`) and `FB_PLCOpenFunctions` (`stAbsCmd`) use the fixed
  `gpAxIndexOffset` and stay with the channel's original drive. The HMI therefore takes an axis's status from
  `HMI_DISPLAY`; what that lacks (`bEnabled`, commanded values, state) it reads from the `PlcToUi` entry of the
  drive named by `nHLI_AXIS_IDX` (0..6 = channel 1, 7..13 = channel 2). A released axis is in no channel: it
  shows zeros, cannot be moved and is not taught. `gpAxIndexOffset` is worked out at the first PLC scan, so the
  PLC must not be restarted while an axis is released.

## 5a. Third-party devices (Manual > Dispenser, Weighing, Vibration, Chiller, Laser)

Each device is one PLC data block (`Instances[].Path`); `Members` maps every key the tab
uses to a member of the block, with its PLC type and scale. A key left out is simply not
shown on the tab. The three tabs share one layout (`PlcDevicePanelView`): status lamps,
switches and buttons, settings with "new value / in use", and the live values.

| Device | Blocks today | The operator sets | The operator sees |
|---|---|---|---|
| Dispenser (SV series, RS-232) | `MAIN.dispenser.dispenserdata[1..2]` | Recipe, ratio (dual fluid) or time + volume (single fluid), speed, then Save; Start, Stop, Reset; Read status switch | Powered / ready / busy / dispensing / done / error, mode, side A and B speed, output, pressure, glue level, current, turns, the settings as the dispenser reports them, alarm code and text |
| Weighing scale (LY-60005003, RS-232) | `MAIN.weighing.weighingdata[1]` | Min / max weight; Weigh, Read once, Tare, Stop, Reset | Weight, stable / unstable, pass / fail, weighing done, last reply, alarm texts |
| Vibration sensor (QM30VT3, Modbus RS-485) | `MAIN.vibrationcall.vibsen_data[1..4]` | Monitoring switch, Read, health limits, Reset; a pop-up (`VibrationWarningMonitor`, whatever page is on screen) when `VibrationWarning`, `OverJerk`, `TemperatureWarning` or `OverTemperature` goes TRUE | Vibration, temperature, warnings and over-limits, sensor settings read back, link and error id |
| Chiller (Delta DTK, Modbus RS-485) | `MAIN.chillercall.chiller_data[1..2]` | ON, OFF (confirmation), Reset error (clears the write-refused error); minimum / maximum temperature and tolerance | Temperature, set temperature, ready / running / temperature reached / in range, sensor code, alarm text and error id (red banner), the PLC's own alarms (communication, sensor, write refused, not reached in time, out of range) |
| Laser (Keyence IL on a DL-EC1A, EtherCAT) | `MAIN.lasercall.laser_data[1..4]` | Minimum / maximum limit (for the distance after zero), Zero and Clear zero (both with a confirmation) | Distance after zero and from the laser (only while the value is valid), zero offset, ready / pass / fail, invalid, under / over range, communication / amplifier / system error, alarm text (red banner), limits not set (yellow banner) |

Found in the PLC projects, to be fixed there:

1. The blocks take HMI commands only while their own `in.automode` is FALSE, which the
   mapping sets every cycle - not from the machine's MANUAL state.
2. The PLC overwrites every cycle: the vibration sensor's `config.naxisselection` and
   `config.nmodbusaddress`, the scale's `config.command` and `config.tstabletimeout`.
   The tabs only show them.
3. `status.Rbaudrate`, `Rparity`, `Rmodbusaddress`, `Rfmax` of the vibration sensor hold
   register addresses, not values; the map uses `status.baudrate` etc. instead.
4. The vibration sensor scales temperature by the same `par.fscale` as vibration.
5. The vibration warnings and the scale's pass / fail latch until Reset.
6. The vibration config read runs only while `hmicmd.breadconfig` is TRUE, so the map
   holds that button for 2 s (`PulseMilliseconds`).
7. The scale's baud rate and parity (port 3, 9600 8N1) are set in the EL6022 terminal, not in a PLC variable, so the Weighing tab's "Serial port" card stays hidden until the block gets two STRING status members and the map names them (`ThirdPartyDevices.Weighing`: `BaudRateText`, `ParityText`).
8. The laser blocks (`FB_LaserMapping`, `FB_LaserSD`) are not in the D-SCUD PLC backups up to 2026-12-16. MAIN needs
   `lasercall : FB_LaserMapping;` and `lasercall();`, and the DL-EC1A's inputs linked to it. The machine has 4 amplifiers, the PLC code 3:
   add `laser4 := 4` to `E_Laser`, set `num_laser` to 4 and add its config block.
9. `FB_LaserSD` declares both `bvalid` and `bValid`; IEC 61131 names ignore case, so this is one
   variable declared twice and does not build. Delete the `bValid : BOOL;` line.
10. `FB_LaserSD` clears `hmicmd.breset` but does nothing with it, so the map leaves `Reset` out and the
   tab has no Reset button. Its errors end by themselves.
11. The laser's `par` (limits and zero offset) is not persistent: after a PLC restart both limits are 0,
   so every part fails, and the zero is gone, until they are set again.
12. `FB_LaserSD` drops a Zero sent while the value is not valid; the tab refuses it then and says why.

The paths are those of the standalone projects (`rs485_final_30102026`,
`DISPENSER_WEIGHING_RS232_final`). Until the blocks are merged into the D-SCUD PLC, the
startup check lists them as missing.

## 6. Records the HMI keeps

The PLC holds only the last unit and the last weighing; the HMI keeps the history.

| What | Where | Kept |
|---|---|---|
| Finished units | TEAL_Master `[ProductionData]` | `RetentionDaysForProductionData` |
| Custom logs | TEAL_Master `[CustomLog_{key}]` | `RetentionDaysForCustomLogData` |
| Alarms | TEAL_Master `[Alarms]` | `RetentionDaysForAlarmData` |
| Glue weighings | `{LogFilePath}\MachineData\GlueWeighing\GlueWeighing_yyyyMMdd.csv` | `RetentionDaysForCSV` |
| Coordinates | `{LogFilePath}\MachineData\Coordinates\Coordinates_yyyyMMdd.csv` | `RetentionDaysForCSV` |

An event is read once, when the PLC's counter steps up. If the counter jumps by more than
one between two notifications, only the last event's values are still in the PLC: that
one is saved (and logged), and every unit is still counted for HIVE.

## 6a. Custom logs (PLC struct -> database row and CSV row)

One custom log per kind of data (production, calibration, ...). The PLC logs a whole struct;
the HMI writes it as one row through the NLog custom logger (`Teal.Library.Log`).

```
PLC   st.sProductCode := 'ABC'; ...                 // fill your struct
      MAIN.prodlog.LogRow(ADR(st), SIZEOF(st));     // FB_CustomLog: queues one row
HMI   PlcCustomLogBridge reads the new rows, then   // ADS notification on nWriteCount
      CustomLogs.Production.Log(model);             // CustomLog<ProductionLogModel>
      and writes nAckCount back to the PLC.
```

- **PLC.** `FB_CustomLog` (`POUs\...\10_CustomLog`) is a queue of 16 rows of up to 4096 bytes
  (`GVL_CustomLog`). Every `LogRow` call is a row (the method is not called `Log`: LOG is an IEC function); nothing is lost while the HMI keeps up, and the
  HMI's acknowledge (`nAckCount`) means an HMI restart neither loses nor repeats a row. The PLC
  counts rows lost because the HMI was away (`nLost`) or refused (`nRejected`).
- **HMI.** The same data from C#: `CustomLogs.Log(model)`, which finds the log by the model's type and
  writes the database and the CSV. `CustomLog<T>` takes the CSV
  columns from the model's public properties, or its public fields when it has none, in
  declaration order; `Date_Time` is added by the logger.
- **Model = PLC struct.** `ProductionLogModel` mirrors `ST_ProductionLog`: same members, same order
  (STRING(n) = `ByValTStr` n + 1, BOOL = `U1`, INT/DINT/LINT = short/int/long, REAL/LREAL =
  float/double, TIME = uint ms, DT = uint s; flat). If the sizes differ the bridge drops the row
  and says so in the running log.

- **Database.** `CustomLogDatabase.Save` picks the table from the model: `ProductionLogModel` goes to
  `[ProductionData]`, every other model to its log's own table `[CustomLog_{key}]`: `Id`, `LogTime` (when
  the row was saved), then one column per model field, with the field's name. The HMI only inserts: the
  tables are made by hand, `Master.DB.Scripts\CustomLogTables.sql`. A NaN is NULL.
- **Database down, or a table or column missing.** The running log says why, and the rows wait in the
  PLC's queue and are tried again every 5 s. Once 8 of its 16 places are taken the oldest goes to the
  CSV only, so no row is lost altogether; it is not put in the database later.
- **Kept** for `RetentionDaysForCustomLogData` days (App.config, 100): older rows of every
  `[CustomLog_...]` table are deleted daily at 23:30 (`DeleteCustomLogDataJob`).

### A new kind of data (for example calibration)

1. PLC: a struct `ST_CalibrationLog`, an instance `calibrationlog : FB_CustomLog;` in `MAIN`, and
   `MAIN.calibrationlog.LogRow(ADR(st), SIZEOF(st))` where a calibration finishes.
2. HMI: `CalibrationLogModel` (same members as the struct), a `CustomLog<CalibrationLogModel>`
   in `CustomLogs` and its line in `CustomLogs.All`.
3. `Data\PlcSymbols.json`: `"CustomLog": { "Logs": { "Calibration": "MAIN.calibrationlog" } }`.
4. NLog.config: a target and a rule (below).
5. The log's table in TEAL_Master: `Master.DB.Scripts\CustomLogTables.sql` says how. No C# is needed.

### NLog.config for a custom log

The target must exist before the app starts (the logger fails with "Target ... was not found"
otherwise). The rule must be `final` and come first, so a row is written only to its own log. Do not
set a layout: the logger sets the CSV layout itself.

```xml
<target xsi:type="File" name="ProductionTarget" createDirs="true" keepFileOpen="false"
        fileName="C:/TEAL_Log_Data/ProductionData/${date:format=dd-MM-yyyy}/${date:format=dd-MM-yyyy_HH}.csv" />

<logger name="ProductionLogger" minlevel="Info" writeTo="ProductionTarget" final="true" />
```

## 7. Adding a PLC variable later

1. Declare it in the PLC.
2. Put its full symbol path in the matching entry of `Data\PlcSymbols.json`.
3. Restart the HMI. The startup check confirms the PLC has it.

A new *kind* of function (for example the dispenser) needs a section in
`PlcSymbolMap.cs`, a service under `Services\Twincat` that takes that section, and a
contract in `Nova.Abstractions` for the view model.
