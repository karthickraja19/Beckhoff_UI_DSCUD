# SOP: HIVE reporting - how the code works

For developers who have to use, fix or extend the HIVE part of the HMI. Written from the code on 2026-12-28.

- **Part A** explains the flows step by step: who calls what, what comes back, on which thread. **Part C, at the end of this document**, has real negative scenarios as questions and answers.
- **Part B** lists every class and method with its signature, return value, calls and events. Use Ctrl+F there.

Related: [SOP_Glue.md](SOP_Glue.md), [SOP_Health.md](SOP_Health.md), [SOP_Axes.md](SOP_Axes.md), [TwinCAT_Integration.md](TwinCAT_Integration.md).

---

# Part A - How it works

## 1. What HIVE does

HIVE is the customer's monitoring system. The HMI sends it three kinds of message over HTTP:

| Message | URL (after `HiveGatewayUrl`) | Sent when | Built by |
|---|---|---|---|
| machine state | `/v5/capture/machinestate` | the HIVE state changes (1, 2 or 5), or an operator confirms an alarm (5 to 5) | `HivePayload.MachineState` |
| error data | `/v5/capture/errordata` | an alarm is **cleared** (it has a start and an end time then) | `HivePayload.ErrorData` |
| machine data | `/v5/capture/machinedata` | a unit is finished | `HivePayload.MachineData` |

The three HIVE states:

| Number | Constant | Meaning |
|---|---|---|
| 1 | `HiveStateMachine.Running` | processing units |
| 2 | `HiveStateMachine.Idle` | waiting |
| 5 | `HiveStateMachine.Downtime` | down, always with an error code |

The most important rule: **only an operator with a badge can leave downtime.** Resetting the alarm or pressing Start does not change the HIVE state.

## 2. The big picture

```
 PLC                         HMI                                            Outside
 ---                         ---                                            -------
 E_MachineState --> PlcMachineStateReader --+
 unit entered ----> PlcUnitReader ----------+
 alarm list ------> AlarmMonitor -----------+--> HiveService --> HiveStateMachine (1/2/5)
 station bypass --> PlcSequenceFlags -------+        |      --> HiveSequenceTracker (10/21/22)
                                                     v
                                                 HiveClient --> HivePayload (JSON) --> HIVE gateway
                                                     |
 unit done ------> PlcUnitDoneWatcher --> HiveUnitDataBuilder --> HiveService.SendUnit
 DryRun log -----> DryRunLogToHive ---------------------------^

 HiveService events --> AlarmPopupHost (pop-up), HiveStatePrompt (chip dialogs), NgStatistics,
                        HashKeyGuard, NozzleHealthGuard, MesStateReporter (MES), UnitUploadNgSignal
```

`HiveService` is the only class the rest of the HMI talks to. It holds no rules about 1/2/5 itself: those are in `HiveStateMachine`. It sends nothing itself: that is `HiveClient`.

## 3. Where the files are

| Folder | What is in it |
|---|---|
| `Nova.Hive\State\` | `HiveService` (the front door), `HiveStateMachine` (the 1/2/5 rules), `HiveSequenceTracker` (sub-sequences), `HiveErrorCodes` (PLC code to HIVE code), `HiveSettings`, `HiveControl` (the on/off switch), `ManualDowntimeCatalog` |
| `Nova.Hive\Gateway\` | `HiveClient` (queue and HTTP), `HivePayload` (JSON), `HiveUnitData`, `LatestHiveStateFile`, `HiveLinkStatus` (is the gateway reachable) |
| `Nova.Hive\Plc\` | `PlcMachineStateReader`, `PlcUnitReader`, `PlcSequenceFlags` |
| `Nova.Hive\Dialogs\` | every HIVE window: alarm pop-up, chip dialogs, badge prompt |
| `Nova.Hive\Audits\` | `PlannedDowntimeProcedures`, `AuditSession`, `RepeatabilityRun`, `NgStatistics` |
| `Nova.Alarm\` | `AlarmMonitor` (alarm start/end), `AlarmTracker`, `PlcSubscriptions` (every live PLC value) |
| `Nova.RemoteQualification\` | the 24-hour dry run and its log |
| `Nova.Wpf.App\Services\Hive\` | checks around HIVE: hash keys, nozzle, valve, MES, early warning, images |
| `Nova.Wpf.App\Services\Twincat\Unit\` | the finished-unit hand-off and the unit payload |
| `Nova.Wpf.App\App.xaml.cs` | builds and starts everything |

Namespaces do not follow the folders. Search by class name.

## 4. Start-up

`App.xaml.cs` creates the objects in `ConfigureServices`, then `OnStartup` starts them in this order. The order matters.

1. `BuildHiveSettings(dataDirectory, profile, plcMap)` returns a `HiveSettings`: gateway, machine type, sequence, timeouts and file paths from App.config; software version, its hash and the log folder from the station profile; PLC names from `PlcSymbols.json`. It calls `BuildSequences`, which returns the list of `HiveSequence`.
2. `new HiveService(settings, alarmMonitor, subscriptions)`:
   - loads `HiveErrorCodes.csv` (`HiveErrorCodes.Load`);
   - finds the state to start in: the last state still waiting in the send queue, else `LatestHiveState.ini`, else Idle;
   - creates the state machine, the sequence tracker and the PLC readers.
3. `IHiveControl` is created: it applies the saved on/off choice **before** anything can be sent.
4. `HiveService.Start()` subscribes to the alarms and PLC values, starts `HiveClient`, and starts a 1 second timer that calls `HiveStateMachine.CheckIdle`.
5. `TwincatMachineOrchestrator.ManualModeHeldChanged` is connected to `HiveService.SetManualScreenActive`.
6. Then, each with `Start()`: `UnitUploadNgSignal`, `HashKeyGuard`, `NozzleHealthGuard`, `ValveSerialMonitor`, `VibrationWarningMonitor`, `MesStateReporter`, `AlarmPopupHost`, `NgStatistics`, `AuditResultWatcher`, `PlcUnitDoneWatcher`.

When the HMI closes, `AlarmPopupHost.Stop()` and then `HiveService.Stop()` are called. Messages not sent yet stay in `HivePending.json` and go out after the next start.

A blank PLC name is not a crash: it becomes a line in the startup warning box saying what does not work.

## 5. Flow: the PLC changes its machine state

`E_MachineState` in the PLC: 0 Idle, 1 AutoRunning, 2 Pause, 3 Homing, 4 Alarm, 5 Manual, 6 Stop.

1. The PLC pushes the value. `PlcMachineStateReader` raises `MachineStateChanged` **on a worker thread**.
2. `HiveService.OnMachineStateChanged` keeps it and calls `Reevaluate(true)`.
3. If HIVE is suspended (section 8) nothing more happens. Otherwise `HiveStateMachine.MachineStateChanged(state, time)` decides:

| PLC state | HIVE is Running or Idle | HIVE is Downtime |
|---|---|---|
| AutoRunning | goes to Running (1) | ignored |
| Pause | goes to Idle (2); not during the 24-hour dry run | ignored |
| Alarm or Stop | waits 3 s for an alarm that explains it. None came: Downtime with code `O99OOOO-01` "The machine stopped without an alarm" | ignored |
| Idle, Homing, Manual | HIVE state stays as it is | ignored |

4. If the state changes, the private `ChangeTo` raises `StateChanged` with a `HiveStateChange`, and section 7 runs.

> **The 90 second idle rule is switched off.** Its two lines in `HiveStateMachine.CheckIdle` are commented out, so HIVE only becomes Idle through PLC Pause. The refusal text in `CheckManualChange` and several comments still speak of 90 seconds.

## 6. Flow: an alarm starts and ends

**Start**

1. The PLC pushes its alarm list. `AlarmMonitor` compares it with what it knew (`AlarmTracker.Compare` returns `AlarmChanges` with `Started` and `Ended`) on its worker thread and raises `AlarmStarted(AlarmRecord)`.
2. `HiveService.OnAlarmStarted`: during manual operation the alarm is only kept in `_heldInManual`. Otherwise it calls `Report(alarm, time)`.
3. `Report`:
   1. `HiveErrorCodes.Find(alarm)` returns the `HiveError` (code, message, detail, severity, `StopsMachine`).
   2. If a PD-14 calibration is running and the alarm stops the machine: `FailAudit(...)`.
   3. `SequenceOf(alarm)` returns `"21"`, `"22"`, ... or null for the whole machine.
   4. If the machine already runs without that sequence (degraded): only the sub-sequence is updated. No pop-up, sequence 00 stays as it is.
   5. Otherwise `HiveStateMachine.AlarmStarted(error, time)`. A warning (`StopsMachine` false) changes nothing. If HIVE is already down, the first error is kept.
   6. `SettleSequences()`, then the event `AlarmReported`.
4. `AlarmPopupHost` receives `AlarmReported`, changes to the UI thread, and puts the alarm in its queue. Pop-ups show one at a time, only while HIVE is switched on.
5. The operator swipes a badge. `HiveService.AlarmAcknowledged(...)` sends downtime again (5 to 5) with the confirmed text. The repair action is added to the code, for example `M03CVSO-01-09`. **HIVE is still down after this.**

**End**

`HiveService.OnAlarmEnded` calls `HiveClient.SendError(error, start, end, state)`, which sends the errordata message, and updates the sub-sequences. An alarm that started and ended in manual is never sent. The HIVE state does not change.

## 7. Flow: what happens on every HIVE state change

`HiveService.OnStateChanged(sender, change)`, in this order:

1. Resets the debug-unit count, and ends an audit run that no longer matches (`ResetUnitCounts`). A 5 to 5 with the same code keeps them.
2. Reads the hash keys (`ReadHashKeys`) and puts them in the change.
3. In the 24-hour dry run: `DryRun.StateChanged` returns a `StateId` (id and time from `UMSID.dll`), else null.
4. `HiveSequenceTracker.OverallChanged` fills `degraded_status` / `degraded_sequence` and returns the changes of the sub-sequences.
5. `HiveClient.Send(change)` for 00 first, then the sub-sequences.
6. Raises `StateChanged` (the number) and `StateChangeSent` (the full change).
7. Not down any more: the stop request to the PLC is withdrawn (`SetHmiStop(false)`).
8. Not down, but a hash key file could not be read: `ReportFault` puts HIVE down again.

Who listens:

| Event | Listener | What it does |
|---|---|---|
| `StateChanged` | `HashKeyGuard` | on Running: asks MES whether the hash keys are approved |
| `StateChanged` | `NozzleHealthGuard` | on Running: asks MES about nozzles changed since the last check |
| `StateChanged` | `NgStatistics` | leaving the NG downtime resets the counts |
| `StateChanged` | `HiveControl`, `HiveStatePrompt` | screen refresh |
| `StateChangeSent` | `MesStateReporter` | posts the change to MES, in order |

These events come on whatever thread caused the change. Use the dispatcher before touching a window.

## 8. Flow: HIVE is off during manual work

`HiveService.IsSuspended` is true when

- the PLC is in Manual or Homing, **or**
- a screen that drives the machine by hand is open (Setting > Manual or CNC, Calibration, Recipe > Gantry) and the PLC is not in AutoRunning or Pause.

While suspended: no state change, no downtime, no pop-up, no stop request; faults are only written to the log. When it ends, `Reevaluate` calls `HiveStateMachine.Resume(state, now)`, reports the alarms that are **still** standing, and raises `SuspendedChanged`. A downtime from before manual is still there afterwards.

## 9. Flow: the operator changes the state (HIVE chip)

1. A click on the chip calls `AudioShellViewModel` -> `IHiveStatePrompt.ShowStateChange()` (`HiveStatePrompt`).
2. `HiveService.CheckManualChange(newState, reason)` is asked for each button. **It returns null when the change is allowed, otherwise the text to show.** Remember this pattern: null means OK in all the `Check...`, `Change...` and `Why...` methods here.
3. The operator chooses:

| Choice | What runs | Badge |
|---|---|---|
| Running | `AskForBadgeAndApply` | Level 2 or 3; Level 3 to end PD-14 |
| Manual downtime | `ManualDowntimeDialog` returns a `HiveError`, then the badge | Level 2 or 3 |
| Planned downtime | `PlannedDowntimeDialog`, then `PlannedDowntimeProcedures.Run(reason)` when the code has a procedure | Level 2; Level 3 for PD-14 and PD-15 |

4. `HiveService.ChangeStateManually(state, operatorId, error, level)` checks again and applies. Null = done.

**GUI Stop button**: `AudioShellViewModel` -> `RecordStopDowntime()` -> Level 1 badge -> `HiveService.StopPressed(...)`. Nothing happens when HIVE is already down or suspended.

**Rules for a manual change** (`HiveStateMachine.CheckManualChange`, `CheckDowntimeChange`)

- Idle can never be chosen by hand.
- Running can only be chosen from Downtime, and only when enough sequences are up.
- Downtime needs a code and a message.
- Unplanned downtime cannot be changed into planned downtime.
- PD-14 cannot be changed except by Running.
- PD-17 (debug run) only after a reason with `AllowsDebugRun`; after PD-10 only if the last weighing was manual.

**Planned codes with a procedure** (`HasProcedure`): PD-02 glue, PD-04 valve, PD-08 material, PD-11 LAD, PD-12 nozzle, PD-13 CCD repeatability, PD-14 pose calibration, PD-15 hash keys. `Run` returns a `ProcedureOutcome` (`OperatorId`, `OperatorAccessLevel`, `Error`, `AfterApplied`), or **null when cancelled or refused by MES**. `AfterApplied` is called after the state changed, for example to start an audit.

The full list of codes is `PlannedDowntimeReason.All` in `PlannedDowntimeDialog.xaml.cs`.

## 10. Flow: the HMI raises a downtime itself

Call `HiveService.ReportFault(new HiveError { ... StopsMachine = true })`. It returns nothing. It

1. writes the error log (always);
2. stops there if HIVE is suspended;
3. calls `HiveStateMachine.AlarmStarted`;
4. if this error became the cause of the downtime, raises `HmiStopChanged(true)`, which writes `Process.HmiStopRequest` to the PLC until HIVE leaves downtime.

| Code | Raised by | Why |
|---|---|---|
| `X03IPOO-01` | `HiveService.OnUnitDataSent` | a unit was not confirmed by the gateway |
| `X02IPOO-01` | `HashKeyGuard` | MES gave no usable answer to the hash key check |
| `O99OOOO-01` | `HiveErrorCodes.Others` | hash key wrong or unreadable, or a stop without an alarm |
| `P99DSOO-01` | `NgStatistics` | 3 NG in a row or 5 in total |
| `G05DSVP-01` | `ValveSerialMonitor` | valve serial number does not match |
| `G99DSOO-01` | `GlueWarningMonitor` (set in App.xaml.cs) | glue pot life expired |
| `V99VSOO-01` | `PictureQuantityCheck` (set in App.xaml.cs) | too few pictures |
| `PD-12` | `NozzleHealthGuard` | MES failed the new nozzle |

These do not open the alarm pop-up: that follows `AlarmReported`, which only PLC alarms raise.

## 11. Flow: a finished production unit

1. The PLC adds 1 to `Status.UnitDoneCount`. `PlcEventCounter` calls `PlcUnitDoneWatcher.OnUnitsFinished(units)` on a worker thread. The first value after a start is only the baseline.
2. The watcher then does, in order:

| Step | Method | Result |
|---|---|---|
| 1 | reads `Status.UnitDoneSerial` | the serial number |
| 2 | `RecordProduction` | a row in `[ProductionData]` |
| 3 | `RecordCoordinates` | CSV rows for the Data > Axis tab |
| 4 | `SendToHive` | `HiveUnitDataBuilder.Build(serial, now)` returns a `HiveUnitData` or null; `UnitImagePackager.Attach` adds the picture zip; `HiveService.SendUnit(unit)` |
| 5 | `CountForNgRule` | `NgStatistics.UnitFinished`; returns pass, or null when unknown |
| 6 | `HiveService.UnitProcessed(sn)` once per unit | audit rounds and debug-unit limits |
| 7 | `EarlyWarningService.UnitPassed(sn)` | asks MES for an early warning |

3. `HiveService.SendUnit` adds `hive_state`, and the audit keys during an audit, then calls `HiveClient.SendUnit`, which returns at once.
4. `HiveClient` posts on its own task: `HiveUnitAttempts` tries of `HiveUnitTimeoutMs` each. It raises `UnitDataSent` with a `HiveUnitResult`.
5. `HiveService.OnUnitDataSent` handles the result and raises `UnitDataResult`:

| `HiveUnitOutcome` | When | What follows |
|---|---|---|
| `NotSent` | HIVE is switched off | only logged |
| `Accepted` | 2xx and the answer is not a FAIL | nothing |
| `Refused` | 2xx with `"Result":"FAIL"` or an error code | logged; counts as NG; NG conveyor signal; audit pop-up |
| `NotConfirmed` | no 2xx after all tries, or a 4xx | downtime `X03IPOO-01`; NG conveyor signal; sent again later, except after a 4xx |

If the counter jumps by more than 1, only the last unit's data is still in the PLC. The others are logged as not sent.

### What is in the unit message

Added by `HiveUnitDataBuilder`. A key without a source is left out.

| Key | Section | Source | Method |
|---|---|---|---|
| `unit_sn`, `pass`, `input_time`, `output_time` | top | serial, `UnitRecord.Pass`, output time minus `UnitRecord.CycleTime`, now | `Build` |
| `unit_ct`, `output_ct` | data | cycle time; time since the unit before (first 0, maximum 3600) | `Build` |
| `hive_state` | data | the current HIVE state | `HiveService.SendUnit` |
| `audit`, `Mode`, `Operator_ID`, `TestSeriesID` | data | the running audit | `HiveService.SendUnit` |
| `sequence`, `sw_version`, `ver_dig`, `limits_version` | data | settings, `HiveLimitsVersion` | `AddMachineKeys` |
| `station_id`, `mac_addr`, `machine_type` | serials | terminal name, network card, `HiveMachineType` | `AddMachineKeys` |
| `failure_code` | serials | "NA" for a pass, else `UnitRecord.FailureCode` | `AddUnitRecord` |
| `fixture_id`, `head_id`, `first_vision_tossing_NG` | data | `UnitRecord` | `AddUnitRecord` |
| every name in the map's `Parameters` | data | that PLC value | `AddParameters` |
| `glue_sn`, `nozzle_sn`, `valve_sn`, `valve_manufacturing_date` | serials | consumables store | `AddConsumables` |
| `purge_idx` | data | the four glue counters added, only when all four are mapped | `AddGlueFigures` |
| `w`, `b`, `R2` | data | the gantry's lowest numbered path's calibration | `AddGlueFigures` |
| `last_glue_weight_{gantry}_path{n}`, `last_weigh_time_...` | data, serials | the last weighing of the past 7 days; "N/A" while weighing is not mapped | `AddGlueFigures` |
| `last_dispense_rate_{gantry}_path1` | data | "N/A" while weighing is not mapped; **not sent at all once it is mapped** | `AddGlueFigures` |
| pose AOI states | data | `UnitRecord.AoiStates`; 0 with both limits 1111111 when there is no code | `AddAoiStates` |
| `limit` | limit | Config > Spec Limits rows whose name equals a numeric data key | `AddLimits` |
| `blobs` | top | file names of the attached files | `HivePayload.MachineData` |

With two gantries the consumable, purge and regression keys start with `front_` or `rear_`.

### What is in the state message

`machine_state`, `state_change_time`, and in `data`: `machine_type`, `previous_state`, `sequence`, `Sequence_Serial`, `Sequence_Parallel`, `sw_version`, every hash key (or `MS_SHA1`); on sequence 0 `degraded_status` and `degraded_sequence`; in the dry run `unique_machine_state_id`; on state 5 `code`, `error_message`, `error_detail`; and `u_id`, the operator's **access level** 1 to 3, never the badge number.

### What is in the error message

`message`, `code`, `severity`, `occurrence_time`, `resolved_time`, `data.error_detail`.

## 12. Sending, queue and retry (`HiveClient`)

- `Send` and `SendError` put the message in the queue and return at once.
- The queue is checked every 2 seconds. State and error messages keep their order. A waiting unit does not block them, but when any retry fails, everything waiting is moved back by 5 minutes.
- A 2xx removes the message. For a state message `MachineStateSent` is raised, and only then is `LatestHiveState.ini` written.
- A 4xx means the message is wrong. It is dropped and written to the error log.
- No answer or a 5xx: everything waits 5 minutes, then again. After 3 days a message is given up.
- The queue is saved in `HivePending.json`, so a restart loses nothing.
- HIVE switched off: nothing is queued. The JSON is written to the HIVE log with "not sent - HIVE is switched off".

## 13. Sub-sequences (degraded mode)

Sequence 00 is the whole machine. `PlcSymbols.json`, section `Sequences`, names the others: 10 loading/unloading, 21 dispensing 1, 22 dispensing 2.

- `Modules`: PLC module numbers whose alarms belong to the sequence.
- `Disabled`: a PLC BOOL, TRUE while the station is taken out.
- `Workaround`: a PLC BOOL, TRUE while the machine can run without it.

`HiveSequenceTracker` does no input or output; it only calculates. `OverallChanged` and `Settle` return the lists of changes that `HiveService` sends. `WhyCannotProcess(out error)` returns null while the machine can still make units; otherwise 00 has to be down too. An alarm of level 2 (station) is always the whole machine.

## 14. Audits and debug units

`HiveService.UnitProcessed(sn)` counts only in downtime:

- **Audit** (PD-11, PD-13, PD-14): `AuditSession.CountUnit()` returns true when the round is full; then the event `AuditRoundComplete` opens a dialog in `HiveStatePrompt`, which calls `ContinueAudit`, `NextAuditOperator`, `StartAuditFinalTen` or `FinishAudit`.
- **PD-17**: event `DebugLimitReached` at 5 units.
- **Unplanned downtime**: event `DebugLimitReached` at 10 units.

| Audit | Units in one round |
|---|---|
| PD-11 CPK / GRR / SCS | 32 / 30 per operator (3 operators) / 10 |
| PD-13 CPK and SCS / GRR | 100 / 30 per operator, then 10 more as operator 3 |
| PD-14 | 1 |

`AuditResultWatcher` uploads the PD-13 and PD-14 results.

## 15. The 24-hour dry run

Switched on in Setting > HIVE Control: `HiveControl.SetDryRun(true, operator)`. `DryRun.WhyItCannotStart()` returns null when it can start, else the reason.

1. A unit enters: `HiveService.OnPlcUnitEntered` -> `DryRun.UnitEntered(number, state, previous)`. `UUID.dll` gives the serial number **now** and it is kept under the PLC's number.
2. A unit finishes: the PLC writes a row in its DryRun custom log -> `DryRunLogToHive.RowReceived` -> `DryRun.UnitFinished(barcode)`. It finds the number after the last `:` ("Trai1 : 7" = 7) and returns a `DryRunUnit`, or null (logged) when that number never entered.
3. `HiveUnitDataBuilder.BuildDryRunUnit(...)` -> `HiveService.SendUnit`.
4. `QualificationLog` writes the copy for ICT, when Remote Qualification is ON.

A dry run unit the gateway does not confirm causes no downtime. `PlcUnitDoneWatcher` sends nothing while the dry run is on. The dry run is always off after a restart. Switch it on while the machine is empty.

## 16. Settings and files

**App.config**

| Key | Value today | Meaning |
|---|---|---|
| `HiveEnabled` | true | first value; the HIVE Control tab's saved choice wins |
| `HiveGatewayUrl` | http://localhost:5193 | the gateway. **This is this PC, a test address; set the real one on the line** |
| `HiveMachineType` | disp_ab | also decides which sub-sequences are allowed |
| `HiveSequence` | 0 | sequence number of the whole machine |
| `HiveStateFile` | C:\Hive\LatestHiveState.ini | last state HIVE accepted |
| `HivePendingFile` | blank | blank = `HivePending.json` beside the state file |
| `HiveLimitsVersion` | TEL_1.0.0.0_261227_DRY | `limits_version` |
| `HiveUnitTimeoutMs`, `HiveUnitAttempts` | 2000, 3 | unit upload |
| `HiveHashCheckOnMesError` | downtime | `ignore` = no downtime when MES does not answer |
| `HiveNgScope`, `HiveNgConsecutiveLimit`, `HiveNgTotalLimit` | gantry, 3, 5 | NG rule |
| `MesUrl` | blank | **blank = every MES check is skipped** |
| `MesStateUrl`, `MesMachineName`, `MesLineName` | blank | machine state report to MES |
| `UnitImageFolder`, `UnitImageZipFolder` | blank | picture zip; blank = off |
| `ValveSnCheckMinutes` | 5 | valve serial check |
| `EarlyWarningClose` | card | or `confirm` |
| `HiveDryRunSiCode`, `DryRunFixtureId`, `DryRunFailureCode`, `DryRunDummyValues`, `DryRunBlobFile` | TEAL, TEST151551, blank, True, a path | dry run only |
| `AlarmPopupCloseLevel`, `AlarmPopupClosable` | 1, true | alarm pop-up |

**PLC names** (`PlcSymbols.json`; the machine uses the copy in `C:\TEAL\Data`)

| Entry | Today |
|---|---|
| `Status.MachineState` | `GVL_Module.eStationState` |
| `Status.UnitEntered` | `Scanning_Dry.i` (counter; counts in the dry run only) |
| `Status.UnitDoneCount`, `Status.UnitDoneSerial`, all of `UnitRecord` | **blank: no production unit is sent yet** |
| `Sequences` 10 / 21 / 22 | modules none / 11 / 12; `Disabled` = `BypassVariables.Maintenance_Station_1` and `_2` for 21 and 22 |
| all of `Process` | **blank: the PLC gets no stop request, NG signal or buzzer** |

**Files**

| File | Content |
|---|---|
| `C:\TEAL\Data\HiveErrorCodes.csv` | PLC alarm code to HIVE code. Columns `PlcCode,HiveCode,ErrorMessage,ErrorDetail,Severity,StopsMachine,PlcErrorType` |
| `C:\TEAL\Data\Settings\HiveControl.json` | HIVE on/off and who switched it off |
| `C:\TEAL\Data\Settings\NgStatistics.json` | NG counts |
| `C:\Hive\LatestHiveState.ini` | `sequence_N=state` |
| HIVE log folder `\MachineState\yyyyMMdd.log` | every state message with the answer |
| HIVE log folder `\MachineData\yyyyMMdd\hour_HH.log`, `\MachineError\...` | unit and error messages with the answer |
| HIVE log folder `\Remote Qualification\...` | the copy for ICT |

The HIVE log folder is the station profile's `HiveLogPath`, or `C:\TEAL_Log_Data\HIVE` when blank.

## 17. How to change things

**Add or change an alarm's HIVE code.** Edit `C:\TEAL\Data\HiveErrorCodes.csv` on the machine and restart. Also edit `Nova.Wpf.App\Data\HiveErrorCodes.csv` for new machines: the shipped file is never copied over an existing one.

**Add a key to the unit message.**
1. A plain PLC number: add it to `Parameters` in `PlcSymbols.json` under the HIVE key. No code needed.
2. Anything else: add it in the matching `Add...` method of `HiveUnitDataBuilder`. Text goes in `unit.Serials`, numbers in `unit.Data`.
3. A limit: add a row with the same name in Config > Spec Limits (Production).

**Add a key to the state message.** Edit `HivePayload.MachineState`. If the value comes from outside, add a property to `HiveStateChange` or `HiveSettings` and fill it in `HiveService.OnStateChanged` or `BuildHiveSettings`.

**Raise a new downtime from the HMI.** Call `HiveService.ReportFault` (section 10). Do not call the state machine directly: you would lose the log, the manual-mode check and the stop request.

**Add a planned downtime code.** Add it to `PlannedDowntimeReason.All`. If it needs steps, add the code to `HasProcedure` and `Run` in `PlannedDowntimeProcedures` and write a method that returns a `ProcedureOutcome`.

**Change when HIVE goes Running, Idle or Down.** Only in `HiveStateMachine`. To bring back the 90 second rule, uncomment the lines in `CheckIdle`, and check that Running is not lost while the PLC is in auto with no unit counter.

**React to a state change.** Write a class like `NozzleHealthGuard`: take `HiveService` in the constructor, subscribe in `Start()`, unsubscribe in `Dispose()`, register it in `ConfigureServices` and call `Start()` in `OnStartup` **after** `hiveService.Start()`. Move slow work into `Task.Run`.

**Connect the finished-unit signals.** Fill `Status.UnitDoneCount`, `Status.UnitDoneSerial`, `UnitRecord.Pass` and `UnitRecord.CycleTime` in `C:\TEAL\Data\PlcSymbols.json`. The PLC must hold the values until the next unit.

## 18. Troubleshooting

| Problem | Look at |
|---|---|
| Nothing arrives at HIVE | HIVE Control tab on? Then the HIVE log: every message has its answer. "no answer: ..." = network or `HiveGatewayUrl` |
| HIVE stays in downtime after RESET | Correct behaviour. An operator must choose Running with a badge |
| Chip shows disconnected | HIVE switched off, gateway not reachable (`HiveLinkStatus`, every 30 s), or manual mode |
| No alarm pop-up | HIVE switched off, manual mode, or an alarm of a sequence that is already degraded |
| Wrong error code | The alarm's code is not in `C:\TEAL\Data\HiveErrorCodes.csv` |
| Downtime `X03IPOO-01` | The unit was not confirmed. See `MachineData\yyyyMMdd\hour_HH.log` |
| Message disappears from the queue | A 4xx answer. The JSON and reason are in the error log |
| Every downtime is sent for all sequences | `Sequences` is missing in `C:\TEAL\Data\PlcSymbols.json`. Copy it from the shipped file |
| Dry run cannot be enabled | The tab shows the text from `DryRun.WhyItCannotStart()` |
| HIVE never goes Idle | See the note in section 5 |

## 19. Known gaps on 2026-12-28

1. No production unit is sent: the PLC names for finished units are blank. Only the dry run sends units.
2. No `Process` name is mapped, so a downtime the HMI raises **does not stop the machine**.
3. The 90 second idle rule is commented out while the texts still mention it.
4. `last_dispense_rate_...` is no longer sent once weighing is mapped.
5. If the PLC does not map `R2`, the value is "not a number" and goes to HIVE that way. Leave the key out in `AddGlueFigures` before mapping `W` and `B` without `R2`.
6. When this SOP was written, `C:\TEAL\Data\PlcSymbols.json` on the development PC had no `Sequences` section.

---

# Part B - Every class and method

Taken from the source code. "Calls" lists the methods of this area each method uses; "Raises" lists the events. A method without a "Returns" line returns what its signature says. Text after the dash is the comment in the code, which can be older than the code: where Part A differs, Part A was checked against the code.

#### File `Nova.Alarm/AlarmMonitor.cs`

**class `AlarmMonitor`** - Listens to the PLC's alarm list and keeps the HMI's alarms up to date. Every time the PLC sends its alarm list (`PlcAlarmReader` subscribes to it): compare it with the alarms we already know (`AlarmTracker`); tell the screens and HIVE; save started and ended alarms to the [Alarms] table (`IAlarmHistoryRepository`, Master.Repository); Registered as `IActiveAlarmService`, so the alarm bell follows it. The lists are handled one at a time, in the order they arrived, on a worker thread rather than the ADS thread. The database writes are done after that, in the same order, on a queue of their own, so a slow or unreachable database holds up neither the PLC connection nor the alarm pop-up. Start and end times are the PLC's time stamp on the list, so they are accurate to the 100 ms the PLC checks the list at.

- event `EventHandler<IReadOnlyList<ActiveAlarmSnapshot>> ActiveAlarmsChanged` - Raised on the UI thread when the list of active alarms changes.
- event `EventHandler<AlarmRecord> AlarmStarted` - Raised on a worker thread when an alarm starts (for HIVE reporting).
- event `EventHandler<AlarmRecord> AlarmEnded` - Raised on a worker thread when an alarm ends (for HIVE reporting).
- `public AlarmMonitor(PlcAlarmReader plc, IAlarmHistoryRepository database)`
- `public IReadOnlyList<ActiveAlarmSnapshot> GetActiveAlarms()`
- `public void Start()`
  - Calls: `Queue`, `_plc.Start`
- `public void Stop()`
  - Calls: `_plc.Stop`
- `public void Dispose()`
  - Calls: `Stop`, `_plc.Dispose`
- `private void OnPlcAlarmsChanged(object sender, PlcAlarmList list)` - The PLC sent its alarm list. This is the ADS thread, so the work is only queued. If the PLC cannot be reached no lists arrive, and every alarm stays as it is until the PLC is back.
  - Calls: `Queue`, `CheckAlarms`
- `private void Queue(Action work)` - Runs the work after everything queued before it, on a worker thread.
  - Calls: `Run`
- `private static void Run(Action work)`
  - Calls: `LogError`
- `private void QueueSave(Action save)` - Runs the database work after every save queued before it, on a worker thread.
  - Calls: `Run`
- `private void CheckAlarms(PlcAlarmList list)`
  - Calls: `_tracker.Compare`, `PublishActiveAlarms`, `WriteAlarmLog`, `QueueSave`, `SaveStart`, `SaveEnd`
  - Raises: `AlarmStarted`, `AlarmEnded`
- `private void LoadOpenAlarms()`
  - Calls: `_tracker.AddOpenAlarms`, `PublishActiveAlarms`, `LogError`
- `private void SaveStart(AlarmRecord alarm)`
  - Calls: `LogError`
- `private void SaveEnd(AlarmRecord alarm)`
  - Calls: `LogError`
- `private void PublishActiveAlarms()` - Updates the active-alarm list and tells the screens, newest alarm first.
  - Calls: `_uiThread.Post`, `RaiseActiveAlarmsChanged`
- `private void RaiseActiveAlarmsChanged(IReadOnlyList<ActiveAlarmSnapshot> snapshots)`
  - Calls: `LogError`
  - Raises: `ActiveAlarmsChanged`
- `private static void WriteAlarmLog(string state, AlarmRecord alarm)` - One row in the alarm CSV (`C:\TEAL_Log_Data\AlarmLog`): AlarmCode,AlarmDescription,Time,Shift. For an AlarmError, Logger.WriteLog writes only its stationName (the code here) and errorMessage (the description), and adds the time and shift itself; moduleName and message are not written. It never throws.
- `private static void LogError(string message, Exception ex)`

#### File `Nova.Alarm/AlarmRecord.cs`

**class `AlarmRecord`** - One alarm the HMI is tracking: what it is, when it started and when it ended. This is also one row of the [Alarms] table.

- property `string ErrorCode`
- property `string ErrorType`
- property `string ErrorDetail`
- property `short Level` - 1 = MODULE (only its module stops), 2 = STATION (the whole machine stops), as the PLC reported it; 0 for an alarm read back from the database, which does not keep it.
- property `short ModuleNo` - The PLC module that raised the alarm; 0 = no module, or not known.
- property `DateTime StartTime`
- property `DateTime? EndTime` - Empty while the alarm is still active.
- property `int DatabaseId` - ID of the alarm's row in [Alarms]; 0 when it has not been saved yet.
- `public bool Matches(PlcAlarm plcAlarm)` - True when the PLC entry is this same alarm.

#### File `Nova.Alarm/AlarmTracker.cs`

**class `AlarmTracker`** - Works out when alarms start and end, by comparing the PLC's alarm list with the list of alarms we are already tracking: in the PLC list, not in ours - the alarm has just started; in our list, not in the PLC list - the alarm was reset, it has just ended; No PLC, database or screen code in here, so this logic can be read on its own.

- property `List<AlarmRecord> ActiveAlarms` - The alarms that are active right now.
- `public void AddOpenAlarms(IEnumerable<AlarmRecord> openAlarms)` - Puts back alarms that were still active when the HMI last closed. The next `Compare` ends the ones the PLC no longer has.
- `public AlarmChanges Compare(List<PlcAlarm> plcAlarms, DateTime now)` - Compares the PLC's current alarm list with ours and returns what changed.
  - Calls: `alarm.Matches`

**class `AlarmChanges`** - What one `AlarmTracker.Compare` found.

- property `List<AlarmRecord> Started`
- property `List<AlarmRecord> Ended`
- property `bool HasChanges`

#### File `Nova.Alarm/IPlcConnection.cs`

**interface `IPlcConnection`** - The one ADS connection to the PLC that the whole HMI shares - the Beckhoff library's TwincatCard, wrapped by Nova.Wpf.App's TwincatPlcConnection. Declared here because Nova.Alarm is the lowest project that talks to the PLC: the alarm and HIVE readers cannot reference the app, which references them. The connection belongs to whoever created it: users subscribe and read through it, but never connect it, disconnect it or dispose it.

#### File `Nova.Alarm/PlcAlarm.cs`

**class `PlcAlarm`** - One entry of the PLC's alarm list, exactly as the PLC reports it (ST_Alarms in GVL_Alarm.fbAlarmManager.aAlarms).

- property `string StationName`
- property `string ComponentName`
- property `string ErrorCode`
- property `string ErrorType`
- property `string ErrorDescription`
- property `short Level` - 1 = MODULE (only its module stops), 2 = STATION (the whole machine stops).
- property `short ModuleNo` - Module of the component that raised the alarm, 0 = no module.
- property `bool IsEmpty` - The PLC marks a free slot with an empty component name and error code.
- property `string ErrorDetail` - The text saved as the alarm's detail, e.g. "MACHINE / ESTOP_FRONT : EMERGENCY_PRESSED".

#### File `Nova.Alarm/PlcAlarmReader.cs`

**class `PlcAlarmReader`** - Subscribes to the PLC's alarm list over ADS: GVL_Alarm.fbAlarmManager.aAlarms, which is an ARRAY[1..MAX_ALARMS] OF ST_Alarms. The PLC sends the whole list every time it changes, so the HMI never has to ask for it. The subscription is two ADS notifications: the alarm list - the PLC checks it every 100 ms and sends it only when it changed; the PLC's run state - so the HMI knows when the PLC stops and the subscription is lost; A new PLC program or the PLC leaving Run throws its notifications away. Then, or when the PLC cannot be reached, the HMI subscribes again every 5 seconds until the PLC is back in Run. That retry is the only timer here, and it only runs while there is no subscription. Both notifications go over the HMI's one shared ADS connection (`IPlcConnection`), which this reader uses but does not own. Each list arrives as raw bytes and is cut into entries using the layout below. The layout is ST_Alarms as the PLC compiles it (see alarm.tmc in the PLC project). If ST_Alarms changes in the PLC, update the numbers below to match.

- property `string AlarmListSymbol` - Where the PLC's alarm list is (the HMI's symbol map: Alarms.List).
- event `EventHandler<PlcAlarmList> AlarmsChanged` - Raised with the alarms in the PLC's list every time the list changes, and once after each subscribe. Raised on the ADS thread, so handlers must be quick.
- `public PlcAlarmReader(IPlcConnection plc)`
- `public PlcAlarmReader(IPlcConnection plc, string alarmListSymbol)`
- `public void Start()`
  - Calls: `QueueSubscribe`
- `public void Stop()`
  - Calls: `StopRetry`, `Unsubscribe`
- `public void Dispose()` - The connection is shared and belongs to its creator, so it is left open.
  - Calls: `Stop`
- `private void QueueSubscribe()` - Subscribes on a worker thread. Several requests close together run once.
  - Calls: `Subscribe`
- `private void Subscribe()` - Subscribes to the alarm list and the PLC state, dropping the old subscription first. If the PLC is not there or not in Run, tries again in 5 seconds.
  - Calls: `StopRetry`, `Unsubscribe`, `ReadEntryCount`, `LogError`
- `private void Unsubscribe()` - Drops the current subscription, if there is one.
- `private void StopRetry()`
  - Calls: `_retry.Dispose`
- `private void OnAdsNotification(object sender, AdsNotificationEventArgs e)` - A notification arrived. This runs on the ADS thread: no locks and no ADS calls in here, or the connection can deadlock - anything that needs the PLC is queued.
  - Calls: `OnPlcState`, `OnAlarmList`, `LogError`
- `private void OnPlcState(AdsNotificationEventArgs e)`
  - Calls: `QueueSubscribe`
- `private void OnAlarmList(Subscription subscription, AdsNotificationEventArgs e)`
  - Calls: `QueueSubscribe`, `ReadAlarms`
  - Raises: `AlarmsChanged`
- `private void OnNotificationsInvalidated(object sender, AdsNotificationsInvalidatedEventArgs e)` - The PLC dropped some notifications - usually a new PLC program. Subscribe again.
  - Calls: `QueueSubscribe`
- `private int ReadEntryCount(AdsClient client)` - Number of entries in the PLC array (MAX_ALARMS), worked out from the array's size. Also catches the common mistake of ST_Alarms being changed in the PLC but not here.
- `private static List<PlcAlarm> ReadAlarms(byte[] data, int entryCount)` - Cuts the raw list into entries, leaving out the empty slots.
  - Calls: `ReadEntry`
- `private static PlcAlarm ReadEntry(byte[] data, int start)`
  - Calls: `ReadString`
- `private static string ReadString(byte[] data, int start, int size)` - Reads a PLC STRING: the text runs up to the first zero byte.
- `private static void LogError(string message, Exception ex)`

**class `Subscription`** - One subscription: its two notification handles, and the tags that tell its notifications apart from each other and from an older subscription's.

**class `PlcAlarmList`** - The PLC's alarm list at one moment, as one notification delivered it.

- `public PlcAlarmList(List<PlcAlarm> alarms, DateTime time)`
- property `List<PlcAlarm> Alarms` - The alarms in the list, empty slots left out.
- property `DateTime Time` - When the PLC saw the list like this.

#### File `Nova.Alarm/PlcSubscriptions.cs`

**class `PlcSubscriptions`** - Every live status the HMI shows from the PLC, as ADS notifications on the shared connection. A reader says which PLC symbols it needs - for the life of the HMI with `Watch`, or only while a screen shows them with `Follow` - and this subscribes them, keeps the last value the PLC pushed, and says when one changes. Nothing polls the PLC for status: a reader takes the values held here, so it is safe on any thread and never waits on the PLC. Declared here, in the lowest project that talks to the PLC, so HIVE can use it too. A symbol is subscribed while anything follows it: the first follower subscribes it, the last one to let go drops it and its value. Only that one notification is added or deleted - the others, and their values, carry on. Same lifecycle as Nova.Alarm's PlcAlarmReader: subscribed on a worker thread, and subscribed again - every 5 seconds until it works - when the PLC leaves Run, drops the notifications (a new PLC program, an online change) or the connection goes. While there is no subscription `IsLive` is false and no values are held, so the screens say the PLC is not there instead of showing the last values as current. A symbol the PLC does not declare is logged once and left out; the others still run. A symbol followed by several readers (a sensor two devices read) is subscribed once.

- `public PlcSubscriptions(IPlcConnection plc)`
- event `EventHandler<string> ValueChanged` - A value the PLC pushed, with the symbol it belongs to. Raised on the ADS thread: handlers must be quick, must not take locks the ADS thread could wait on, and must not call the PLC.
- event `EventHandler LiveChanged` - `IsLive` changed. Raised on the ADS or a worker thread.
- property `bool IsLive` - True while subscribed with the PLC in Run - the values held are current.
- property `string NotLiveReason` - Why nothing is live - "PLC not connected", "PLC not in Run" - or null while live.
- property `string Address`
- `public void Watch(string symbol, Type type)` - Follows a symbol for as long as the HMI runs - status that is needed whatever is on screen, such as the HIVE machine state. `type` is how the PLC value is read: bool for BOOL, double for LREAL, uint for UDINT, or a struct laid out byte for byte like the PLC's. An empty symbol is ignored, so callers can pass optional ones.
  - Calls: `Add`
- `public void Watch(string symbol, Type type, TimeSpan checkEvery)` - `Watch(string, Type)`, with the PLC checking the value for a change every `checkEvery` instead of every 100 ms - for a value the PLC can change several times in 100 ms, where each change matters (a sequence's log). Only a change that lasts at least that long is seen. A symbol something already follows keeps the check it was first subscribed with.
  - Calls: `Add`
- `public IDisposable Follow(IEnumerable<KeyValuePair<string, Type>> symbols)` - Follows the symbols until the returned handle is disposed - status only needed while a screen shows it. Each call counts: a symbol stays subscribed while any handle following it is open. Quick on the UI thread: the subscribing is done on a worker thread, and the values arrive once it is. Empty symbols are ignored.
  - Calls: `Add`
- `public bool IsFollowed(string symbol)` - True while something follows the symbol.
- `public bool TryGet<T>(string symbol, out T value)` - The last value the PLC pushed for the symbol. False while not live, while no one follows it, before the first value, or when the symbol could not be subscribed.
- `public T Get<T>(string symbol, T fallback = default(T))` - The value, or `fallback` when there is none.
  - Calls: `TryGet`
- `public bool IsMissing(string symbol)` - True when the symbol could not be subscribed - the PLC does not declare it, or its size is wrong.
- `public void Start()`
  - Calls: `QueueSubscribe`
- `public void Stop()`
  - Calls: `StopRetry`, `Unsubscribe`
- `public void Dispose()` - The connection belongs to whoever created it, so it is left open.
  - Calls: `Stop`
- `private void Add(IEnumerable<KeyValuePair<string, Type>> symbols, NotificationSettings settings)` - Counts a follower for each symbol, and subscribes the ones nothing followed before.
  - Calls: `QueueSync`
- `private void Release(IEnumerable<KeyValuePair<string, Type>> symbols)` - Takes a follower off each symbol, and drops the ones nothing follows any more.
  - Calls: `QueueSync`
- `private List<KeyValuePair<string, Wanted>> WantedNow()`
- `private void QueueSubscribe()` - Subscribes on a worker thread. Several requests close together run once.
  - Calls: `Subscribe`
- `private void QueueSync()` - Brings the subscription in line with what is followed, on a worker thread. Several requests close together run once.
  - Calls: `Sync`
- `private void Subscribe()` - Subscribes every followed symbol and the PLC state, dropping the old subscription first. If the PLC is not there or not in Run, tries again in 5 seconds.
  - Calls: `StopRetry`, `Unsubscribe`, `WantedNow`, `SubscribeSymbol`, `PlcIsRunning`, `ReportMissing`, `SetLive`, `LogError`
- `private void Sync()` - Subscribes the symbols followed since the last subscribe or sync, and drops the ones nothing follows any more. Everything else is left as it is. With no subscription there is nothing to change: the next subscribe takes in whatever is followed by then.
  - Calls: `WantedNow`, `SubscribeSymbol`, `QueueSubscribe`, `PlcIsRunning`, `ReportMissing`
- `private string SubscribeSymbol(AdsClient client, Generation generation, string symbol, Wanted wanted)` - Subscribes one symbol. Returns why it could not, or null once it is subscribed.
- `private bool PlcIsRunning()`
  - Calls: `Client.ReadState`
- `private void ReportMissing(Dictionary<string, string> missing)` - Logs symbols that could not be subscribed, each once for the life of the HMI.
- `private void Unsubscribe(string reason)` - Drops the current subscription and every value, and marks nothing live.
  - Calls: `SetLive`, `LogError`
- `private void SetLive(string notLiveReason)`
  - Calls: `LogError`
  - Raises: `LiveChanged`
- `private void StopRetry()`
  - Calls: `_retry.Dispose`
- `private void OnAdsNotification(object sender, AdsNotificationExEventArgs e)` - A notification arrived. This runs on the ADS thread and the connection is shared: no locks and no ADS calls in here, or the connection can deadlock - anything that needs the PLC is queued.
  - Calls: `SetLive`, `QueueSubscribe`, `LogError`
  - Raises: `ValueChanged`
- `private void OnNotificationsInvalidated(object sender, AdsNotificationsInvalidatedEventArgs e)` - The PLC dropped some notifications - usually a new PLC program. Subscribe again.
  - Calls: `QueueSubscribe`
- `private static void LogError(string message, Exception ex)`

**class `Wanted`** - A followed symbol: how its value is read, how often the PLC checks it, and how many followers it has.

- `public Wanted(Type type, NotificationSettings settings)`
- property `Type Type`
- property `NotificationSettings Settings`

**class `Generation`** - One subscription: the PLC-state notification, and the notification of each symbol subscribed.

**class `SymbolTag`** - User data of one symbol's notification: which symbol, which subscription it belongs to, and the last value the PLC pushed for it.

- `public SymbolTag(Generation generation, string symbol)`
- property `Generation Generation`
- property `string Symbol`

**class `Following`** - One `Follow` call; disposing it lets go of its symbols, once.

- `public Following(PlcSubscriptions owner, List<KeyValuePair<string, Type>> symbols)`
- `public void Dispose()`

#### File `Nova.Hive/Audits/AuditSession.cs`

**class `AuditSession`** - An audit run in planned downtime: LAD (PD-11, slides 68-70), CCD repeatability testing (PD-13, slide 72; S3.4 V3.0) or dispensing pose calibration (PD-14, slide 74; S3.5 V3.0). Every unit tested in the run carries the LAD keys in its machine_data: `"audit": true, "Mode": 1|2|3, "Operator_ID": 1|2|3, "TestSeriesID": yyyyMMddHHmmss` (CPK = 1, GRR = 2, SCS = 3; GRR uses Operator_ID 1 to 3). TestSeriesID is taken when the run starts, so it is new for every planned downtime.

- `public AuditSession(string code, string analysis, string repeatability, DateTime started)`
- property `string Code` - PD-11, PD-13 or PD-14.
- property `string Analysis` - CPK, GRR or SCS.
- property `string Repeatability` - PD-13 only: static, dynamic_1 or dynamic_2.
- property `int TestNumber` - PD-13: which test the captures belong to - 1 static, 2 dynamic (CCD held static), 3 dynamic (UC held static). The key is `{gantry}_delta_{x|y}_test{n}`.
- property `string TestSn` - The test SN scanned when the run was started (PD-14: "Scanning SN"); null when none was.
- property `int Mode` - Mode key: CPK 1, GRR 2, SCS 3.
- property `int OperatorIndex` - Operator_ID: 1, 2 or 3 for GRR; always 1 otherwise.
- property `long TestSeriesId`
- property `int UnitsTested` - Units tested in the current round.
- property `int Round` - Counts up with every new round (continue, next operator), so a round's own data can start again.
- property `bool IsFinished` - True once the test was ended with Cancel: the machine stays in the planned downtime and no further unit is taken into this run. Another test needs Running and then the PD code again (S3.4, S3.5).
- property `string FailedBecause` - Why the run cannot be uploaded - a machine alarm during a pose calibration means "the calibration process needs to be restarted" (S3.5). Null while it is good.
- property `int UnitsPerRound` - Units in one round. LAD (slides 69-70): at least 32 for CPK, 10 x 3 for GRR (per operator), 10 for SCS. CCD repeatability (S3.4): 100 uploads for CPK and SCS; GRR 30 per operator, then 10 more as operator 3. Pose calibration (S3.5): one.
- property `bool HasNextOperator` - True for GRR while another operator is still to test.
- property `bool HasFinalTen` - CCD repeatability GRR: operator 3 has done the 30 and the last 10 are still to do.
- property `IDictionary<string, object> MachineDataKeys` - The keys every audit unit carries in machine_data.
- `public string Describe()`
- `internal bool CountUnit()` - Counts one unit; true when the round is complete.
- `internal void ContinueSameOperator()` - Another round with the same operator ("Continue test").
- `internal void NextOperator()` - GRR: the next operator (Operator_ID 2, then 3).
- `internal void StartFinalTen()` - CCD repeatability GRR: the last 10, still as operator 3.
- `internal void Finish()` - Cancel: the run takes no more units.
- `internal void Fail(string why)` - The run cannot be uploaded any more; the first reason is kept.

#### File `Nova.Hive/Audits/NgStatistics.cs`

**class `NgStatistics`** - "Machine down logic: 3x continuous or 5x discontinuous NG" (T6 V1, Option 1; DFM slide 32, error type P "Consecutive Error"). A unit's final NG counts one; the PLC's own retries do not reach the HMI.; An NG below the limits: pop-up and buzzer, the machine goes on (`Warning`).; `ConsecutiveLimit` NG in a row, or `TotalLimit` NG in total, puts the machine down: `HiveService.ReportFault` with `ErrorCode`, which also asks the PLC to stop after the unit in process.; A good unit ends the run of consecutive NG; it does not touch the total.; Counted: every NG unit the PLC reports (MES, vision, scanning, laser, value out of spec, recheck, positioning) and a unit HIVE's own check failed. Not counted: communication failures - a unit HIVE did not confirm is a downtime at once (`HiveService.UploadFailedCode`).; Nothing is counted while HIVE is in downtime or off (T6 rule 2.1: a failure while the machine is stopping "will be excluded from the statistical data"; debug and audit units are not production).; Per gantry for single-glue dispensing, per machine for dual glue (`PerGantry`).; The counts are kept in a small file so a restart does not clear them. They start again when HIVE leaves the downtime they raised - the operator has dealt with it. Until AME says otherwise (plan Q5) nothing else resets the total.

- `public NgStatistics(HiveService hive, string stateFile, bool perGantry, int consecutiveLimit, int totalLimit)`
  - Calls: `Read`
- property `bool PerGantry` - True counts each gantry on its own (single glue); false counts the machine (dual glue).
- property `int ConsecutiveLimit`
- property `int TotalLimit`
- event `EventHandler<string> Warning` - Raised, on a worker thread, for an NG that does not stop the machine, with what to tell the operator: pop-up and buzzer, production goes on.
- `public void Start()`
- `public void Dispose()`
- `public void UnitFinished(string serial, bool pass, int? station, string failureCode)` - One finished unit, with its final result. Call from the unit hand-off.
  - Calls: `Good`, `Ng`
- `private void OnUnitDataResult(object sender, HiveUnitResult result)` - A unit HIVE's own check failed counts as "Upload HIVE Data Error" (T6 error list 8).
  - Calls: `Ng`
- `private void Good(int? station)`
  - Calls: `ScopeOf`, `Save`
- `private void Ng(string serial, int? station, string why)`
  - Calls: `ScopeOf`, `ScopeName`, `Save`, `_hive.ReportFault`
  - Raises: `Warning`
- `private void OnStateChanged(object sender, int state)` - Leaving the downtime the counts raised starts them again.
  - Calls: `Save`
- `private string ScopeName(int? station)`
- `private Scope ScopeOf(int? station)`
  - Calls: `ScopeName`
- `private State Read()`
- `private void Save()` - Called under the lock.

**class `State`**

- property `Dictionary<string, Scope> Scopes`
- property `bool Tripped` - True while HIVE is in the downtime these counts raised.

**class `Scope`**

- property `int Consecutive`
- property `int Total`
- property `string LastSerial`
- property `List<string> Recent`

#### File `Nova.Hive/Audits/PlannedDowntimeProcedures.cs`

**class `ProcedureOutcome`** - What a procedure produced: who applies the downtime, and what HIVE is told.

- property `string OperatorId` - Internal badge UID.
- property `int? OperatorAccessLevel` - Verified integer access level (1-3) sent as HIVE u_id.
- property `HiveError Error` - The planned downtime error, with the procedure's detail.
- property `Action AfterApplied` - Runs once the state change was accepted, e.g. to start an audit run.

**class `PlannedDowntimeProcedures`** - The procedures behind the planned-downtime codes that have one (Audio SW DFM v5.4 S1.4 and S3): the operator is walked through them before the HIVE state changes, and what they record is kept in the consumables file. PD-02 Glue Change / PD-08 Material Replacement: scan the new glue / material SN (slide 37).; PD-04 Valve Change: re-badge, scan the new valve SN; MES gives the standard SN and the valve's usage (S3.1). On an MES error nothing is recorded and HIVE is not changed.; PD-12 Nozzle Change: scan the nozzle SN, then "To MES Check" links it to the gantry's valve and checks its health; OK only after MES says true (S3.3).; PD-11 LAD, PD-13 CCD Repeatability, PD-14 Dispensing Pose Calibration: choose the analysis (and the repeatability type), then the audit run starts (slides 68-74).; PD-15 Uploaded Hash Keys to MES: a Level 3 badge; the Hash Key tab then shows on the Setting page (slide 80).; With no MES configured the MES steps are skipped and written to the machine log, so a machine on a desk can still go through them; with MES configured, a refusal stops them.

- `public PlannedDowntimeProcedures(IAccessControlService access, IConsumableStore store, IMesClient mes, HiveService hive)`
- property `bool IsMesConfigured` - True when an MES address is configured: the machine is "with MES" (PD-05 is for non-MES runs only).
- `public static bool HasProcedure(string code)` - True when this code has its own procedure here.
- `public ProcedureOutcome Run(PlannedDowntimeReason reason)` - Runs the procedure; null when the operator cancelled or it could not finish.
  - Calls: `GlueChange`, `MaterialReplacement`, `ValveChange`, `NozzleChange`, `Audit`, `CcdRepeatability`, `HashKeys`
- `private ProcedureOutcome GlueChange(PlannedDowntimeReason reason)`
  - Calls: `NotAvailable`, `d.ValueOf`, `Outcome`
- `private ProcedureOutcome MaterialReplacement(PlannedDowntimeReason reason)`
  - Calls: `NotAvailable`, `Outcome`
- `private ProcedureOutcome ValveChange(PlannedDowntimeReason reason)`
  - Calls: `NotAvailable`, `Gantry`, `ValveInfo`, `CheckValveSn`, `RecordValveAsync`, `Outcome`
- `private static string CheckValveSn(GantryConsumables gantry, ValveModel model, string sn)` - S3.1.1: the scanned SN has to belong to the valve model chosen on the Setting page.
- `private async Task<string> RecordValveAsync(ProcedureDialog dialog)`
  - Calls: `Gantry`, `dialog.ValueOf`, `Field`
- `private ProcedureOutcome NozzleChange(PlannedDowntimeReason reason)`
  - Calls: `NotAvailable`, `Gantry`, `ModelOf`, `NozzleInfo`, `CheckNozzleAsync`, `d.ValueOf`, `Outcome`

**class `NozzleHealth`** - MAINTAIN_TIME and REMAINING_TIME of one GET_RUBBER_VALVE_STATUS answer, hours.

- property `bool Checked` - True when MES answered true and gave a remaining time.
- property `double? MaintainHours`
- property `double? RemainingHours`
- `private async Task<string> CheckNozzleAsync(ProcedureDialog dialog, NozzleHealth health)` - S3.3, in the spec's order: MES checks the nozzle and gives its health (GET_RUBBER_VALVE_STATUS), the valve fitted is confirmed to be the recorded one (the dialog's valve scan, or the configuration file for an internal SN), and only then is the nozzle linked to the valve (UPDATE_RUBBER_BODY_SN). OK is enabled only when MES returns true to both.
  - Calls: `Gantry`, `dialog.ValueOf`, `ModelOf`, `dialog.ShowMessage`, `NozzleStatusAsync`, `ReadHealth`
- `private Task<MesResult> NozzleStatusAsync(string gantryName, string nozzleSn)` - GET_RUBBER_VALVE_STATUS: RubberSn, Gate (Front / Back) and Station_Id.
- `private static void ReadHealth(string message, NozzleHealth health)` - "OK:CHECK_OK,MAINTAIN_TIME=168,REMAINING_TIME=75".
  - Calls: `Field`
- `public async Task<string> CheckChangedNozzlesAsync()` - The health check before the first unit after a nozzle change (S3.3 "MES check Nozzle / tunnel Health status data (Input of the first product)"): asks MES for every gantry whose nozzle was changed since the last check and records the answer.
  - Returns: Null when the machine may run; otherwise why not, with MES's own text.
  - Calls: `NozzleStatusAsync`, `ReadHealth`
- `private ProcedureOutcome CcdRepeatability(PlannedDowntimeReason reason)`
  - Calls: `ChoiceDialog.Ask`, `Audit`
- `private ProcedureOutcome Audit(PlannedDowntimeReason reason, string repeatability, AccessLevel minimumLevel)`
  - Calls: `ChoiceDialog.Ask`, `PoseCalibration`, `reason.ToError`, `_hive.StartAudit`
- `private ProcedureOutcome PoseCalibration(PlannedDowntimeReason reason, string analysis, AccessLevel minimumLevel)`
  - Calls: `dialog.ValueOf`, `reason.ToError`, `_hive.StartAudit`
- `private ProcedureOutcome HashKeys(PlannedDowntimeReason reason)`
  - Calls: `reason.ToError`, `MessageBox.Show`, `HiveText.T`
- `private ValveModel ModelOf(GantryConsumables gantry)`
- `private string ValveInfo(GantryConsumables gantry)`
  - Calls: `ModelOf`
- `private static string NozzleInfo(GantryConsumables gantry, ValveModel model)`
- `private GantryConsumables Gantry(string name)`
- `private static ProcedureOutcome Outcome(PlannedDowntimeReason reason, ProcedureDialog dialog, string detail)`
  - Calls: `reason.ToError`
- `private static ProcedureOutcome NotAvailable(PlannedDowntimeReason reason)`
  - Calls: `MessageBox.Show`, `HiveText.T`
- `private static string Field(string message, string name)` - "Units_Produced" out of "OK:Units_Produced=0,Valve_Cycles=0" (or "RubberBodySn=..." ).

#### File `Nova.Hive/Audits/RepeatabilityRun.cs`

**class `RepeatabilityDelta`** - The spread of the captures so far on one axis pair: what is uploaded for one capture.

- property `double DeltaX`
- property `double DeltaY`
- property `int Captures` - How many captures the deltas are over, this one included.

**class `RepeatabilityRun`** - The delta calculation of a CCD repeatability test (S3.4 PD-13 V3.0, "Delta calculation logic"), per gantry: 1st capture: only recorded, nothing is uploaded.; 2nd capture: delta_x and delta_y = max(1st, 2nd) - min(1st, 2nd).; n-th capture: max - min over all n captures.; So 100 uploads take 101 captures. A new round (continue, next operator) starts again.

- `public RepeatabilityDelta Add(string gantry, double x, double y)` - Takes one capture in. Null for a gantry's first capture; its deltas so far from then on.
- `public static string Key(string gantry, string axis, int test)` - The key of a delta: `front_delta_x_test1`.

**class `Extent`**

#### File `Nova.Hive/Dialogs/AlarmPopup.xaml.cs`

**class `AlarmPopup`** - The alarm pop-up of Audio SW DFM v5.4, slide 50. It shows the alarm that stopped the machine, offers a repair action and a replacement error detail, and can only be left by pressing Confirm and swiping a badge in `OperatorDialog`. There is no Close button.

- property `IAccessControlService CloseAccess` - Checks the closing badge; null accepts any badge from the reader.
- property `AccessLevel CloseLevel` - The lowest level whose badge may close the pop-up (Level 1 = any operator).
- property `bool Closable` - True shows the X in the title bar and lets the pop-up be closed without Confirm (nothing is reported to HIVE then); false (default) has no X and the pop-up can only be left with Confirm and a badge.
- property `Visibility CloseButtonVisibility` - What the X button's Visibility is bound to: Visible when closable, else Collapsed.
- `public AlarmPopup(string startTime, string errorCode, string errorMessage, string errorDetail, string shownMessage = null, string shownDetail = null)`
- property `string ErrorDetail` - The detail to report: what the operator typed under Options, or the defined detail when they typed nothing.
- property `string RepairActionCode` - The chosen repair action, e.g. "-09", or an empty string.
- property `string OperatorId` - The badge that was swiped in the operator dialog (internal identity only).
- property `int? OperatorAccessLevel` - Verified integer access level (1-3) of the operator who closed the pop-up.
- property `bool IsMuted` - True once the operator pressed Mute. Wire this to the buzzer output.
- `private void ChangeDetailBox_TextChanged(object sender, TextChangedEventArgs e)`
- `private void MuteButton_Click(object sender, RoutedEventArgs e)`
- `private void ConfirmButton_Click(object sender, RoutedEventArgs e)` - Slide 50: "Once confirm window is clicked, pop up window for card scan". The alarm window only closes when that dialog comes back with a badge.
- `private void CloseButton_Click(object sender, RoutedEventArgs e)`
- `protected override void OnClosing(CancelEventArgs e)` - The window stays on the screen until a badge has been swiped, unless it is closable.
  - Calls: `base.OnClosing`

**class `RepairAction`** - One repair action of the DFM's list, shown in the Options drop-down.

- `public RepairAction(string label, string code)`
- property `string Label`
- property `string Code` - What is added to the error code, e.g. "-09". Empty when none was chosen.
- property `static IReadOnlyList<RepairAction> All` - The repair actions of Audio SW DFM v5.4 slide 35, in its order.

#### File `Nova.Hive/Dialogs/AlarmPopupHost.cs`

**class `AlarmPopupHost`** - Opens the alarm pop-up when an alarm arrives (Audio SW DFM v5.4, slide 50): the pop-up appears, the GUI switches to the Alarm page behind it, and the pop-up stays there until the operator swipes a badge. The badge and the confirmed wording then go to HIVE. Pop-ups are only raised while HIVE is enabled (`HiveSettings.Enabled`: App.config HiveEnabled, or the HIVE Control tab), and only for the alarms HIVE takes in (`HiveService.AlarmReported`) - none while the PLC is in manual; one still active when it leaves manual pops up then. Every alarm gets its own pop-up: alarms that arrive while one is open are queued and shown one after another. The pop-up has no Close button unless App.config AlarmPopupClosable is true; otherwise it only goes away with Confirm and a badge.

- `public AlarmPopupHost(HiveService hive, INavigationService navigation = null, IAccessControlService access = null, AccessLevel closeLevel = AccessLevel.Level1, bool closable = false)`
- `public void Start()`
- `public void Stop()`
- `public void Dispose()`
  - Calls: `Stop`
- `private void OnAlarmStarted(object sender, AlarmRecord alarm)`
  - Calls: `Enqueue`
- `private void Enqueue(AlarmRecord alarm)`
  - Calls: `_pending.Enqueue`, `Show`
- `private void Show(AlarmRecord alarm)`
  - Calls: `_hive.ErrorFor`, `ShowAlarmPage`, `_hive.AlarmAcknowledged`
- `private void ShowAlarmPage()` - Switches the GUI to the Alarm page, behind the pop-up.

#### File `Nova.Hive/Dialogs/BadgePrompt.cs`

**class `BadgePrompt`** - `IBadgePrompt` over `OperatorDialog`: the badge is read by `CardScan` and checked against the access list before OK is enabled.

- `public BadgePrompt(IAccessControlService access, IAppSession session)`
- `public AccessCheckResult RequestBadge(string header, AccessLevel minimumLevel)`
  - Calls: `Show`
- `public AccessCheckResult RequestSecondApproval(string header)`
  - Calls: `Show`
- `private AccessCheckResult Show(string header, AccessLevel minimumLevel, Func<AccessCheckResult, string> extraCheck, string prompt, bool approver)`

#### File `Nova.Hive/Dialogs/CardScan.cs`

**class `CardScan`** - The input rules of Audio SW DFM v5.4 slide 37 for a badge (Operator_ID) or a scanned SN: it must come from the reader in one burst of at most 200 ms, its length must be nominal, and the Control key and the right mouse button are disabled so nothing can be pasted in. A scan that breaks a rule is thrown away. Readers on this machine are keyboard-wedge devices: they type the characters as fast keystrokes and finish with Enter. Feed every character to `Add` and call `Finish` on Enter.

- property `static int MinimumLength` - Nominal badge UID length. The WPF host sets these at startup from App.config (BadgeUidLength). The defaults accept any badge the sample access file holds.
- property `static int MaximumLength`
- `public CardScan()` - A badge scan, with the badge lengths above.
- `private CardScan(int minimumLength, int maximumLength)`
- `public static CardScan ForSerialNumber(int minimumLength, int maximumLength)` - A scanned SN (glue, valve, nozzle, material - slide 37): the same 200 ms and no-typing rules, but every printable character counts ("+", "-", "_" are part of an SN) and the nominal length is the SN's own.
- `public void Add(string text)` - Takes characters the reader typed. Only letters and digits belong to a UID.
- `public string Finish(out string refused)` - Enter was pressed. Returns the scanned value, or null with the reason in `refused` (null too when nothing was scanned at all). The buffer is cleared either way - slide 37: "Software delete the character string".
  - Calls: `Clear`
- `public void Clear()`
- `public static void BlockManualEntry(UIElement target)` - Slide 37: "Software disables the keyboard Control key and the mouse right button" on the element the reader types into, so nothing can be pasted in and there is no context menu. Handled events are caught too, so a TextBox cannot act on them first.
- `private static void BlockControlKey(object sender, KeyEventArgs e)`
- `private static void BlockRightButton(object sender, MouseButtonEventArgs e)`

#### File `Nova.Hive/Dialogs/ChoiceDialog.xaml.cs`

**class `Choice`** - One option of a `ChoiceDialog`, pre-selected when `IsDefault`.

- `public Choice(string label, bool isDefault = false)`
- property `string Label`
- property `bool IsDefault`

**class `ChoiceDialog`** - Picks one option from a closed list, e.g. CPK / GRR / SCS (slides 68-74).

- `public ChoiceDialog(string header, string message, IEnumerable<Choice> choices)`
  - Calls: `HiveText.T`
- property `int SelectedIndex` - The chosen option's position, or -1.
- property `string SelectedLabel`
- `public static int Ask(string header, string message, params Choice[] choices)` - Shows the dialog over the main window; the chosen index, or -1 when cancelled.
- `private void OkButton_Click(object sender, RoutedEventArgs e)`
- `private void CancelButton_Click(object sender, RoutedEventArgs e)`

#### File `Nova.Hive/Dialogs/HiveStateDialog.xaml.cs`

**enum `HiveStateChoice`** - What the operator picked in `HiveStateDialog`.

**class `HiveStateDialog`** - The state options the HIVE chip opens - Audio SW DFM v5.4, slide 49. Level 2/3 only, and the state is not applied until the operator has badged in.

- `public HiveStateDialog(string currentState, string runningBlocked, string plannedBlocked, string manualBlocked)`
  - Calls: `HiveText.T`, `Configure`
- property `HiveStateChoice Choice`
- `private static void Configure(Button button, TextBlock note, string blockedBecause)`
  - Calls: `HiveText.T`
- `private void Running_Click(object sender, RoutedEventArgs e)`
  - Calls: `Pick`
- `private void PlannedDowntime_Click(object sender, RoutedEventArgs e)`
  - Calls: `Pick`
- `private void ManualDowntime_Click(object sender, RoutedEventArgs e)`
  - Calls: `Pick`
- `private void Cancel_Click(object sender, RoutedEventArgs e)`
- `private void Pick(HiveStateChoice choice)`

#### File `Nova.Hive/Dialogs/HiveStatePrompt.cs`

**class `HiveStatePrompt`** - The HIVE chip's pop-ups: the state options of Audio SW DFM v5.4 slide 49, the planned downtime reasons behind them, and the badge dialog that has to come last - "Changing state requires OSS re-badge in before applying state change".

- event `EventHandler<HiveState> StateChanged`
- `public HiveStatePrompt(HiveService hive, IAccessControlService access = null, PlannedDowntimeProcedures procedures = null, IAppSession session = null, IManualDowntimeReasonProvider manualReasons = null)`
- `private void OnAuditUploadFailed(object sender, string message)` - S3.4 / S3.5: any gateway error but 1024 and 1025 on an audit unit is shown to the OSS.
  - Calls: `MessageBox.Show`, `HiveText.T`
- property `HiveState CurrentState` - The chip; HIVE disabled (grey, the bar not red) while the PLC is in manual.
- `public void ShowStateChange()` - Slide 49: state options, then a reason if planned, then the badge. Options the current state does not allow (slides 8, 9 and 31) are greyed out with the reason.
  - Calls: `MessageBox.Show`, `HiveText.T`, `PlannedOptions`, `_hive.CheckManualChange`, `ManualDowntimeProbe`, `DescribeCurrent`, `PlannedBlocked`, `AskForBadgeAndApply`, `SelectManualDowntimeReason`, `ShowPlannedDowntime`
- `public void RecordStopDowntime()` - Slide 47: the GUI Stop button records the operator before going down.
  - Calls: `_hive.StopPressed`, `StopButtonDowntime`
- `public void Dispose()`
- `private void OnAuditRoundComplete(object sender, AuditSession session)` - An audit round has its units (slides 69-70): continue, go to the next GRR operator, or leave the downtime.
  - Calls: `_hive.ContinueAudit`, `_hive.NextAuditOperator`, `_hive.StartAuditFinalTen`, `AskForBadgeAndApply`, `ChoiceDialog.Ask`, `session.Describe`, `_hive.FinishAudit`, `MessageBox.Show`, `HiveText.T`
- `private void OnDebugLimitReached(object sender, string message)` - Slides 7 and 31: the debug units are used up; the OSS has to switch to Running.
  - Calls: `MessageBox.Show`, `HiveText.T`, `ShowStateChange`
- `private void ShowPlannedDowntime(List<PlannedDowntimeOption> options)`
  - Calls: `PlannedDowntimeProcedures.HasProcedure`, `_procedures.Run`, `_hive.ChangeStateManually`, `MessageBox.Show`, `HiveText.T`, `AskForBadgeAndApply`, `reason.ToError`
- `private List<PlannedDowntimeOption> PlannedOptions()` - Every planned reason, with why it cannot be chosen from the current state.
  - Calls: `_hive.CheckManualChange`, `reason.ToError`
- `private static string PlannedBlocked(List<PlannedDowntimeOption> options)` - Why the Planned downtime button is greyed out: no reason in the list can be chosen.
- `private string DescribeCurrent()` - What HIVE is in now, with the downtime code - the line at the top of the options.
  - Calls: `HiveStateMachine.IsPlanned`
- `private void AskForBadgeAndApply(int state, string header, HiveError error, AccessLevel minimumLevel = AccessLevel.Level2)` - Nothing is applied until the badge is read: "No manual typing in of badge number allowed", and the badge is sent with the payload as u_id. Slide 49: the badge must be Level 2/3 in the access list.
  - Calls: `_hive.ChangeStateManually`, `MessageBox.Show`, `HiveText.T`
- `private HiveError SelectManualDowntimeReason()`
  - Calls: `MessageBox.Show`, `HiveText.T`, `_manualReasons.ToHiveError`
- `private static HiveError ManualDowntimeProbe()` - Non-PD probe object used solely to test whether Manual Downtime is allowed from the current HIVE state before opening the 6-step code generator. Never sent to HIVE.
- `private static HiveError StopButtonDowntime()`
  - Calls: `HiveErrorCodes.Others`
- `private void OnHiveStateChanged(object sender, int state)`
  - Calls: `Shown`
  - Raises: `StateChanged`
- `private void OnSuspendedChanged(object sender, EventArgs e)` - The PLC went into or out of manual: the chip goes grey, or back to the HIVE state.
  - Calls: `OnHiveStateChanged`
- `private HiveState Shown(int state)`
  - Calls: `Describe`
- `private static HiveState Describe(int state, HiveError error)` - Which chip to show: Running, Idle or Downtime. Planned downtime ("PD-" codes) and offline processing (PD-100) have no chip of their own.

#### File `Nova.Hive/Dialogs/ManualDowntimeDialog.xaml.cs`

**class `ManualDowntimeDialog`** - Audio SW DFM v5.6 page 62 Manual Downtime wizard: Error Type -> Error Sub-type -> Component -> Sub-component -> Error Index (01-99) -> Optional Repair Action. Manual code entry is prohibited; the code and error detail are built from the selected DFM items.

- `public ManualDowntimeDialog(IManualDowntimeReasonProvider provider)`
  - Calls: `InitializeSixStepMode`, `provider.GetCategories`
- property `ManualDowntimeReasonEntry SelectedReason`
- property `string Details`
- property `HiveError GeneratedError`
- `private void InitializeSixStepMode()`
  - Calls: `ShowStep`
- `private void ShowStep(int step)`
  - Calls: `_provider.GetErrorTypes`, `_provider.GetComponents`, `_provider.GetSubComponents`, `RefreshSixStepPreview`, `UpdateOk`
- `private void StepOptionList_SelectionChanged(object sender, SelectionChangedEventArgs e)`
  - Calls: `UpdateOk`
- `private void IndexOrRepair_SelectionChanged(object sender, SelectionChangedEventArgs e)`
  - Calls: `RefreshSixStepPreview`, `UpdateOk`
- `private void RefreshSixStepPreview()`
  - Calls: `_provider.BuildSixStepError`
- `private void CategoryCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)`
  - Calls: `_provider.GetReasons`, `UpdateSelection`
- `private void ReasonList_SelectionChanged(object sender, SelectionChangedEventArgs e)`
  - Calls: `UpdateSelection`
- `private void DetailsBox_TextChanged(object sender, TextChangedEventArgs e)`
  - Calls: `UpdateOk`
- `private void UpdateSelection()`
  - Calls: `UpdateOk`
- `private void UpdateOk()`
- `private void BackButton_Click(object sender, RoutedEventArgs e)`
  - Calls: `ShowStep`
- `private void OkButton_Click(object sender, RoutedEventArgs e)`
  - Calls: `ShowStep`, `RefreshSixStepPreview`, `_provider.ToHiveError`
- `private void CancelButton_Click(object sender, RoutedEventArgs e)`

#### File `Nova.Hive/Dialogs/OperatorDialog.xaml.cs`

**class `OperatorDialog`** - The card-scan window of Audio SW DFM v5.4, slide 50. It opens when the operator presses Confirm on the alarm pop-up and reads the badge that is sent to HIVE as u_id. The badge must come from the reader: "Manually key in is NOT allowed". The badge goes through `CardScan` (slide 37: 200 ms, nominal length, no Control key or right mouse button). When an access check is passed in, the badge must also be in the access list at the level asked for - slide 49's "Level 2/3 OSS only" for a manual HIVE state change.

- `public OperatorDialog( string header = "Processing Downtime", IAccessControlService access = null, AccessLevel minimumLevel = AccessLevel.Level1, Func<AccessCheckResult, string> extraCheck = null, string prompt = null, bool approver = false)`
  - Calls: `HiveText.T`, `CardScan.BlockManualEntry`
- property `string OperatorId` - The badge that was swiped (internal identity only).
- property `AccessCheckResult Result` - What the access check returned for the badge; null when no access check was made.
- property `int? OperatorAccessLevel` - Verified integer access level (1-3), or null when no granted access check was made.
- `private void OperatorBox_PreviewTextInput(object sender, TextCompositionEventArgs e)` - Collects the characters the reader types.
- `private void OperatorBox_PreviewKeyDown(object sender, KeyEventArgs e)` - The reader finishes a swipe with Enter.
  - Calls: `_scan.Finish`, `HiveText.T`, `Accept`, `CheckBadgeAsync`
- `private async Task CheckBadgeAsync(string badge, int check)` - Slide 49: only a Level 2/3 badge from the access list may change the HIVE state.
  - Calls: `HiveText.T`, `Accept`
- `private void Accept(string badge, string message)`
  - Calls: `MaskBadge`, `HiveText.T`
- `private static string MaskBadge(string badge)`
- `private void OkButton_Click(object sender, RoutedEventArgs e)`
- `private void CancelButton_Click(object sender, RoutedEventArgs e)`

#### File `Nova.Hive/Dialogs/PlannedDowntimeDialog.xaml.cs`

**class `PlannedDowntimeReason`** - One planned downtime reason of Audio SW DFM v5.6, pages 38 and 61.

- `public PlannedDowntimeReason( string name, string code, bool isSelectable = true, bool allowsDebugRun = false, bool needsDetails = false, string note = "")`
- property `string Name` - The reason, e.g. "Needle Change". Reported as error_message.
- property `string Code` - The planned downtime code, e.g. "PD-03". Reported as the error code.
- property `string Note` - DFM p. 38 Note / usage description for this planned downtime reason.
- property `bool IsSelectable` - False for a reason that is entered by its own procedure rather than chosen here. (PD-14 and PD-15, greyed out on slide 49, are chosen here by a Level 3 user - slides 74 and 78 - and `HiveStatePrompt` enforces that.)
- property `bool NeedsLevel3` - Slides 74 and 80: "Only enable when Admin user logged in" (PD-14) and the hash key page for Level 3 (PD-15).
- property `bool AllowsDebugRun` - The reasons slide 31 marks with "*": once the work is done the machine may go on to a Tuning/Debug Material Run (PD-17) before it goes back to running.
- property `bool NeedsDetails` - Slide 31: Offline Processing and Other need the operator to say what is being done - "Must enter DOE details" and "Specify action details".
- property `string Label`
- property `static IReadOnlyList<PlannedDowntimeReason> All` - Planned downtime list per Audio SW DFM v5.6 pages 4 and 38: PD-01 consolidates daily/weekly/monthly Maintenance (PD-09 removed from new selection), PD-16 is Dry Run, and PD-18..PD-21 add Orbit-specific planned downtimes. Other is PD-99 (p. 38), confirmed by AME. The names are p. 38's error_message column word for word, as HIVE is sent them (p. 61's screenshot still has older ones).
- `public static PlannedDowntimeReason Find(string code)` - The reason with this code, or null.
- `public HiveError ToError(string details = null)` - The error sent to HIVE for this reason. Details replace the name as error_detail.

**class `PlannedDowntimeOption`** - One line of the dialog: a reason, and why it cannot be chosen right now.

- `public PlannedDowntimeOption(PlannedDowntimeReason reason, string blockedBecause)`
- property `PlannedDowntimeReason Reason`
- property `string Label`
- property `string BlockedBecause` - Null when the reason can be chosen.
- property `bool IsEnabled`

**class `PlannedDowntimeDialog`** - The planned downtime reasons the operator picks from (slide 49).

- `public PlannedDowntimeDialog(IEnumerable<PlannedDowntimeOption> options)`
- property `PlannedDowntimeReason Reason` - The chosen reason, or null.
- property `string Details` - What the operator entered for a reason that needs details; otherwise empty.
- `private void Reason_Checked(object sender, RoutedEventArgs e)`
  - Calls: `HiveText.T`, `UpdateOk`
- `private void DetailsBox_TextChanged(object sender, TextChangedEventArgs e)`
  - Calls: `UpdateOk`
- `private void UpdateOk()` - A reason that needs details cannot be sent without them.
- `private void OkButton_Click(object sender, RoutedEventArgs e)`
- `private void CancelButton_Click(object sender, RoutedEventArgs e)`

#### File `Nova.Hive/Dialogs/ProcedureDialog.xaml.cs`

**class `ProcedureField`** - One SN the procedure dialog scans.

- `public ProcedureField(string key, string label, string oldValue = null)`
- property `string Key`
- property `string Label`
- property `string OldValue` - Shown as recorded; null hides the "Old SN" line.
- property `bool Required` - False for an SN the operator may leave unscanned (e.g. only one gantry's glue changed).
- property `int MinimumLength`
- property `int MaximumLength`
- property `Func<string, string> Validate` - Checks a scanned value; returns why it is refused, or null to accept it.
- property `bool AllowTyping` - True for the one SN that may be typed: a nozzle / runner with no physical QR label (S3.3 "Use keyboard to manually key-in new SN"). The dialog then offers a "no QR label" tick box; unticked, the SN still has to come from the scanner.
- property `string NewLabel` - The caption of the box; null gives "New " + `Label`.
- property `string OldValueWhenNone` - What is shown as the old SN when none is recorded; null shows "(none recorded)".
- property `string Value` - The scanned value; null until one is accepted.
- property `bool WasTyped` - True when `Value` was typed, not scanned. For the machine log.

**class `ProcedureDialog`** - The pop-up of a planned-downtime procedure that records a physical SN: operator badge, old SN as recorded, new SN from the scanner (slide 37: 200 ms, nominal length, no Control key or right mouse button). An optional check button (e.g. "To MES Check") must pass before OK is enabled, and the OK action may still refuse - its message is shown here and the dialog stays open (S3.1: "an error message is displayed in the popup window").

- `public ProcedureDialog( string header, IAccessControlService access, AccessLevel minimumLevel, IList<string> gantries, Func<string, IList<ProcedureField>> fieldsFor)`
  - Calls: `HiveText.T`, `BuildRows`
- property `string CheckLabel` - Label of the check button; set to show it (e.g. "To MES Check").
- property `Func<ProcedureDialog, Task<string>> CheckAction` - Runs on the check button; returns why it failed, or null to enable OK.
- property `Func<ProcedureDialog, Task<string>> OkAction` - Runs on OK; returns why it failed (the dialog stays open), or null to close.
- property `string Info` - An extra line under the SNs, e.g. the valve SN the nozzle will be linked to.
- property `bool AtLeastOne` - True when at least one SN must be scanned but none in particular.
- property `string OperatorId`
- property `AccessCheckResult Operator`
- property `int? OperatorAccessLevel` - Verified integer access level (1-3), or null when no granted access check was made.
- property `string SelectedGantry`
- property `IList<ProcedureField> Fields`
- `public string ValueOf(string key)` - The scanned value of a field, or null.
- `public void ShowMessage(string text, bool error)` - Shows a message under the SNs, e.g. what MES answered.
  - Calls: `HiveText.T`
- `private void BuildRows(IList<string> gantries)`
  - Calls: `RebuildFields`, `AddRow`, `CardScan.BlockManualEntry`, `ShowMessage`
- `private void RebuildFields()`
  - Calls: `AddRow`, `CardScan.ForSerialNumber`, `SnBox_PreviewKeyDown`, `CardScan.BlockManualEntry`, `HiveText.T`, `UpdateOk`
- `private void AddRow(string label, FrameworkElement control)`
  - Calls: `HiveText.T`
- `private void OperatorBox_PreviewKeyDown(object sender, KeyEventArgs e)`
  - Calls: `UpdateOk`, `_badgeScan.Finish`, `ShowMessage`, `AcceptBadge`, `CheckBadgeAsync`
- `private async Task CheckBadgeAsync(string badge, int check)`
  - Calls: `ShowMessage`, `AcceptBadge`
- `private void AcceptBadge(string badge, AccessCheckResult result, string message)`
  - Calls: `MaskBadge`, `ShowMessage`, `UpdateOk`
- `private static string MaskBadge(string badge)`
- `private void SnBox_PreviewKeyDown(ProcedureField field, KeyEventArgs e)`
  - Calls: `ShowMessage`, `UpdateOk`, `field.Validate`
- `private void UpdateOk()`
- `private async void CheckButton_Click(object sender, RoutedEventArgs e)`
  - Calls: `UpdateOk`, `ShowMessage`
- `private async void OkButton_Click(object sender, RoutedEventArgs e)`
  - Calls: `UpdateOk`, `ShowMessage`
- `private void CancelButton_Click(object sender, RoutedEventArgs e)`

#### File `Nova.Hive/Gateway/HiveClient.cs`

**class `HiveClient`** - Sends payloads to the HIVE gateway and writes the HIVE log. Payloads wait in a queue and are sent in the order they happened, so HIVE sees the state changes in the right order. The HIVE spec says what to do when a send fails: a 4xx answer is our mistake, so the payload is dropped and logged instead of being sent again; anything else is tried again every 5 minutes for 3 days. The queue is kept in `HiveSettings.PendingFile` as well as in memory: payloads that have not been sent when the HMI is closed are loaded again at the next start and sent in their original order, still inside the 3 day limit.

- event `EventHandler<HiveStateChange> MachineStateSent` - Raised after the gateway accepted a machine_state payload.
- `public HiveClient(HiveSettings settings)`
  - Calls: `PendingFilePath`, `LoadPending`
- `private static string PendingFilePath(HiveSettings settings)`
- property `int? LastQueuedState` - The state of the newest machine_state payload still waiting to be sent, or null when none is waiting. Once the queue is sent, this is the state HIVE ends up in.
- `public int? LastQueuedStateOf(int sequence)` - As `LastQueuedState`, for one sequence of the machine (DFM v5.6 p.12).
- `public void Start()`
- `public void Stop()`
  - Calls: `_timer.Dispose`
- `public void Dispose()`
  - Calls: `Stop`, `_http.Dispose`
- `public void Send(HiveStateChange change)` - Queues one state change for the gateway.
  - Calls: `HivePayload.MachineState`, `QualificationLog.SaveState`, `Queue`
- event `EventHandler<HiveUnitResult> UnitDataSent` - Raised, on a worker thread, once a unit's machine_data payload has its outcome: accepted, refused by the gateway's own check, or not confirmed in time.
- `public void SendUnit(HiveUnitData unit)` - Sends one finished unit. Returns at once: the upload runs on a worker thread, after the units before it, so it never holds up the next unit (slide 14: "Success message wait time does not gate unit from exiting station"). The gateway has `HiveSettings.UnitTimeout` to answer 200/201, and the upload is tried `HiveSettings.UnitAttempts` times (S12). Without a 200/201 the outcome is `HiveUnitOutcome.NotConfirmed` and the payload joins the queue, to be sent again every 5 minutes for 3 days - the spec wants it "resent until successful receipt confirmed". A 4xx is our mistake and is not sent again.
  - Calls: `HivePayload.MachineData`, `QualificationLog.SaveUnit`, `WriteLog`, `RaiseUnitResult`, `SendUnitNow`
- `private void SendUnitNow(HiveUnitData unit, string json, List<string> files)`
  - Calls: `Post`, `RefusedBecause`, `RaiseUnitResult`, `last.Describe`, `Queue`
- `private static string RefusedBecause(string answer, bool isAudit)` - S12 "HIVE Gateway JSON Response Validation": "Result":"FAIL" - a value out of its limits, a missing or unknown key - or, with no Result at all, an ErrorCode that is not null. Null when the gateway found nothing wrong. For an audit unit (S3.4, S3.5) ErrorCode 1024 (unexpected keys such as Mode, Operator_ID, TestSeriesID) and 1025 (non-numeric pdata) still mean the data was logged; any other error code is a failed upload.
  - Calls: `JObject.Parse`
- `private void RaiseUnitResult(HiveUnitData unit, HiveUnitOutcome outcome, string detail)`
  - Raises: `UnitDataSent`
- `public void SendError(HiveError error, DateTime occurred, DateTime resolved, int hiveState)` - Queues one cleared alarm for the gateway.
  - Calls: `HivePayload.ErrorData`, `QualificationLog.SaveError`, `Queue`
- `private void Queue(string kind, string json, HiveStateChange change, List<string> files = null)`
  - Calls: `WriteLog`, `SavePending`
- `private void SavePending()` - Writes the unsent payloads to the pending file. Call with `_sync` held.
  - Calls: `File.Move`
- `private void LoadPending()` - Loads what was still waiting when the HMI was last closed, oldest first.
- `private void OnTimer(object state)`
  - Calls: `SendQueue`
- `private void SendQueue()` - Sends what is due, oldest first, and stops at the first one that will not go through, so the gateway never sees a later state before an earlier one.
  - Calls: `NextDue`, `TrySend`, `WriteLog`, `Remove`
  - Raises: `MachineStateSent`
- `private Message NextDue()` - The oldest payload that is due. State changes and errors keep their order: one that is not due yet holds back the ones after it. A unit's payload stands on its own, so a unit waiting for its next try holds nothing back.
- `private SendResult TrySend(Message message)`
  - Calls: `Post`, `result.Describe`
- `private PostResult Post(string kind, string json, IList<string> files, TimeSpan? timeout)` - One POST to the gateway, written to the HIVE log with its answer. machine_data goes as multipart/form-data (PayloadSpec 5.6; DFM slide 14 rule 5), the other kinds as JSON.
  - Calls: `WriteLog`, `MultipartContent`
- `private static HttpContent MultipartContent(string json, IList<string> files)` - PayloadSpec 5.6: "The json content should be sent in one form with jsondata as the key. Every file should be sent in an independent form with a different name like file1, file2, ...". Written the way curl -F writes it: quoted form names, no quotes round the boundary, no content type on the JSON part.

**class `PostResult`** - What one POST came back with.

- `public string Describe()`
- `private void Remove(Message message)`
  - Calls: `SavePending`
- `private void WriteLog(string kind, string json, string answer)` - Writes one line to the HIVE log: what was sent and what came back. Machine states go into one file per day, errors into one file per hour (Audio SW DFM v5.4, S4).

**enum `SendResult`**

**class `PendingEntry`** - One unsent payload as it is kept in the pending file.

- property `string Kind`
- property `string Json`
- property `DateTime Created`
- property `int? State` - The state of a machine_state payload; null for any other kind.
- property `int? Sequence` - The sequence a machine_state payload is for; null for the machine's own.
- property `List<string> Files` - The blob files of a machine_data payload, by full path; null for none.

**class `Message`**

#### File `Nova.Hive/Gateway/HiveLinkStatus.cs`

**class `HiveLinkStatus`** - Whether the HIVE gateway can be reached, for the station card's link row (Audio SW DFM v5.4 slide 43). Slide 39's HIVE chip also has a "HIVE is disabled or disconnected" state, which is what this reports when it is not reachable. Payloads only go out on a state change, which can be hours apart, so the link is checked on its own: a TCP connect to the gateway's address every 30 seconds.

- `public HiveLinkStatus(HiveSettings settings)`
  - Calls: `Check`
- `public void Refresh()` - Checks again now, e.g. after HIVE was switched on or off.
  - Calls: `Check`
- property `string Name`
- property `LinkState State`
- property `string Detail`
- event `EventHandler Changed`
- `public void Dispose()`
  - Calls: `_timer.Dispose`
- `private void Check()`
  - Calls: `Set`
- `private void Set(LinkState state, string detail)`
  - Raises: `Changed`

#### File `Nova.Hive/Gateway/HivePayload.cs`

**class `HivePayload`** - Builds the JSON that is posted to the HIVE gateway (HIVE PayloadSpec 5.6 and Audio SW DFM v5.4, "Machine State Payload Definition").

- `public static string Time(DateTime time)` - A time the way HIVE wants it: "2026-09-22T14:30:05.123+0800". .NET writes the offset as "+08:00"; HIVE wants it without the colon and rejects the payload otherwise.
- `public static string MachineState(HiveStateChange change, HiveSettings settings)` - The machine_state payload for one state change.
  - Calls: `Time`
- `public static string MachineData(HiveUnitData unit)` - The machine_data payload for one finished unit (PayloadSpec 5.6, "parametric / attribute / limit data"): sent as the `jsondata` form of a multipart request. "pass" is a string in the spec ("true" / "false"), not a JSON boolean. "blobs" is always there - an empty list when no file goes with the unit; an empty file name makes Insight refuse the upload (DFM slide 19).
  - Calls: `Time`
- `public static string ErrorData(HiveError error, DateTime occurred, DateTime resolved)` - The errordata payload for one alarm that has been cleared.
  - Calls: `Time`

#### File `Nova.Hive/Gateway/HiveUnitData.cs`

**class `HiveLimit`** - The limits of one numeric key; either side may be missing.

- property `double? Lower`
- property `double? Upper`

**class `HiveUnitData`** - One finished unit, which becomes one machine_data payload (HIVE PayloadSpec 5.6 MACHINEDATA and Audio SW DFM v5.4 S1.2). Where a key goes is the payload's rule, not the caller's choice: text values are `Serials`, numbers are `Data`, and a number's spec limits are `Limits` under the same key. A key the machine could not collect is left out - it is never filled in with a made-up value.

- property `string UnitSn`
- property `bool IsAudit` - True for a unit tested in an audit run (LAD, CCD repeatability, pose calibration). The gateway's answers 1024 and 1025 then mean the upload succeeded (S3.4, S3.5): the audit keys are not in the limits it checks against.
- property `bool IsDryRun` - True for a unit of the 24-hour dry run. HIVE not confirming it does not put the machine into downtime: the run may have none.
- property `bool Pass`
- property `DateTime InputTime` - The unit entered the machine (or its first operation started).
- property `DateTime OutputTime` - Every task for the unit at this station was done.
- property `IDictionary<string, string> Serials` - Text values: glue_sn, valve_sn, station_id, mac_addr, machine_type, failure_code, ...
- property `IDictionary<string, object> Data` - Numbers, and the versions the spec keeps here: unit_ct, output_ct, sw_version, limits_version, ver_dig, sequence, the process parameters, ...
- property `IDictionary<string, HiveLimit> Limits` - Spec limits of keys in `Data`, by the same key.
- property `IList<string> BlobFiles` - Files sent to Insight with the unit (glue path AOI images, as one zip), by full path. The name of each must follow the DFM's blob naming rule (slide 20).

**enum `HiveUnitOutcome`** - What became of one machine_data payload.

**class `HiveUnitResult`**

- property `HiveUnitData Unit`
- property `HiveUnitOutcome Outcome`
- property `string Detail` - The gateway's answer, or why there was none.

#### File `Nova.Hive/Gateway/LatestHiveStateFile.cs`

**class `LatestHiveStateFile`** - Keeps the last HIVE state in C:\Hive\LatestHiveState.ini, as the sequence logic document asks. The state is written only after the gateway has accepted it, so the file always matches what HIVE knows, and it is read at startup so the machine carries on in the state it was left in. File format: [machine_state] sequence_0=5 sequence_21=5 One line per sequence (DFM v5.6 pp.12-13); saving one leaves the others as they are.

- `public LatestHiveStateFile(string file)`
- `public int Read(int sequence, int defaultState)` - The state written last time, or `defaultState` if there is none.
- `public void Save(int sequence, int state)` - Writes the state the gateway has just accepted.

#### File `Nova.Hive/Plc/PlcMachineStateReader.cs`

**enum `PlcMachineState`** - The machine state as the PLC reports it (E_MachineState in the PLC project). These numbers are the PLC's own. If E_MachineState changes in the PLC, change them here to match - this is the only place they are written down.

**class `PlcMachineStateReader`** - The PLC's machine state, reported whenever it changes. `HiveStateMachine` turns that into the HIVE state. The state is an ADS notification through the HMI's shared `PlcSubscriptions`: the PLC pushes it when it changes, and nothing polls.

- event `EventHandler<PlcMachineState> MachineStateChanged` - Raised on a worker thread, in order, when the PLC reports a different state.
- `public PlcMachineStateReader(PlcSubscriptions subscriptions, string symbol)`
- `public void Start()`
  - Calls: `_subscriptions.Watch`, `Report`
- `public void Stop()`
- `public void Dispose()` - The subscriptions are shared and belong to their creator, so they are left running.
  - Calls: `Stop`
- `private void OnValueChanged(object sender, string symbol)` - Runs on the ADS thread: no ADS calls, and nothing slow.
  - Calls: `Report`
- `private void Report()`
  - Calls: `_subscriptions.TryGet`, `Deliver`
- `private void Deliver(PlcMachineState machineState)`
  - Raises: `MachineStateChanged`

#### File `Nova.Hive/Plc/PlcSequenceFlags.cs`

**class `PlcSequenceFlags`** - The PLC BOOLs about each sub-sequence (symbol map section Sequences): taken out of production, and manual workaround active. Pushed by the PLC through the HMI's shared `PlcSubscriptions`; nothing polls.

- `public PlcSequenceFlags(PlcSubscriptions subscriptions, IEnumerable<HiveSequence> sequences, Action<string, bool> disabled, Action<string, bool> workaround)`
- `public void Start()`
  - Calls: `_subscriptions.Watch`, `OnValueChanged`
- `public void Stop()`
- `public void Dispose()`
  - Calls: `Stop`
- `private void OnValueChanged(object sender, string symbol)` - Runs on the ADS thread: no ADS calls, and nothing slow.
  - Calls: `_subscriptions.TryGet`, `Deliver`
- `private static void Deliver(string symbol, Action<bool> target, bool value)`

#### File `Nova.Hive/Plc/PlcUnitReader.cs`

**class `PlcUnitReader`** - Tells HIVE when a unit enters the machine (Audio SW DFM v5.4, slides 7 and 8: HIVE is Running while units are being processed and goes to Idle 90 s after the last one). The PLC reports it with one symbol, as an ADS notification through the HMI's shared `PlcSubscriptions` - nothing polls: a BOOL the PLC sets for each unit that enters: every rising edge is one unit; or a counter (INT) the PLC increments: every change is one unit;

- event `EventHandler<int> UnitEntered` - Raised on a worker thread, once for each unit that entered, with the counter's value (the unit's number). A BOOL has no number: it gives 0.
- `public PlcUnitReader(PlcSubscriptions subscriptions, string symbol, bool isCounter)`
- `public void Start()`
  - Calls: `_subscriptions.Watch`, `Report`
- `public void Stop()`
- `public void Dispose()` - The subscriptions are shared and belong to their creator, so they are left running.
  - Calls: `Stop`
- `private void OnValueChanged(object sender, string symbol)` - Runs on the ADS thread: no ADS calls, and nothing slow.
  - Calls: `Report`
- `private void Report(bool initial)`
  - Calls: `_subscriptions.TryGet`, `Deliver`
- `private void Deliver(int number)`
  - Raises: `UnitEntered`

#### File `Nova.Hive/State/HiveControl.cs`

**class `HiveControl`** - `IHiveControl` over the running `HiveService`: the HIVE Control tab switches sending on and off, and the 24-hour dry run function module. The on/off choice is kept in a file so it survives a restart; until the tab has been used, App.config's HiveEnabled decides. The dry run is deliberately not kept: S2.4 wants it "reset to Disabled after main software initialization".

- `public HiveControl(HiveService hive, HiveLinkStatus link, string stateFile)`
  - Calls: `Read`
- event `EventHandler Changed`
- property `bool IsAvailable`
- property `bool IsEnabled`
- property `string DisabledNote`
- property `bool IsDryRunEnabled`
- property `int CurrentState`
- property `string CurrentDowntimeCode`
- `public bool SetEnabled(bool enabled, string reason, string operatorName, string approverName, out string error)`
  - Calls: `Write`, `_link.Refresh`
  - Raises: `Changed`
- property `string DryRunUnavailableReason`
- `public void SetDryRun(bool enabled, string operatorName)`
  - Calls: `DryRun.Start`, `DryRun.Stop`
  - Raises: `Changed`
- `public void Dispose()`
- `private void OnHiveStateChanged(object sender, int state)`
  - Raises: `Changed`
- `private Stored Read()`
- `private bool Write(Stored stored, out string error)`

**class `Stored`**

- property `bool? HiveEnabled` - Null until the tab has been used; App.config decides until then.
- property `string Note`

#### File `Nova.Hive/State/HiveErrorCodeCatalog.cs`

**class `HiveErrorCodeCatalog`** - `IErrorCodeCatalog` over `HiveErrorCodes`: the Alarm page shows the code and error type HIVE was given, and the machine's own text as detail.

- `public HiveErrorCodeCatalog(string csvFile)`
  - Calls: `HiveErrorCodes.Load`
- `public DfmError Translate(string plcCode, string plcErrorType, string plcDetail)`
  - Calls: `_codes.Lookup`, `HiveErrorCodes.Others`

#### File `Nova.Hive/State/HiveErrorCodes.cs`

**class `HiveError`** - One alarm written the way HIVE wants it reported.

- property `string Code` - HIVE error code, e.g. "M03CVSO-01".
- property `string Message` - Error type from the DFM list, e.g. "Motion Error".
- property `string Detail` - What actually happened, in plain words.
- property `string Severity` - "warning", "error" or "critical".
- property `bool StopsMachine` - True when this alarm stops the machine, which puts HIVE into downtime.
- `public HiveError Copy()`

**class `HiveErrorCodes`** - Maps a PLC alarm code to the HIVE error code, message and detail. The mapping is a CSV file (Data\HiveErrorCodes.csv) so codes can be corrected without rebuilding the software. A code that is not in the file is reported as "Others" with the PLC's own text, so an alarm is never lost - the missing line is written to the log instead.

- `public static HiveErrorCodes Load(string csvFile)` - Reads the mapping file. A missing or broken line is skipped and logged.
  - Calls: `LogError`, `KeyOf`
- `private static string KeyOf(string plcCode, string plcErrorType)` - The key of one line: the PLC code, with the PLC's error type in front when the line names one.
- `private bool TryGet(string plcCode, string plcErrorType, out HiveError known)` - The line for this code and type: the one naming the type first, else the one for the code alone.
  - Calls: `KeyOf`
- `public HiveError Lookup(string plcCode, string plcErrorType)` - The mapped error for a PLC code (and its error type), or null when the file has no line for it. Logs nothing.
  - Calls: `TryGet`, `known.Copy`
- `public HiveError Find(AlarmRecord alarm)` - The HIVE error for one alarm from the PLC.
  - Calls: `TryGet`, `known.Copy`, `LogError`, `Others`
- `public static HiveError Others(string detail)` - The DFM's catch-all error type, for downtime that has no code of its own yet: an unknown alarm, a machine that stopped without one, or downtime the operator chose by hand. AME still has to give these a proper code.
- `private static void LogError(string message)`

#### File `Nova.Hive/State/HiveLogStateHistory.cs`

**class `HiveLogStateHistory`** - The HIVE state changes, read back from the HIVE log that `HiveClient` writes - one file a day under MachineState, one line per payload. The log holds every state change the machine made, whether the gateway took it, refused it or was switched off, which is what the Home page's State Changes chart needs: the time the machine spent in each state, not what HIVE received. A payload the gateway did not answer is logged again on every retry, so lines are de-duplicated on state change time and state.

- `public HiveLogStateHistory(string hiveLogFolder)`
- `public Task<IReadOnlyList<HiveStateChangeRecord>> GetStateChangesAsync(DateTime start, DateTime end)`
  - Calls: `ReadDay`
- `private IEnumerable<HiveStateChangeRecord> ReadDay(DateTime day)`
  - Calls: `Parse`
- `private static HiveStateChangeRecord Parse(string line)` - One log line: "yyyy/MM/dd HH:mm:ss.fff {payload} -> answer". The payload is read as the first JSON object on the line.
  - Calls: `JObject.Load`

#### File `Nova.Hive/State/HiveSequenceTracker.cs`

**class `HiveSequence`** - One sub-sequence of the machine (Audio SW DFM v5.6 p.13), and where the PLC reports on it.

- `public HiveSequence(SequenceMappingEntry mapping, IEnumerable<int> modules = null, string disabledSymbol = "", string workaroundSymbol = "")`
- property `SequenceMappingEntry Mapping`
- property `string Id` - Serial and parallel digit together, e.g. "21" - how degraded_sequence names it (p.12).
- property `int Number` - The number sent as "sequence", e.g. 21.
- property `string Name`
- property `IReadOnlyList<int> Modules` - The PLC module numbers whose alarms are this sequence's.
- property `string DisabledSymbol` - PLC BOOL: the sequence is taken out of production. Blank = the PLC has none.
- property `string WorkaroundSymbol` - PLC BOOL: the manual workaround for this sequence is active (p.12). Blank = the PLC has none.

**class `HiveSequenceTracker`** - Machine State by Sequence (Audio SW DFM v5.6 pp.12-13): the HIVE state of each sub-sequence, and which of them the machine runs without ("degraded"). Sequence 00, the machine as a whole, stays with `HiveStateMachine`. This class works out what has to be sent for the others: 00 goes down for the machine as a whole: every sequence goes down with it; 00 goes down for one sequence's alarm: that sequence goes down, the others keep their state; 00 goes to running or idle: every sequence follows, except one that is still down; those are the degraded sequences; an alarm on a sequence already degraded: 00 is left alone; A sequence is down while one of its alarms is active or the PLC has it out of production. It comes back with 00 when the operator takes 00 out of downtime, or by itself when it recovers while 00 is up, as there is no state change of its own to swipe for. Nothing in here talks to the gateway or the PLC: each method returns the payloads to send, in order.

**class `Entry`**

- property `bool IsDown`
- property `HiveError Error`
- `public HiveSequenceTracker(IEnumerable<HiveSequence> sequences, SequenceMachineFamily family, int overallState, Func<int, int?> startState = null)`
  - Raises: `startState`
- property `bool IsActive` - False on a machine with no sub-sequences: only sequence 00 is reported.
- `public string SequenceOfModule(int moduleNo)` - The sequence a PLC module belongs to, or null: its alarm is then the whole machine's.
- `public bool IsDegraded(string sequenceId)`
  - Calls: `Find`
- property `IReadOnlyList<string> DegradedSequences` - The degraded sequences' ids, as sent in degraded_sequence.
- `public void AlarmStarted(string sequenceId, object key, HiveError error)` - A stopping alarm of this sequence started. `key` names it again when it ends.
  - Calls: `Find`
- `public void AlarmEnded(object key)`
- `public void SetDisabled(string sequenceId, bool disabled)` - The PLC took the sequence out of production, or put it back.
  - Calls: `Find`, `HiveErrorCodes.Others`
- `public void SetWorkaround(string sequenceId, bool active)`
  - Calls: `Find`
- `public string WhyCannotProcess(out HiveError error)` - Why the machine cannot process units with the sequences that are down now, or null when it can: then 00 "must stay in down state until sequences are recovered enough" (p.12).
  - Calls: `HiveErrorCodes.Others`
- `public IReadOnlyList<HiveStateChange> OverallChanged(HiveStateChange change, string originSequence)` - 00 is changing. Writes degraded_status / degraded_sequence into its payload and returns the payloads of the sequences that change with it.
  - Calls: `Is`, `Move`
- `public IReadOnlyList<HiveStateChange> Settle(DateTime time)` - Brings the sequences in line with their alarms and the PLC while 00 stays as it is: one that went down goes to 5, one that recovered follows 00 again. While 00 is down nothing comes back up: that waits for the operator, as it does for 00.
  - Calls: `Move`
- `private Entry Find(string sequenceId)`
  - Calls: `Is`
- `private static bool Is(Entry entry, string sequenceId)`
- `private static HiveStateChange Move(Entry entry, int state, DateTime time, HiveError error, HiveStateChange by)`

#### File `Nova.Hive/State/HiveService.cs`

**class `HiveService`** - Puts the HIVE pieces together: alarms from the PLC decide the machine state, and every state change is sent to the gateway and remembered in LatestHiveState.ini. This is the one class the rest of the HMI talks to. What happens where: the PLC reports its machine state - `HiveStateMachine` turns it into the HIVE state; an alarm starts - `HiveStateMachine` decides whether HIVE goes down; an alarm is cleared - the alarm is reported to HIVE with its start and end time; a state change - `HiveClient` sends it, then the state is saved to the file; Clearing the alarm does not bring HIVE back out of downtime; only the operator can, with a badge (DFM slide 8). HIVE is off during manual operation (`IsSuspended`): while the PLC is in MANUAL or HOMING, and while a screen that drives the machine by hand is open (`SetManualScreenActive`; not while the PLC runs in auto or paused). An alarm or a fault raised then neither puts HIVE down nor opens the pop-up, no idle change is made, no unit changes the state, the PLC's stop request for an HMI downtime is withdrawn, and the chip shows HIVE disabled. The PLC's state is taken in, and the idle and alarm timers start afresh, when manual operation ends. An alarm still active then is reported to HIVE as if it had just started; one cleared in manual is never sent. On a machine with sub-sequences (DFM v5.6 pp.12-13) the state above is sequence 00, and `HiveSequenceTracker` adds a payload of its own for each sequence that changes. `StateChanged` and `StateChangeSent` are 00's only.

- event `EventHandler SuspendedChanged` - Raised, on a worker thread, when the PLC goes into or out of MANUAL.
- event `EventHandler<AlarmRecord> AlarmReported` - An alarm HIVE has taken in: one that started outside manual, or one still active when the PLC left manual. The alarm pop-up follows this, not the alarm list.
- property `bool IsSuspended` - True during manual operation (PLC in MANUAL or HOMING, or a manual screen open): HIVE is off.
- event `EventHandler<int> StateChanged` - Raised after the state changed, with the new state (1, 2 or 5).
- event `EventHandler<HiveStateChange> StateChangeSent` - Raised after each machine_state payload was queued for HIVE, with the whole change: previous state, time, error, badge and the hash keys it was sent with. 5 to 5 changes (a new reason, an acknowledged alarm) are included.
- `public HiveService(HiveSettings settings, AlarmMonitor alarms, PlcSubscriptions subscriptions)`
  - Calls: `HiveErrorCodes.Load`, `_stateFile.Read`, `_client.LastQueuedStateOf`
- property `Func<bool?> LastGlueWeighingManual` - Whether the last glue weighing was done by hand; null when the PLC does not say.
- property `int CurrentState` - The state shown on the HIVE chip: 1 running, 2 idle, 5 downtime.
- property `HiveError RootError` - The alarm that put the machine into downtime, or null.
- property `HiveSettings Settings` - The settings this service reports with; the HIVE Control tab switches Enabled.
- `public HiveError ErrorFor(AlarmRecord alarm)` - How one PLC alarm is reported to HIVE. The pop-up shows this.
  - Calls: `_codes.Find`
- `public void Start()`
  - Calls: `_plcState.Start`, `_plcUnits.Start`, `_plcSequences.Start`, `_client.Start`, `_machine.CheckIdle`
- `public void Stop()`
  - Calls: `_plcState.Stop`, `_plcUnits.Stop`, `_plcSequences.Stop`, `_idleTimer.Dispose`, `_client.Stop`
- `public void Dispose()`
  - Calls: `Stop`, `_plcState.Dispose`, `_plcUnits.Dispose`, `_client.Dispose`
- `public void UnitEntered()` - Call when a unit enters the machine: HIVE goes from idle back to running.
  - Calls: `_machine.UnitEntered`
- `public void AlarmAcknowledged(HiveError error, string errorDetail, string repairActionCode, string operatorId, int? operatorAccessLevel = null, AlarmRecord alarm = null)` - The operator closed the alarm pop-up after swiping a badge. Sends the state again (5 to 5) with the access level and the wording the operator confirmed.
  - Calls: `error.Copy`, `ForSequence`, `SequenceOf`, `_machine.AlarmAcknowledged`
- `public void StopPressed(string operatorId, HiveError error, int? operatorAccessLevel = null)` - Slide 47: the GUI Stop button was pressed and the operator swiped a badge.
  - Calls: `_machine.StopPressed`
- `public string CheckManualChange(int newState, HiveError reason = null)` - Why this state change cannot be made by hand right now, or null when it can.
  - Calls: `_machine.CheckManualChange`, `_sequences.WhyCannotProcess`
- `public string ChangeStateManually(int newState, string operatorId, HiveError reason = null, int? operatorAccessLevel = null)` - The operator changed the state by hand from the HIVE chip (level 2/3 with a badge). This is the only way out of downtime.
  - Returns: Null when the change was made; otherwise why it was refused.
  - Calls: `CheckManualChange`, `_machine.ChangeManually`
- `public void SetManualScreenActive(bool active)` - A screen that drives the machine by hand (the Setting page's Manual tab, Calibration, the Recipe page's Gantry and CNC tabs) came on screen or went away. HIVE is off for as long as one is, from before the PLC enters manual until after it has left, so an alarm raised by a movement made there cannot put HIVE down. It is not switched off while the PLC is running the machine in auto or paused with a unit inside.
  - Calls: `Reevaluate`
- `private void OnMachineStateChanged(object sender, PlcMachineState state)`
  - Calls: `Reevaluate`
- `private void Reevaluate(bool plcStateChanged)` - Works out again whether HIVE is off. While it is off the PLC's state is not taken in (it is, in one go, when HIVE is on again); alarms are held and reported then.
  - Calls: `_machine.Resume`, `_machine.MachineStateChanged`, `PublishHmiStop`, `Report`, `SettleSequences`
  - Raises: `SuspendedChanged`
- `private void OnAlarmStarted(object sender, AlarmRecord alarm)`
  - Calls: `Report`
- `private void Report(AlarmRecord alarm, DateTime time)`
  - Calls: `_codes.Find`, `FailAudit`, `SequenceOf`, `_sequences.IsDegraded`, `_sequences.AlarmStarted`, `SettleSequences`, `ForSequence`, `_machine.AlarmStarted`
  - Raises: `AlarmReported`
- `private string SequenceOf(AlarmRecord alarm)` - The sequence an alarm belongs to; null when it stops the whole machine or its module is not mapped.
  - Calls: `_sequences.SequenceOfModule`
- `private static void ForSequence(string sequence, Action change)`
- `private void OnSequenceDisabled(string sequence, bool disabled)`
  - Calls: `_sequences.SetDisabled`, `SettleSequences`
- `private void OnSequenceWorkaround(string sequence, bool active)`
  - Calls: `_sequences.SetWorkaround`, `SettleSequences`
- `private void SettleSequences()` - Sends what changed for the sequences while 00 did not, and puts 00 down when the machine can no longer process units without them.
  - Calls: `_sequences.WhyCannotProcess`, `error.Copy`, `ForSequence`, `_machine.AlarmStarted`, `SendSequences`, `_sequences.Settle`
- `private void SendSequences(IReadOnlyList<HiveStateChange> changes)`
  - Calls: `_client.Send`
- `private void OnAlarmEnded(object sender, AlarmRecord alarm)`
  - Calls: `_codes.Find`, `_client.SendError`, `_sequences.AlarmEnded`, `SettleSequences`
- event `EventHandler<AuditSession> AuditRoundComplete` - Raised when an audit round has its units; the operator decides how to go on.
- event `EventHandler<string> DebugLimitReached` - Raised when the debug units allowed in this downtime are used up, with what to tell the operator.
- property `AuditSession Audit` - The audit run in progress (LAD, CCD repeatability, pose calibration), or null.
- property `int DebugUnits` - Debug units used in this downtime so far.
- `public void StartAudit(AuditSession session)` - Starts an audit run once its planned downtime has been applied.
  - Calls: `session.Describe`
- `public void NextAuditOperator()` - GRR: the next operator tests (Operator_ID + 1).
  - Calls: `_audit.NextOperator`
- `public void StartAuditFinalTen()` - CCD repeatability GRR: the last 10 captures, still as operator 3 (S3.4).
  - Calls: `_audit.StartFinalTen`
- `public void FinishAudit()` - Cancel at the end of a test: HIVE stays in the planned downtime and the run takes no more units. Another test needs Running and then the PD code again (S3.4, S3.5).
  - Calls: `_audit.Finish`, `ended.Describe`
- `public void FailAudit(string why)` - The audit run cannot be uploaded any more - a machine alarm during a pose calibration means it has to be started again (S3.5).
  - Calls: `_audit.Fail`
- `public void ContinueAudit()` - Another round with the same operator.
  - Calls: `_audit.ContinueSameOperator`
- `public void UnitProcessed(string unitSn)` - One unit finished processing. Counts audit and debug units while HIVE is down; does nothing while running or idle. Call from the unit hand-off.
  - Calls: `_audit.CountUnit`, `HiveStateMachine.IsPlanned`
  - Raises: `AuditRoundComplete`, `DebugLimitReached`
- event `EventHandler<HiveUnitResult> UnitDataResult` - Raised, on a worker thread, with what HIVE made of a unit's machine_data: accepted, refused by the gateway's own check, or not confirmed.
- event `EventHandler<string> AuditUploadFailed` - Raised, on a worker thread, with a message for the OSS when an audit unit's upload failed.
- `public void SendUnit(HiveUnitData unit)` - Sends one finished unit to HIVE as machine_data. Call from the unit hand-off, before `UnitProcessed`. Adds what only HIVE knows: the HIVE state the unit ran in, and the LAD keys while an audit run is on (slides 68 to 74: "audit", "Mode", "Operator_ID", "TestSeriesID").
  - Calls: `_client.SendUnit`
- `private void OnUnitDataSent(object sender, HiveUnitResult result)`
  - Calls: `ReportFault`
  - Raises: `AuditUploadFailed`, `UnitDataResult`
- `private bool RootCodeChanged(HiveStateChange change)` - True when this change carries a different downtime code from the last one sent.
- `private void ResetUnitCounts(HiveStateChange change)` - A new state or a new downtime code starts the counts again.
  - Calls: `_audit.Describe`
- `private void OnStateChanged(object sender, HiveStateChange change)`
  - Calls: `RootCodeChanged`, `ResetUnitCounts`, `ReadHashKeys`, `DryRun.StateChanged`, `_sequences.OverallChanged`, `_client.Send`, `SendSequences`, `SetHmiStop`, `HashKeyError`, `ReportFault`
  - Raises: `StateChanged`, `StateChangeSent`
- `public void ReportFault(HiveError error)` - A fault the HMI found itself - a hash key that cannot be read, a unit with the wrong number of pictures - put to HIVE like a machine alarm: running or idle goes to downtime with this error; already down, nothing more is sent.
  - Calls: `_machine.AlarmStarted`, `SetHmiStop`
- event `EventHandler<bool> HmiStopChanged` - Raised, on a worker thread, with TRUE when the downtime was raised by the HMI itself (a hash key error, a unit HIVE did not confirm, a short picture count) and the PLC is to stop the machine, and FALSE once HIVE leaves downtime - or while HIVE is off for manual operation, so the PLC's stop request never gets in the way of a manual movement. It is raised TRUE again when manual operation ends, if the downtime is still on.
- property `bool HmiStopRequested` - True while the HMI is asking the PLC to stop the machine.
- `private void SetHmiStop(bool on)`
  - Calls: `PublishHmiStop`
- `private void PublishHmiStop()`
  - Raises: `HmiStopChanged`
- `private IReadOnlyList<HashKeyReading> ReadHashKeys()`
  - Calls: `_settings.ReadHashKeys`
- `private static HiveError HashKeyError(IReadOnlyList<HashKeyReading> keys)` - Slide 91: every key that could not be collected, named in error_detail. The file paths go to the machine log, where OSS/FE/AME look for them.
  - Calls: `HiveErrorCodes.Others`
- `private void OnPlcUnitEntered(object sender, int number)`
  - Calls: `UnitEntered`, `DryRun.UnitEntered`
- `private void OnMachineStateSent(object sender, HiveStateChange change)`
  - Calls: `_stateFile.Save`

#### File `Nova.Hive/State/HiveSettings.cs`

**class `HiveSettings`** - Everything HIVE reporting needs to know about this machine. Filled in at startup from App.config and the station profile.

- property `bool Enabled` - False on a desk with no HIVE gateway: nothing is sent, but alarms and the pop-up still work. On the line HIVE may not be switched off without AME approval. Starts from App.config and can be switched on the HIVE Control tab (`HiveControl`), so it is read every time something is sent.
- property `string GatewayUrl` - Address of the HIVE gateway, e.g. "http://10.0.0.2:5008".
- property `string MachineType` - Machine type from the DFM list, e.g. "disp_hm".
- property `string SoftwareVersion` - Software version in the DFM's format, e.g. "APL_1.0.1.1_251216_POR".
- property `string MainSoftwareHash` - SHA-1 of the main software, sent as MS_SHA1 when `ReadHashKeys` is not set.
- property `Func<IReadOnlyList<HashKeyReading>> ReadHashKeys` - Reads every hash key set on the PD-15 page, live (slide 12: "Hash keys are sent with every machine_state payload ... live values from software"). Called on every state change. Null sends only `MainSoftwareHash`.
- property `int Sequence` - Sub-machine number. 0 means the machine as a whole.
- property `int SequenceSerial` - DFM v5.6 pp.12-13: Serial sequence identifier (0 for overall station).
- property `int SequenceParallel` - DFM v5.6 pp.12-13: Parallel sequence identifier (0 for overall/serial).
- property `bool IsMultiSequence` - True when the station has multiple sub-sequences reporting degraded_status/degraded_sequence.
- property `IReadOnlyList<HiveSequence> Sequences` - The machine's sub-sequences (DFM v5.6 p.13; symbol map section Sequences), without the overall machine. Empty: only the machine itself is reported.
- property `Nova.Abstractions.Machine.SequenceMachineFamily MachineFamily` - The p.13 machine type, which decides whether the machine can still process units with a sequence down.
- property `string LogFolder` - Folder for the HIVE log: what was sent and what came back.
- property `string StateFile` - File that keeps the last state, so the state is still right after a restart.
- property `string PendingFile` - File that keeps the payloads the gateway has not accepted yet, so they are still sent after the HMI was closed (HIVE PayloadSpec 5.6). Blank puts it beside `StateFile` as HivePending.json.
- property `string ErrorCodeFile` - CSV file that maps PLC alarm codes to HIVE error codes.
- property `string MachineStateSymbol` - The PLC variable that says what state the machine is in. The HIVE state is worked out from it - see `HiveStateMachine.MachineStateChanged`. Leave blank to leave the machine state unread.
- property `string UnitEnteredSymbol` - The PLC variable that says a unit entered the machine (slides 7 and 8: Running follows units, not the PLC mode). Leave blank to keep the 90 s rule that starts when the PLC leaves auto. See `PlcUnitReader`.
- property `bool UnitEnteredIsCounter` - True when `UnitEnteredSymbol` is an INT counter, false for a BOOL pulse.
- property `TimeSpan UnitTimeout` - How long one machine_data upload may wait for the gateway's 200/201 (S12 Data Upload Process Flow: 2 seconds, then the next attempt).
- property `int UnitAttempts` - How many times a machine_data upload is tried before HIVE counts as not answering (S12: three). The DFM (slide 14) wants the 200/201 within 3 seconds; set 1 attempt of 3 seconds to follow that to the letter.

#### File `Nova.Hive/State/HiveStateMachine.cs`

**class `HiveStateChange`** - One HIVE state change, which becomes one machine_state payload.

- property `int State`
- property `int PreviousState`
- property `DateTime Time`
- property `HiveError Error` - Error that caused the downtime. Only filled in for state 5.
- property `string OperatorId` - Badge of the operator, kept internally; never sent as HIVE u_id.
- property `int? OperatorAccessLevel` - Verified integer access level (1, 2 or 3) of the operator who changed the state by hand. Serialized as HIVE payload field `u_id`.
- property `System.Collections.Generic.IReadOnlyList<Nova.Abstractions.Services.HashKeyReading> HashKeys` - The hash keys as read when this change was sent (slide 12). Filled in by `HiveService`; null sends only MS_SHA1 from the settings.
- property `int? SequenceNumber` - Optional sequence overrides and degraded-mode fields (DFM v5.6 pp.12-14).
- property `int? SequenceSerial`
- property `int? SequenceParallel`
- property `string DegradedStatus`
- property `System.Collections.Generic.IReadOnlyList<string> DegradedSequences`
- property `string UniqueMachineStateId` - unique_machine_state_id from UMSID.dll, only while the 24-hour dry run is on (S4.1). Null leaves the key out of the payload.

**class `HiveStateMachine`** - Decides the HIVE machine state (Audio SW DFM v5.4, slides 7 and 8). The PLC says what state the machine is in; these rules turn that, and the alarms, into the HIVE state: the PLC in auto means HIVE is running; 90 seconds after the machine stops processing, HIVE goes to idle; an alarm that stops the machine, while running or idle, goes to downtime; another alarm while already down changes nothing - no second payload; the PLC stopping with no alarm to explain it also goes to downtime; leaving downtime is only possible by hand, by a level 2/3 operator with a badge; idle is never chosen by hand (automatic only since v5.1), and unplanned downtime never becomes planned; resetting the alarm or pressing Start does not change the HIVE state; Nothing in here talks to the gateway or the screen, so the rules can be read on their own. Times are passed in rather than read from the clock, so they can be tested.

- event `EventHandler<HiveStateChange> StateChanged` - Raised whenever the state changes and a payload has to be sent.
- `public HiveStateMachine(int startState, DateTime now)`
- property `int CurrentState`
- property `bool FollowsUnits` - True when the PLC reports each unit that enters (`PlcUnitReader`), so Running and Idle follow the units (slides 7 and 8). The PLC being in auto then no longer counts as processing: a machine waiting for units in auto goes Idle after 90 seconds, and the first unit takes it back to Running. False keeps the PLC mode as the stand-in: auto is Running, and the 90 seconds start once it leaves auto.
- property `Func<bool?> LastGlueWeighingManual` - Whether the last glue weighing was done by hand: true, false, or null when the PLC does not say. PD-17 may follow PD-10 only after a manual weighing (slide 31).
- property `HiveError RootError` - The alarm that put the machine into downtime, or null.
- `public void MachineStateChanged(PlcMachineState state, DateTime time)` - The PLC reported a different machine state. Auto means HIVE is running; alarm and stop mean downtime; everything else is "not processing", which becomes idle once the 90 seconds are up.
  - Calls: `ChangeTo`
- `public void Resume(PlcMachineState state, DateTime time)` - HIVE is on again after being off (manual). The time spent off counts for nothing: the 90 seconds to idle and the 3 seconds to wait for an alarm start afresh, so leaving manual never changes the state by itself. The PLC's current state is then taken in as usual.
  - Calls: `MachineStateChanged`
- `public void AlarmStarted(HiveError error, DateTime time)` - An alarm appeared in the PLC's alarm list.
  - Calls: `ChangeTo`
- `public void UnitEntered(DateTime time)` - A unit entered the machine.
  - Calls: `ChangeTo`
- `public void CheckIdle(DateTime now)` - Called about once a second. Moves to idle 90 seconds after the machine stopped processing, and reports downtime for a machine that stopped with no alarm.
  - Calls: `HiveErrorCodes.Others`, `ChangeTo`
- `public string CheckManualChange(int newState, HiveError reason)` - Why the operator may not make this change by hand right now, or null when they may. Slide 8 gives the manual switches: into downtime from running or idle, and out of downtime to running - nothing else.
  - Calls: `CheckDowntimeChange`
- `private string CheckDowntimeChange(HiveError reason)` - Already down, the reason may change, within slides 9 and 31: unplanned downtime never becomes planned, and PD-17 only follows a reason marked "*".
  - Calls: `IsPlanned`, `CodeText`, `PlannedDowntimeReason.Find`
  - Raises: `LastGlueWeighingManual`
- `public static bool IsPlanned(string code)` - Slide 9: planned downtime is any code beginning with "PD-".
- `private static string CodeText(string code)`
- `public string ChangeManually(int newState, string operatorId, DateTime time, HiveError reason = null, int? operatorAccessLevel = null)` - The operator changed the state by hand (level 2/3 with a badge). This is the only way out of downtime. While down, a new reason goes out as a 5 to 5 payload, for example Glue Change followed by a Tuning/Debug Material Run.
  - Returns: Null when the change was made; otherwise why it was refused.
  - Calls: `CheckManualChange`, `ChangeTo`
- `public void StopPressed(HiveError error, string operatorId, DateTime time, int? operatorAccessLevel = null)` - Slide 47: the GUI Stop button was pressed, and the operator swiped a badge before HIVE goes down. If the machine went down while the badge dialog was open - the PLC stopped and the fallback above reported it - the downtime is sent again (5 to 5) with the badge, keeping the code that put it down.
  - Calls: `ChangeTo`
- `public void AlarmAcknowledged(HiveError error, string operatorId, DateTime time, int? operatorAccessLevel = null)` - The operator closed the alarm pop-up after swiping a badge. The DFM records this as a change from state 5 to state 5, carrying the badge and the wording the operator confirmed.
  - Calls: `ChangeTo`
- `private void ChangeTo(int newState, DateTime time, HiveError error, string operatorId, bool alwaysSend = false, int? operatorAccessLevel = null)`
  - Raises: `StateChanged`

#### File `Nova.Hive/State/HiveText.cs`

**class `HiveText`** - Dual language for text the HIVE dialogs set from code. The procedures and the HIVE state machine work in English - it is also what is sent to HIVE and MES - so only what is shown is translated, here, by its English text (see LocalizationSource). The alarm pop-up's error message and detail are deliberately not passed through this: alarm text is shown exactly as the description for its code gives it.

- `public static string T(string english)`
  - Calls: `Instance.Translate`

#### File `Nova.Hive/State/ManualDowntimeCatalog.cs`

**class `ManualDowntimeReasonEntry`**

- property `string Category`
- property `string Reason`
- property `string ErrorCode`
- property `string ErrorMessage`
- property `string DefaultDetail`
- property `string Severity`
- property `bool NeedsDetails`

**class `DfmErrorSubType`**

- `public DfmErrorSubType(string code, string name)`
- property `string Code`
- property `string Name`
- property `string DisplayText`

**class `DfmErrorType`**

- `public DfmErrorType(string prefix, string errorMessage, IReadOnlyList<DfmErrorSubType> subTypes)`
- property `string Prefix`
- property `string ErrorMessage`
- property `IReadOnlyList<DfmErrorSubType> SubTypes`
- property `string DisplayText`

**class `DfmComponent`**

- `public DfmComponent(string code, string name)`
- property `string Code`
- property `string Name`
- property `string DisplayText`

**class `DfmSubComponent`**

- `public DfmSubComponent(string code, string name)`
- property `string Code`
- property `string Name`
- property `string DisplayText`

**interface `IManualDowntimeReasonProvider`**

- `IReadOnlyList<DfmErrorType> GetErrorTypes()`
- `IReadOnlyList<DfmComponent> GetComponents()`
- `IReadOnlyList<DfmSubComponent> GetSubComponents()`
- `IReadOnlyList<string> GetCategories()`
- `IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category)`
- `HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details)`

**class `DfmManualDowntimeProvider`** - Authoritative manual downtime code tables and generator from Audio SW DFM v5.6 pages 37, 39-42, and 62: Step 1 Error Type -> Step 2 Error Sub-type -> Step 3 Component -> Step 4 Sub-component -> Step 5 Error Index (01-99) -> Step 6 Optional Repair Action.

- property `static IReadOnlyList<DfmErrorType> DefaultErrorTypes`
- property `static IReadOnlyList<DfmComponent> DefaultComponents`
- property `static IReadOnlyList<DfmSubComponent> DefaultSubComponents`
- property `bool HasHierarchy`
- property `bool SupportsSixStepWizard`
- `public IReadOnlyList<DfmErrorType> GetErrorTypes()`
- `public IReadOnlyList<DfmComponent> GetComponents()`
- `public IReadOnlyList<DfmSubComponent> GetSubComponents()`
- `public IReadOnlyList<string> GetCategories()`
- `public IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category)`
- `public HiveError BuildSixStepError( DfmErrorType errorType, DfmErrorSubType subType, DfmComponent component, DfmSubComponent subComponent, int index, RepairAction repairAction = null)`
- `public HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details)`

**class `JsonManualDowntimeReasonProvider`** - Reads custom hierarchical manual downtime definitions from `Data\Settings\ManualDowntimeReasons.json`. When required configuration is missing or empty, returns `null` from `ToHiveError` instead of silently substituting `O99OOOO-01`.

- `public JsonManualDowntimeReasonProvider(string dataDirectory)`
  - Calls: `LoadEntries`
- `public JsonManualDowntimeReasonProvider(IEnumerable<ManualDowntimeReasonEntry> entries)`
- property `bool HasHierarchy`
- property `bool SupportsSixStepWizard`
- `public IReadOnlyList<DfmErrorType> GetErrorTypes()`
- `public IReadOnlyList<DfmComponent> GetComponents()`
- `public IReadOnlyList<DfmSubComponent> GetSubComponents()`
- `public IReadOnlyList<string> GetCategories()`
- `public IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category)`
- `public HiveError BuildSixStepError( DfmErrorType errorType, DfmErrorSubType subType, DfmComponent component, DfmSubComponent subComponent, int index, RepairAction repairAction = null)`
- `public HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details)`
- `private static List<ManualDowntimeReasonEntry> LoadEntries(string path)`

#### File `Nova.RemoteQualification/DryRun.cs`

**class `DryRunUnit`** - One unit of the 24-hour dry run.

**class `DryRun`** - The 24-hour dry run. Switched on and off on the Setting page, HIVE Control tab.

- property `static bool IsOn` - True while the dry run is on. Always off when the software starts.
- `public static string WhyItCannotStart()` - Why the dry run cannot be switched on, in words for the operator. Null = it can.
  - Calls: `QualificationDlls.WhyTheyCannotBeUsed`
- `public static void Start()` - Switches the dry run on. Do this while the machine is empty.
  - Calls: `QualificationLog.ReadDummyValues`
- `public static void Stop()`
- `public static void UnitEntered(int number, int hiveState, int previousHiveState)` - A unit entered the machine; number is the PLC's counter (Scanning_Dry.i). UUID.dll must be called now: its input time is the time of the call.
  - Calls: `QualificationDlls.GetUnit`, `LogProblem`
- `public static DryRunUnit UnitFinished(string barcode)` - A unit is finished. Its barcode ends with the number it got when it entered ("Trai1 : 7"). Gives its serial number and times, or null when it cannot be reported.
  - Calls: `NumberIn`, `LogProblem`, `Seconds`
- `public static StateId StateChanged(int hiveState, int previousHiveState)` - The HIVE state changed. Gives the id and time UMSID.dll makes for the change, or null when the dry run is off or the DLL failed.
  - Calls: `QualificationDlls.GetStateId`, `LogProblem`
- `private static int NumberIn(string barcode)` - "Trai1 : 7" gives 7: the number after the last colon. -1 when there is none.
- `private static double Seconds(DateTime from, DateTime to)`
- `private static void LogProblem(string text)`

#### File `Nova.RemoteQualification/QualificationDlls.cs`

**class `StateId`** - What UMSID.dll gives for one HIVE state change.

**class `QualificationDlls`** - Calls the two DLLs of ICT. They lie beside the exe; the build copies them from References\RemoteQualification. ICT accepts only the newest version. UUID.dll answers input_time && unit_sn && mac_addr for one unit UMSID.dll answers state_change_time && id for one state change Each call also makes the DLL write files of its own ("Uuid log" and "Umsid log" in the current folder, C:\systemMod Files and C:\systemLog Files). Leave those alone.

- `private static extern IntPtr GenerateUuid(IntPtr siCode, int machineState, int previousState)`
- `private static extern IntPtr GenerateUmsid(IntPtr siCode, int machineState, int previousState)`
- `public static DryRunUnit GetUnit(string siCode, int hiveState, int previousHiveState)`
  - Calls: `Call`, `ReadTime`
- `public static StateId GetStateId(string siCode, int hiveState, int previousHiveState)`
  - Calls: `Call`, `ReadTime`
- `public static string WhyTheyCannotBeUsed()` - Why the DLLs cannot be used on this PC, in words for the operator. Null = they can.
- `private static string[] Call(Func<IntPtr, int, int, IntPtr> dll, string siCode, int hiveState, int previousHiveState, int partsExpected)` - Calls a DLL and cuts its answer into its parts, which are separated by "&&".
- `private static DateTime ReadTime(string text)` - "2025-09-01T09:55:22.406+0800". The time is this PC's own time and the DLL always writes +0800 behind it, so only the part before the + is read.

#### File `Nova.RemoteQualification/QualificationLog.cs`

**class `QualificationLog`** - Writes the log that is sent to ICT. Every line is a copy of one HIVE message (JSON text). {HIVE log folder}\Remote Qualification\Machine Data\20261222\hour_09.txt finished units {HIVE log folder}\Remote Qualification\Machine Error\20261222\hour_09.txt cleared alarms {HIVE log folder}\Remote Qualification\Machine State\20261222.txt HIVE state changes

- `public static void SaveUnit(string hiveMessage, DateTime outputTime)`
  - Calls: `Save`, `HourFile`, `AddDummyValues`, `AddBlobName`, `PutInOrder`, `Part`
- `public static void SaveState(string hiveMessage, DateTime changeTime)`
  - Calls: `Save`, `PutInOrder`, `Part`
- `public static void SaveError(string hiveMessage, DateTime resolvedTime, int hiveState)`
  - Calls: `Save`, `HourFile`, `Part`, `PutInOrder`
- `public static void ReadDummyValues()` - Reads the dummy values file. Called each time the dry run is switched on.
- `private static void AddDummyValues(JObject line)` - Adds each dummy value whose key the machine gave no value for. A real value is never replaced.
  - Calls: `Part`
- `private static void AddBlobName(JObject line, DateTime outputTime)` - Writes the blob file name, when the unit has no real blob. The file itself is not opened or sent.
- `private static void Save(string file, string hiveMessage, Action<JObject> complete)`
  - Calls: `ReplaceNulls`
- `private static string HourFile(string folder, DateTime time)`
- `private static void PutInOrder(JObject part, string[] keys)` - Puts these keys first, in this order. A key the machine has no value for is written as "" - ICT wants to see the key.
- `private static void ReplaceNulls(JObject line)` - ICT does not accept null, only "".
- `private static JObject Part(JObject line, string name)`

#### File `Nova.Wpf.App/Services/Hive/EarlyWarningService.cs`

**class `EarlyWarningService`** - `IEarlyWarning` - S17 Early Warning For Identifying Common Defect Factors X3. After each unit passes the station: `GET_SMART_FA_ALTER_MSG` with the unit's serial number and this machine's terminal name.; Result false: the GUI goes to the Alarm page and a pop-up shows MES's RetMsg. The machine does not stop. The pop-up stays on top of everything.; While a pop-up is open the tower light's red is on and the buzzer sounds 2 s on / 1 s off (the PLC times it; symbol map Process.EarlyWarningLamp / EarlyWarningBuzzer). Mute silences the buzzer. Both go off when the last pop-up closes.; AE / HIVE stations: the pop-up closes only after the CM's card was checked with MES (`GET_OP_ACCESS`, "UID,Close"); the switch that disables the pop-up needs "UID,Authorize". URP / ME stations: a Confirm button only.; Disabled, only the pop-up and the buzzer are off - MES is still asked, and the answer is in the machine log. Enabled again at every start.; No MES address: nothing is asked, and that is logged once.;

- `public EarlyWarningService(IMesClient mes, INavigationService navigation, bool needsCard, Action<bool> lampToPlc, Action<bool> buzzerToPlc)`
- event `EventHandler Changed`
- property `bool IsAvailable`
- property `bool IsPopupEnabled`
- property `bool NeedsCard`
- property `string TerminalName`
- `public void UnitPassed(string serialNumber)` - A unit passed the station. Returns at once; MES is asked behind.
  - Calls: `Log`, `Task.Run`, `CheckAsync`
- `private async Task CheckAsync(string serialNumber)`
  - Calls: `Log`, `Show`
- `private void Show(string serialNumber, string message)` - On the UI thread.
  - Calls: `Log`, `CheckCardAsync`, `Push`, `window.Show`
- `public string SetPopupEnabled(bool enabled)`
  - Calls: `CheckCardAsync`, `Log`
  - Raises: `Changed`
- `private async Task<string> CheckCardAsync(string cardUid, string type)` - GET_OP_ACCESS with serial_Number "UID,Close" or "UID,Authorize". Null when MES grants it.
- `public async Task<EarlyWarningTest> TestAsync(string terminalName, string serialNumber)`
- `private static void Push(Action<bool> write, bool value)`
  - Calls: `Log`
- `private static void Log(LogType type, string message)`

#### File `Nova.Wpf.App/Services/Hive/HashKeyGuard.cs`

**class `HashKeyGuard`** - Asks MES whether the machine's files are still the approved ones every time HIVE switches to Running (S3.6, flow steps 10 to 13). true - production runs (also for "This station has not enabled hash key check").; false - the files changed, the key count differs or MES does not know the terminal: HIVE goes to downtime with MES's own message as error_detail, and `HiveService.ReportFault` asks the PLC to stop feeding.; no usable answer - downtime "HIVE/MES upload unsuccessful" (X02) unless `HiveHashCheckOnMesError` is "ignore"; the machine log has the reason either way.; no MES address configured - no check, written to the machine log.; A check that finds a failure leaves HIVE in downtime, so the next switch to Running is the next check.

- `public HashKeyGuard(HiveService hive, IHashKeyService hashes, IMesClient mes, bool downtimeOnMesError)`
- `public void Start()`
- `public void Dispose()`
- `private void OnStateChanged(object sender, int state)`
  - Calls: `Task.Run`, `CheckAsync`
- `public async Task<bool> CheckAsync()` - One check; returns true when production may go on.
  - Calls: `Log`, `_hashes.CheckWithMesAsync`, `_hive.ReportFault`, `HiveErrorCodes.Others`
- `private static void Log(LogType type, string message)`

#### File `Nova.Wpf.App/Services/Hive/HashKeyService.cs`

**class `HashKeyService`** - `IHashKeyService`: the file behind each hash key is kept in `Data\Settings\HashKeys.json`, and each key's SHA-1 is read live. A file is only hashed again when its time or size changed, so refreshing the keys on every state change (slide 43) does not re-read a large executable each time.

- `public HashKeyService(string dataDirectory, IMesClient mes, Func<string> site, Func<string> project, IDictionary<string, string> defaults)`
  - Calls: `BuildDefinitions`, `ReadPaths`
- event `EventHandler PathsChanged`
- property `IReadOnlyList<HashKeyDefinition> Definitions`
- property `IReadOnlyDictionary<string, string> Paths`
- property `IReadOnlyList<HashKeyReading> Latest`
- `public bool SavePaths(IDictionary<string, string> paths, out string error)`
  - Raises: `PathsChanged`
- `public IReadOnlyList<HashKeyReading> ReadAll()`
  - Calls: `Read`
- `public bool ExportCsv(string path, out string error)`
  - Calls: `ReadAll`
- `public Task<MesResult> UploadToMesAsync(string approverId)`
  - Calls: `SendKeysAsync`
- `public Task<MesResult> CheckWithMesAsync()`
  - Calls: `SendKeysAsync`
- `private Task<MesResult> SendKeysAsync(string command, string approverId)`
  - Calls: `ReadAll`, `Safe`
- `private HashKeyReading Read(string key, string path)`
  - Calls: `IsSha2Key`
- `private static bool IsSha2Key(string key)`
- `private Dictionary<string, string> ReadPaths(IDictionary<string, string> defaults)`
- `private static IReadOnlyList<HashKeyDefinition> BuildDefinitions()` - The keys of Audio SW DFM v5.6 page 15, in its order.
- `private static string Safe(Func<string> value)`
- `private static string Quote(string value)`

#### File `Nova.Wpf.App/Services/Hive/MesStateReporter.cs`

**class `MesStateReporter`** - Reports every HIVE state change to MES as well (S1.1.2 Machine State Reporting to MES V5.0, `/api/machine/collmachinestatefromcard`). What each state carries: 5 (Downtime): the error - message, code, serverity, error_Detail - with occurrence_Time the start of the downtime and resolved_Time empty. A 5 to 5 change (a new reason, an acknowledged alarm) keeps the start of the downtime.; 1 (Running) out of downtime: the downtime's error again, occurrence_Time its start, resolved_Time now.; 1 from Idle, and 2 (Idle): occurrence_Time the change time, resolved_Time and the error fields empty.; uid only on a change made by hand. Reports go out one at a time, in order, off the thread that changed the state; a false answer or no answer is written to the machine log and nothing is sent again.

- `public MesStateReporter(HiveService hive, IMesClient mes, Func<string> machineName, Func<string> vendor, Func<string> line)`
- `public void Start()`
- `public void Dispose()`
- `private void OnStateChangeSent(object sender, HiveStateChange change)`
  - Calls: `Build`, `Post`
- `internal string Build(HiveStateChange change)` - The report for one change. Call in the order the changes happen.
  - Calls: `LowerFirst`
- `private async Task Post(string json)`
- `private static string LowerFirst(string key)`

#### File `Nova.Wpf.App/Services/Hive/NozzleHealthGuard.cs`

**class `NozzleHealthGuard`** - The health check before the first unit after a nozzle change (S3.3 PD-12, "MES check Nozzle / tunnel Health status data (Input of the first product)"). Every switch of HIVE to Running asks MES for the health of each nozzle changed since the last check (`PlannedDowntimeProcedures.CheckChangedNozzlesAsync`). A nozzle MES fails, or one with no health left, puts the machine back into Nozzle Change (PD-12) through `HiveService.ReportFault`, which also asks the PLC to stop feeding. With no MES configured the check is skipped and logged; an MES that does not answer leaves the check pending for the next switch to Running.

- `public NozzleHealthGuard(HiveService hive, PlannedDowntimeProcedures procedures)`
- `public void Start()`
- `public void Dispose()`
- `private void OnStateChanged(object sender, int state)`
  - Calls: `Task.Run`, `CheckAsync`
- `public async Task<bool> CheckAsync()` - One check; true when production may go on.
  - Calls: `_procedures.CheckChangedNozzlesAsync`, `_hive.ReportFault`, `nozzleChange.ToError`

#### File `Nova.Wpf.App/Services/Hive/PictureQuantityCheck.cs`

**class `PictureQuantityCheck`** - `IPictureQuantityCheck` - Audio Picture Upload Quantity Check (T5, X7). Each unit is written to Pic_Upload_Record (one CSV per day): time, unit_sn, pic_quantity, LSL, USL and Match_Result (LSL <= quantity <= USL).; The limits are the Pic_Upload_quantity row of Config > Spec Limits (Production).; A unit outside them sets "dispensing control" to 0 - the SCUD may not dispense - and puts the machine down with "SN:... Picture quantity X pcs does not match the target."; Only a two-step verified user sets it back to 1, and a HIVE state change never does.;

- `public PictureQuantityCheck( string dataDirectory, string recordFolder, IMachineSettingsService settings, Action<string> raiseDowntime, Action<bool> writeToPlc)`
  - Calls: `ReadState`, `LoadToday`, `Push`
- event `EventHandler Changed`
- property `bool DispensingEnabled`
- property `string LastChange`
- property `bool IsCheckEnabled`
- `public bool SetCheckEnabled(bool enabled, string operatorName, out string error)`
  - Calls: `WriteState`
  - Raises: `Changed`
- property `string RecordFolder`
- property `string LimitsText`
- `public bool EnableDispensing(string operatorName, string approverName, out string error)`
  - Calls: `WriteState`, `Push`
  - Raises: `Changed`
- `public PictureUploadRecord ReportUnit(string unitSn, int pictureQuantity)`
  - Calls: `ReadLimits`, `AppendRecord`, `WriteState`, `Push`
  - Raises: `Changed`
- `public IReadOnlyList<PictureUploadRecord> Recent(int max)`
- `private void ReadLimits(out double? lsl, out double? usl)`
- `private void AppendRecord(PictureUploadRecord record)`
  - Calls: `Format`
- `private void LoadToday()`
  - Calls: `ParseNullable`
- `private void Push(bool enabled)`
- `private State ReadState()`
- `private bool WriteState(State state, out string error)`
- `private static double? ParseNullable(string text)`
- `private static string Format(double value)`

**class `State`**

- property `bool DispensingEnabled`
- property `string LastChange`
- property `bool CheckDisabled` - True while a Level 3 user has switched the check off. Off is the exception, so absent means on.

#### File `Nova.Wpf.App/Services/Hive/UnitImagePackager.cs`

**class `UnitImagePackager`** - A finished unit's AOI images for Insight (Audio Picture Upload Quantity Check T5 X7; DFM slides 19 and 20): found, counted against the picture quantity limits, and sent with the unit's machine_data as one zip. The images are the files under App.config `UnitImageFolder` whose name, or whose folder's name, contains the unit's serial number. Where the vision software puts them and how it names them is still to be confirmed (plan Q8).; The count goes to `IPictureQuantityCheck.ReportUnit` before the zip is made: it writes Pic_Upload_Record and, for a count outside the limits, puts the machine down.; The zip is named `UnitSN_Project_Line_Station_Instance_yyyyMMddHHmmss.zip` (slide 20) and added to the unit's blobs. A unit with no image gets no zip: an empty file name makes Insight refuse the upload (slide 19).; With `UnitImageFolder` blank nothing is counted and nothing is zipped; the startup warnings say so.;

- `public UnitImagePackager(string imageFolder, string zipFolder, IPictureQuantityCheck check, IStationProfileService profile, Func<string> project)`
- property `string UnavailableReason` - Why no unit's images are handled, or null when the folder is configured.
- `public void Attach(HiveUnitData unit)` - Counts the unit's images, records the count, and adds their zip to the unit's payload. Never throws: a unit without its images still goes to HIVE.
  - Calls: `Find`, `_check.ReportUnit`, `Log`, `Zip`
- `private List<string> Find(string serial)` - The image files named after the unit, or lying in a folder named after it.
  - Calls: `IsImage`
- `private static bool IsImage(string file)`
- `private string Zip(HiveUnitData unit, List<string> images)` - Slide 20: UnitSN_Project_Line_Station_Instance_yyyyMMddHHmmss.zip.
  - Calls: `Clean`, `Log`
- `private static string Clean(string part)` - A name part without the characters a file name or the "_" separator cannot carry.
- `private static void Log(LogType type, string message)`

#### File `Nova.Wpf.App/Services/Hive/ValveSerialMonitor.cs`

**class `ValveSerialMonitor`** - S3.1 PD-04 Valve Change V4.1, point 4: for a valve with an internal serial number the software reads the SN from the valve's controller every 5 minutes, on the clock, and compares it with the SN recorded in the configuration file. Only gantries whose valve model has "Internal Serial Number" set (Setting > Valve Model) and that have an internal SN recorded by a Valve Change are checked.; A different SN, or a read that fails: HIVE goes to downtime with `ErrorCode` through `HiveService.ReportFault`, which also asks the PLC to finish the units in process and stop feeding.; Paused while HIVE is in downtime, planned or not - except LAD (PD-11), which is "a special production mode" and stays checked. Paused while the PLC is in manual.; The controller's SN is the dispenser block's `SerialNumber` member in the symbol map. With that blank the check is not available and the startup warnings say so.;

- `public ValveSerialMonitor(HiveService hive, IConsumableStore store, Func<int, string> readSerial, int minutes)`
- property `IReadOnlyList<string> CheckedGantries` - Gantries whose valve the check applies to: a model with an internal SN.
- property `bool IsAvailable`
- `public void Start()`
  - Calls: `Tick`, `UntilNextSlot`
- `public void Dispose()`
  - Calls: `timer.Dispose`
- `private TimeSpan UntilNextSlot(DateTime now)` - "Every 5 minutes on the clock": 10:00, 10:05, 10:10, ...
- `private void Tick()`
  - Calls: `Check`, `Log`, `UntilNextSlot`
- `public string Check()` - One round over the gantries. Returns what it found wrong, or null.
  - Calls: `HasInternalSn`, `Log`, `_hive.ReportFault`
- `private bool HasInternalSn(GantryConsumables gantry)`
- `private static void Log(LogType type, string message)`

#### File `Nova.Wpf.App/Services/Hive/JsonMaintenanceChecklistStore.cs`

**class `JsonMaintenanceChecklistStore`** - Atomic JSON persistence for the Maintenance Checker schedule and submission retry queue in `Data\Settings\MaintenanceChecklistState.json`.

- `public JsonMaintenanceChecklistStore(string dataDirectory)`
  - Calls: `Read`
- property `ChecklistScheduleState Current`
- `public bool SaveSubmission(ChecklistSubmissionRecord record, out string error)`
  - Calls: `Clone`, `CloneRecord`, `Write`
- `public bool MarkIntervalCompleted(ChecklistInterval interval, DateTime completedUtc, out string error)`
  - Calls: `Clone`, `Write`
- `public bool MarkReminderSent(DateTime reminderHourLocal, out string error)`
  - Calls: `Clone`, `Write`
- `private ChecklistScheduleState Read()`
- `private bool Write(ChecklistScheduleState state, out string error)`
  - Calls: `File.Move`
- `private static ChecklistScheduleState Clone(ChecklistScheduleState source)`
- `private static ChecklistSubmissionRecord CloneRecord(ChecklistSubmissionRecord source)`

#### File `Nova.Wpf.App/Services/Hive/MaintenanceChecklistService.cs`

**class `MaintenanceChecklistService`** - Local Maintenance Checker scheduling (hourly reminders starting at 09:00 local time; Daily 24h, Weekly 168h, Monthly 720h intervals), validation, persistence, and retry.

- `public MaintenanceChecklistService( IMaintenanceChecklistStore store, IMaintenanceChecklistTransport transport = null, IParameterValueSource parameterValues = null, Func<string> softwareVersionProvider = null)`
- property `bool IsConfigured`
- `public async Task PopulateAutoValuesAsync(IEnumerable<ChecklistItemEntry> items, CancellationToken cancellationToken = default)`
- `public IReadOnlyList<ChecklistInterval> EvaluateDueIntervals(DateTime nowUtc)`
  - Calls: `IsDue`
- `public bool ShouldSendHourlyReminder(DateTime nowLocal, DateTime nowUtc)`
  - Calls: `EvaluateDueIntervals`
- `public ChecklistValidationResult Validate(IEnumerable<ChecklistItemEntry> items)`
- `public bool HasActiveSubmission(ChecklistInterval interval, DateTime nowUtc)`
  - Calls: `ToUtc`, `ElapsedHours`
- `public async Task<ChecklistSubmitResult> SubmitChecklistAsync( ChecklistInterval interval, IEnumerable<ChecklistItemEntry> items, string operatorUid = null, CancellationToken cancellationToken = default)`
  - Calls: `Validate`, `HasActiveSubmission`, `_store.SaveSubmission`, `UploadRecordAsync`
- `public async Task<int> RetryPendingAsync(CancellationToken cancellationToken = default)`
  - Calls: `UploadRecordAsync`
- `private async Task<ChecklistSubmitResult> UploadRecordAsync(ChecklistSubmissionRecord record, CancellationToken cancellationToken)`
  - Calls: `_transport.UploadChecklistAsync`, `_store.SaveSubmission`, `_store.MarkIntervalCompleted`
- `private static bool IsDue(DateTime? lastCompletedUtc, DateTime nowUtc, int intervalHours)`
  - Calls: `ElapsedHours`, `ToUtc`
- `private static DateTime ToUtc(DateTime value)`
- `private static double ElapsedHours(DateTime startUtc, DateTime endUtc)`

#### File `Nova.Wpf.App/Services/Hive/MaintenanceReminder.cs`

**class `MaintenanceReminder`** - The Maintenance Checker's pop-up (Audio SW DFM v5.6 p.34): from 9:00 on, once an hour, on whatever page is open, until MES has accepted the daily / weekly / monthly check.

- `public MaintenanceReminder(IMaintenanceChecklistService checks, IMaintenanceChecklistStore store, IDialogService dialog)`
- `public void Start()` - Call on the UI thread: the pop-up is shown on it.
  - Calls: `_timer.Start`
- `public void Dispose()`
  - Calls: `_timer.Stop`
- `private void OnTick(object sender, EventArgs e)`
  - Calls: `_checks.ShouldSendHourlyReminder`, `_store.MarkReminderSent`, `BuildMessage`
- `private string BuildMessage(DateTime nowUtc)` - Names the checks still to be filled in, and those filled in and saved on this PC that MES does not have yet (these only need Retry, not filling in again).
  - Calls: `_checks.EvaluateDueIntervals`, `_checks.HasActiveSubmission`

#### File `Nova.Wpf.App/Services/Hive/MesMaintenanceChecklistTransport.cs`

**class `MesMaintenanceChecklistTransport`** - The Maintenance Checker's Download and Upload buttons (DFM v5.6 pp.32-35, PD-01) over the MES GetCmdResult API. DFM v5.6 gives the flow but not the MES commands, so the contract below is the one the Audio Machine Simulator answers; the command names come from App.config (MesChecklistDownloadCmd, MesChecklistUploadCmd) so they can be changed to MES's own once MES publishes them. Download: pCmd GET_MAINTAIN_CHECKLIST, serial_Number Daily / Weekly / Monthly. RetMsg is a JSON array of the checklist rows, named as `ChecklistItemEntry`.; Upload: pCmd UPLOAD_MAINTAIN_CHECKLIST, serial_Number the submission id, empNo the card swiped for the upload (p.35), testData INTERVAL=..$SCHEDULED=..$SUBMITTED=.., results a JSON array of {Id, Value, IsCompleted, Notes}. RetMsg ACK_ID=.. when MES took it.;

- `public MesMaintenanceChecklistTransport(IMesClient mes, string downloadCommand = null, string uploadCommand = null)`
- property `bool IsConfigured` - False until MesUrl is set: the tab then says the transport is not configured.
- `public async Task<IReadOnlyList<ChecklistItemEntry>> DownloadChecklistAsync(ChecklistInterval interval, CancellationToken cancellationToken = default)` - MES not reached, refused, or answered something unreadable; the message says which.
  - Calls: `JArray.Load`
- `public async Task<(bool Accepted, string AcknowledgementId, string Message)> UploadChecklistAsync(ChecklistSubmissionRecord record, CancellationToken cancellationToken = default)`
  - Calls: `Field`
- `private static string Field(string message, string name)`

#### File `Nova.Wpf.App/Services/Twincat/Unit/AuditResultWatcher.cs`

**class `AuditResultWatcher`** - The results of the two audit procedures that are not finished units, taken from the PLC and uploaded to HIVE while their planned downtime is on: PD-13 CCD Repeatability Testing (S3.4 V3.0): each capture the PLC counts (symbol map: Calibration.Repeatability). The first is kept; from the second on the spread so far, `{gantry}_delta_x_test{n}` and `_y_`, is uploaded and counts one towards the round.; PD-14 Dispensing Pose Calibration (S3.5 V3.0): the results of one whole calibration (Calibration.Pose). Every result is checked against its Spec Limits row; one out of spec, or a machine alarm during the calibration, and nothing is uploaded and the OSS is told. All good: one upload, under the scanned test SN.; Both go through `HiveService.SendUnit`, which adds the audit keys, so the gateway's 1024 / 1025 answers count as success. With a section blank in the map its procedure only changes the HIVE state, and the startup warnings say so.

- `public AuditResultWatcher(TwincatPlcConnection plc, PlcSubscriptions subscriptions, HiveService hive, HiveUnitDataBuilder builder, PlcSymbolMap map)`
- event `EventHandler<string> Message` - Raised, on a worker thread, with a message the OSS has to see (a calibration that was not uploaded).
- property `bool RepeatabilityWired`
- property `bool PoseWired`
- `public void Start()`
  - Calls: `_captures.Start`, `_calibrations.Start`
- `private AuditSession Active(string code)`
- `private void OnCaptures(int captures)`
  - Calls: `Active`, `Log`, `PlcValues.Read`, `GantryOf`, `Format`, `RepeatabilityRun.Key`, `_builder.BuildAudit`, `LimitKind`, `_hive.SendUnit`, `_hive.UnitProcessed`
- `private string GantryOf(double? station)` - "front" / "rear" by the station that made the capture; station 1 when the PLC does not say.
- `private void OnCalibrationDone(int calibrations)`
  - Calls: `Active`, `Tell`, `_hive.FailAudit`, `_builder.LimitsOf`, `LimitKind`, `Format`, `Log`, `_builder.BuildAudit`, `_hive.SendUnit`, `_hive.UnitProcessed`
- `private static AeLimitKind LimitKind(AuditSession session)` - The limits an audit is judged by: the CPK or GRR table when it has the row, else Production.
- `private void Tell(string message)`
  - Calls: `Log`
  - Raises: `Message`
- `private static string Format(double value)`
- `private static void Log(LogType type, string message)`

#### File `Nova.Wpf.App/Services/Twincat/Unit/DryRunLogToHive.cs`

**class `DryRunLogToHive`** - In the 24-hour dry run, each row of the PLC's DryRun custom log is one finished unit: it is reported to HIVE, which also writes it into the remote qualification log. While the dry run is off nothing happens here; the row only goes to its CSV file.

- `public static void RowReceived(DryRunLogModel row, HiveUnitDataBuilder builder, HiveService hive)`
  - Calls: `DryRun.UnitFinished`, `hive.SendUnit`, `builder.BuildDryRunUnit`

#### File `Nova.Wpf.App/Services/Twincat/Unit/HiveUnitDataBuilder.cs`

**class `HiveUnitDataBuilder`** - Collects what HIVE is told about one finished unit - its machine_data payload (Audio SW DFM v5.4 S1.2, slides 15 to 19). Where each key comes from: unit_sn, pass, unit_ct, failure_code, fixture_id, head_id, first_vision_tossing_NG: the PLC's unit record (symbol map: Status.UnitDoneSerial, UnitRecord).; input_time, output_time, output_ct: worked out here. output_time is when the PLC counted the unit, input_time is that less the cycle time, output_ct is the time since the unit before (0 for the first, at most 3600 - S1.2.3).; every process parameter (temperatures, pressures, counts, ...): the symbol map's Parameters, by the key HIVE wants - the same list Home's Parameter Dashboard shows. A new value is its PLC variable and a line in the map, no code change.; limits: the Config > Spec Limits (Production) row of the same name.; glue_sn, valve_sn, nozzle_sn, valve_manufacturing_date: the consumables the planned-downtime procedures recorded, per gantry ("front_" / "rear_" on a D-SCUD).; w, b, R2, purge_idx: the glue figures behind Data > Glue, when the PLC gives any.; last_weigh_time_{gantry}_path{n} (serials) and last_glue_weight_{gantry}_path{n} (data, mg): the latest weighing of each gantry and glue path (S2.4.4.5 page 5); all of them, with last_dispense_rate, "N/A" for path1 of each gantry while the weighing is not mapped. last_dispense_rate (mg/s, the latest calibration result) has no source yet and is left out.; station_id, mac_addr, machine_type, sw_version, ver_dig, limits_version, sequence: this machine's own settings.; A key whose source is not there is left out of the payload - never filled in with a stand-in value - and HIVE's own check then names it as missing.

- `public HiveUnitDataBuilder( TwincatPlcConnection plc, PlcSymbolMap map, HiveSettings hive, IMachineSettingsService limits, IConsumableStore consumables, IDispenserDataService dispenser, string stationId, string limitsVersion)`
  - Calls: `ReadMacAddress`
- property `string UnavailableReason` - Why no unit can be reported, or null when the PLC gives what a unit needs.
- `public IEnumerable<string> SettingWarnings()` - Keys the payload needs from this machine's settings that are not set, for the startup warnings.
  - Calls: `VersionDigits`
- `public HiveUnitData Build(string serial, DateTime outputTime)` - The finished unit the PLC is holding now. Null when it cannot be reported - no serial number, no result or no cycle time - which is written to the log. Call in the order the units finish: output_ct is the time since the last call.
  - Calls: `Skip`, `AddMachineKeys`, `AddUnitRecord`, `AddParameters`, `AddConsumables`, `AddGlueFigures`, `AddLimits`, `AddAoiStates`
- `public HiveUnitData BuildDryRunUnit(Nova.RemoteQualification.DryRunUnit dryRun, bool pass, int? station)` - One unit of the 24-hour dry run (remote qualification). Its serial number and times come from `dryRun`, its result and station from the PLC's DryRun log.
  - Calls: `AddMachineKeys`, `AddParameters`, `AddConsumables`, `AddGlueFigures`, `AddLimits`
- `public HiveUnitData BuildAudit(string serial, DateTime time, IDictionary<string, double> values, AeLimitKind limitKind)` - The payload of one audit result that is not a finished unit: a CCD repeatability delta (S3.4) or a pose calibration (S3.5). It carries this machine's own keys, the given values, and the limits of the Spec Limits rows of the same names - `limitKind` first, then Production. HIVE adds hive_state and the audit keys when it is sent.
  - Calls: `AddMachineKeys`, `LimitsOf`
- `public IDictionary<string, HiveLimit> LimitsOf(IEnumerable<string> keys, AeLimitKind kind)` - The spec limits of these keys: the row of the same name in `kind`, else in Production.
  - Calls: `Log`
- `private void AddAoiStates(HiveUnitData unit)` - S16 Glue Path AOI Inspection State Tracking X4: one key per dispensing pose. A code with leading zeros loses them by being a number (0111222 goes out as 111222, rule 2); its limits are its Spec Limits row, added by `AddLimits`. A pose whose code is missing goes out as 0 with both limits fixed at 1111111 (rule 1).
  - Calls: `Try`, `Log`
- `private void AddMachineKeys(HiveUnitData unit)` - The keys that describe this machine rather than the unit (slide 15).
  - Calls: `VersionDigits`
- `private void AddUnitRecord(HiveUnitData unit)` - What the PLC holds for the unit besides its result and cycle time.
  - Calls: `Try`, `Log`
- `private void AddParameters(HiveUnitData unit)` - Every process value the PLC publishes, under the key the symbol map gives it.
  - Calls: `Try`
- `private void AddConsumables(HiveUnitData unit)` - The glue, valve and nozzle each gantry is fitted with (slides 16 and 18).
  - Calls: `Prefix`, `ValveManufacturingDate`
- `private void AddGlueFigures(HiveUnitData unit)` - The regression of each gantry's last calibration, its last weighing and its purge index (slide 18), from the same figures Data > Glue shows.
  - Calls: `GlueGantryNames`, `CountersMapped`, `Prefix`, `HivePayload.Time`, `Log`
- `private IEnumerable<string> GlueGantryNames()` - The gantries of the symbol map's Glue section, else of the consumables ("Front", "Rear").
- `private bool CountersMapped(string gantry)` - True when the PLC gives the gantry's produced, long purge, short purge and weighing counters.
- `private void AddLimits(HiveUnitData unit)` - The spec limits of every number in the payload that has a row in Config > Spec Limits (Production).
  - Calls: `Log`
- `private static string Prefix(string gantry, int gantryCount)` - "front_" / "rear_" on a machine with two gantries (slide 16); nothing with one.
- `internal static double? VersionDigits(string softwareVersion)` - Slide 15: "keep only numeric values from the SW version name and add decimal between version numbers and YYMMDD" - APL_1.0.1.1_251216_POR is 1011.251216.
- `internal static string ValveManufacturingDate(string valveSn)` - Slide 18: YYMMDD parsed from the standard valve SN XXX-YYY-001_YYMMDD.
- `private static string ReadMacAddress()` - The MAC address of the adapter this machine talks to the network with, as "C4:84:FC:07:3D:7D". Read from the adapter, not configured.
- `private static T Try<T>(Func<T> read, string what)` - One optional PLC value: a blank map entry or a failed read leaves the key out.
  - Calls: `Log`
- `private static void Skip(string why)`
  - Calls: `Log`
- `private static void Log(string message)`

#### File `Nova.Wpf.App/Services/Twincat/Unit/PlcEventCounter.cs`

**class `PlcEventCounter`** - An event the PLC reports by counting one variable up (a finished unit, a finished weighing). Each step up is handed on, in order, on a worker thread, where the handler may read the PLC: the PLC holds the event's data until it counts the next one. The counter is an ADS notification watched for the life of the HMI. The value it has when first seen is the starting point, not that many events, and a counter that goes down (a PLC restart) is a new starting point. A DINT or a UDINT both read as 32 bits.

- `public PlcEventCounter(PlcSubscriptions subscriptions, string symbol, string what, Action<int> handler)`
- property `bool IsWired`
- `public void Start()`
  - Calls: `Report`, `_subscriptions.Watch`
- `private void Report()` - Runs on the ADS thread: nothing slow, the handler runs on a worker.
  - Calls: `_subscriptions.TryGet`, `Deliver`
- `private void Deliver(int events)`

#### File `Nova.Wpf.App/Services/Twincat/Unit/PlcUnitDoneWatcher.cs`

**class `PlcUnitDoneWatcher`** - What happens when the PLC finishes a unit. The PLC counts finished units up in one variable (symbol map: Status.UnitDoneCount) and holds the unit's data until the next one; for each step up this saves the unit's production row (UnitRecord) into TEAL_Master - the rows the Home I/O summary and the Data page's I/O, Tossing and Yield tabs read,; saves its measured coordinates (Coordinates) for the Data page's Axis tab,; sends it to HIVE as machine_data (`HiveUnitDataBuilder`, `HiveService.SendUnit`),; hands it to HIVE (`HiveService.UnitProcessed`) for the debug-unit limits and the audit rounds.; Each part runs only when its variables are mapped. With the counter blank nothing is watched - the PLC has no such signal yet - and the startup warnings say so. When the counter jumps by more than one (several units in one notification) only the last unit's data is still in the PLC: that one is saved, and every one is counted for HIVE.

- `public PlcUnitDoneWatcher( TwincatPlcConnection plc, PlcSubscriptions subscriptions, HiveService hive, PlcSymbolMap map, IProductionRecorder production, MachineRecordStore coordinates, HiveUnitDataBuilder unitData = null, NgStatistics ngStatistics = null, Action<HiveUnitData> beforeSend = null, Action<string, bool> unitPassed = null, Func<StationProfile> stationProfile = null)`
- property `bool IsWired` - False while the PLC has no finished-unit counter in the map.
- `public void Start()`
  - Calls: `_counter.Start`
- `private void OnUnitsFinished(int units)` - Runs on a worker thread, in order: the PLC still holds the last unit's data.
  - Calls: `PlcValues.Read`, `RecordProduction`, `RecordCoordinates`, `SendToHive`, `CountForNgRule`, `_hive.UnitProcessed`
- `private bool? CountForNgRule(string serial)` - T6: the unit's final result goes to the 3 consecutive / 5 total NG count, with the station that dispensed it and its failure code. Needs UnitRecord.Pass.
  - Returns: The unit's result, or null when the PLC does not give one.
  - Calls: `_ngStatistics.UnitFinished`
- `private void SendToHive(string serial, DateTime now, int units)` - The unit's machine_data payload (DFM S1.2). The values are read here, while the PLC still holds them; the upload itself runs behind, so it does not hold up the next unit. Before `HiveService.UnitProcessed`, so an audit unit carries the operator it was tested by.
  - Calls: `_unitData.Build`, `_hive.SendUnit`
- `private void RecordProduction(string serial, DateTime now)`
- `private void RecordCoordinates(string serial, DateTime now)`
  - Calls: `PlcValues.Read`
  - Raises: `_stationProfile`

**class `RecordedCoordinateDataSource`** - `ICoordinateDataSource` over the coordinates `PlcUnitDoneWatcher` saved for each finished unit.

- `public RecordedCoordinateDataSource(MachineRecordStore store)`
- `public System.Threading.Tasks.Task<IReadOnlyList<CoordinateRecord>> QueryAsync(DateTime start, DateTime end)`
  - Calls: `MachineRecordStore.Field`

#### File `Nova.Wpf.App/Services/Twincat/Unit/ProductionLogRecorder.cs`

**class `ProductionLogRecorder`** - Saves each row of the PLC's production custom log (`ProductionLogModel`) as one [ProductionData] row - the rows Home and the Data page read. It is the `rowHandler` of `PlcCustomLogBridge`; the CSV row is written as before. The log row carries no time: the row is saved as finished when the HMI takes it, which the bridge does within milliseconds of the PLC logging it (or on start-up, for a row logged while the HMI was away), and started one cycle time earlier - the same as `PlcUnitDoneWatcher` does. Shift and date come from the shift of that time.

- `public ProductionLogRecorder(IProductionRecorder recorder)`
- `public void OnRow(string key, object model)` - Matches `PlcCustomLogBridge`'s row handler: other logs are ignored.

#### File `Nova.Wpf.App/Services/Twincat/Unit/UnitUploadNgSignal.cs`

**class `PlcPulse`** - Pulses an HMI-owned BOOL of the symbol map: TRUE, then FALSE after the pulse length. The PLC acts on the rising edge. Pulses of one signal follow each other, never overlap.

- `public PlcPulse(TwincatPlcConnection plc, string mappedSymbol, int milliseconds, string what)`
- property `bool IsWired` - False while the map leaves the signal blank: nothing is written.
- `public void Fire(Action before = null)`

**class `UnitUploadNgSignal`** - S12 Data Upload Process Flow: a unit HIVE failed, or did not confirm after its tries, must not go to the next station. The HMI tells the PLC (symbol map: Process.UnitUploadNg, with the unit's serial number in Process.UnitUploadNgSerial) and the PLC diverts it to the NG conveyor. The upload runs behind the unit and "does not gate the unit" (DFM slide 14): whether the PLC holds the unit until the answer is there is the PLC's decision. With the signal blank in the map nothing is written and the startup warnings say so.

- `public UnitUploadNgSignal(TwincatPlcConnection plc, HiveService hive, ProcessSymbols symbols, int pulseMilliseconds)`
- property `bool IsWired`
- `public void Start()`
- `private void OnUnitDataResult(object sender, HiveUnitResult result)`
  - Calls: `_pulse.Fire`

#### File `Nova.Abstractions/Services/Hive/IHiveControl.cs`

**interface `IHiveControl`** - The HIVE Control tab of the Setting page (S4.1 Extra Log for Hive Remote Qualification, page 5), and what other screens need to know about the HIVE state. "HIVE IS LINE CRITICAL. HIVE CANNOT BE DISABLED WITHOUT AME APPROVAL IN ADVANCE." Disabling is only for a network fault or an incomplete HIVE setup, needs Level 3 and a second approval, and is recorded with both names and the reason.

- event `EventHandler Changed` - Raised when any of the above changes. May be raised on any thread.

#### File `Nova.Abstractions/Services/Hive/IHiveStateHistory.cs`

**class `HiveStateChangeRecord`** - One HIVE state change: the state the machine went into, and when.

- property `DateTime Time`
- property `int State` - 1 running, 2 idle, 5 downtime.
- property `string Code` - The error code sent with a state 5 change, e.g. "PD-02". Null otherwise.

**interface `IHiveStateHistory`** - The state changes the machine has made, for the Home page's State Changes chart (Audio SW DFM v5.4 slide 43: "shows past 7 days' state data"). Implemented over [HealthData] (Master.Repository's HealthStateHistory); state 0 is a time with no record.

- `Task<IReadOnlyList<HiveStateChangeRecord>> GetStateChangesAsync(DateTime start, DateTime end)` - Every change from `start` to `end`, oldest first, plus the last change before `start` when there is one, so the caller knows what state the machine was in at the start.

#### File `Nova.Abstractions/Services/Hive/IHiveStatePrompt.cs`

**interface `IHiveStatePrompt`** - The HIVE state as the indicator bar shows it, and the pop-ups that let a level 2/3 operator change it (Audio SW DFM v5.4, slides 47 and 49). The dialogs are WPF windows, so they live in Nova.Hive; this contract is what the shell view model uses to open them. Without a PLC nothing implements it and the HIVE chip stays read-only.

- event `EventHandler<HiveState> StateChanged` - Raised on the UI thread after the state changed, for any reason.

---

# Part C - Negative scenarios: questions and answers

Each scenario is a situation that can really happen on the line: the question, what the software does, and what to do. The answers come from reading the code; they were not tested on the machine. **GAP** means the software has no protection for this case today.

Scenarios 3 to 6 need the finished-unit signals of the PLC. They are not connected yet, so today they can only happen after that is done.

## C1. Real scenarios

**Scenario 1: The alarm was reset and the machine runs again, but HIVE is still red. Is it broken?**
- **What happens:** This is correct. RESET clears the alarm in the PLC, but only an operator with a badge can end a HIVE downtime.
- **What to do:** Click the HIVE chip, choose Running and swipe a Level 2 or 3 badge. If nobody does this, HIVE counts the whole time as downtime although the machine produces.

**Scenario 2: IT restarts the HIVE server for 30 minutes and nobody told production.**
- **What happens:** State and error messages wait in `HivePending.json` and are sent when the server is back, in the right order. Nothing is lost. If a production unit finishes in that time, it is tried 3 times and HIVE goes to downtime `X03IPOO-01`.
- **What to do:** Wait until the chip shows connected, then choose Running with a badge. The waiting messages go out by themselves, up to 5 minutes later. For planned work, HIVE can be switched off on the HIVE Control tab, but then the messages of that time are **not** sent later.

**Scenario 3: Vision is set to save bigger pictures. Suddenly there is downtime `X03IPOO-01` every few minutes, but the network is fine.**
- **What happens:** The picture zip is now too big to upload in 2 seconds, or the gateway refuses it as too large (413). The HMI does not check the size first (**GAP**).
- **How to see it:** Open the HIVE log `MachineData\yyyyMMdd\hour_HH.log`. "no 200/201 within 2 s" means too slow. "413" means too big.
- **What to do:** Too slow: raise `HiveUnitTimeoutMs`. Too big: make the pictures smaller, or ask the HIVE team for a higher limit. Units refused with 413 are not sent again.

**Scenario 4: After a software update every unit is good, but the machine shows "consecutive NG" `P99DSOO-01`.**
- **What happens:** HIVE does not accept the new payload, for example because of a new or renamed key. Each refused unit counts as NG. After 3 in a row on the same station HIVE goes to downtime.
- **How to see it:** The downtime text says "Upload HIVE Data Error" behind each serial number. The HIVE log has the gateway's answer with the reason.
- **What to do:** Correct the key in `PlcSymbols.json` (`Parameters`) or in `HiveUnitDataBuilder`, or have it added in HIVE. Test one unit before the full run.

**Scenario 5: The network is slow. HIVE saved the unit, but the answer came too late.**
- **What happens:** The HMI does not know that HIVE has the unit, so it sends the same unit again and goes to downtime. The unit can be in HIVE twice (**GAP**).
- **What to do:** Search the serial number in HIVE before sending anything by hand.

**Scenario 6: One gantry makes 5 bad units over the whole shift, never 3 in a row.**
- **What happens:** The total also counts: at 5 NG on one station HIVE goes to downtime `P99DSOO-01`. Good units in between do not reset the total. The counts are kept after an HMI restart.
- **What to do:** Find the cause, then choose Running with a badge. The counts of all stations start again.

**Scenario 7: The PLC programmer adds a new alarm. HIVE now reports "Others" for it.**
- **What happens:** The new code is not in `HiveErrorCodes.csv`. It is sent as `O99OOOO-01` and always counts as downtime, even if it is only a warning.
- **What to do:** Add the code to `C:\TEAL\Data\HiveErrorCodes.csv` and restart the HMI. The error log shows the missing code.

**Scenario 8: Someone corrects a text in `HiveErrorCodes.csv` with Excel. Now a serious alarm does not put HIVE into downtime.**
- **What happens:** The new text contains a comma. The HMI splits the line there, reads `StopsMachine` from the wrong column and takes the alarm as a warning (**GAP**: no message).
- **What to do:** Remove the comma from the text and restart. Keep a copy of the file before every change.

**Scenario 9: The PC restarts because of a Windows update while HIVE is in downtime.**
- **What happens:** HIVE starts again in downtime, from `HivePending.json` or `LatestHiveState.ini`. An operator still has to end it. If both files are gone, it starts in Idle and the downtime is forgotten.
- **What to do:** Compare the chip with the last state in HIVE after an unplanned restart.

**Scenario 10: Maintenance moves an axis in manual and causes alarms. Later someone asks why HIVE shows nothing.**
- **What happens:** HIVE is off during manual work, on purpose. Alarms that start and end in manual are never sent. They are still on the Alarm page.
- **What to do:** Choose a planned downtime (PD-01) before the work, so HIVE shows the reason. An alarm still standing at the end of manual is reported then, and causes downtime.

**Scenario 11: The PLC is stopped for a program download during production.**
- **What happens:** HIVE keeps its last state, for example Running, although the machine stands still (**GAP**). Units finished while the connection is away are not sent.
- **What to do:** Set a planned downtime before the download.

**Scenario 12: MES is down in the morning. The operator chooses Running and HIVE goes back to downtime every time.**
- **What happens:** On each change to Running the HMI asks MES to check the hash keys. Without an answer it raises `X02IPOO-01`.
- **What to do:** Get MES running. Only if the customer agrees, set `HiveHashCheckOnMesError` to `ignore` and restart; set it back afterwards.

**Scenario 13: The dry run is switched on while units are still in the machine. The count is wrong at the end.**
- **What happens:** Those units have no serial number from `UUID.dll`, so they are left out and logged.
- **What to do:** Empty the machine, switch the dry run off and on, and start again.

**Scenario 14: The night shift has a Level 1 operator only. An alarm stops the machine.**
- **What happens:** The operator can close the pop-up (`AlarmPopupCloseLevel` is 1), but cannot choose Running. HIVE stays in downtime until somebody with Level 2 comes.
- **What to do:** Have a Level 2 badge holder on every shift.

**Scenario 15: The disk is full after some months.**
- **What happens:** The machine runs and messages are still sent, but logs and the waiting queue cannot be saved. A restart then loses waiting messages. The picture zips are a likely cause: nothing deletes them (**GAP**).
- **What to do:** Delete old zips by hand or with a Windows task. Check the free space regularly.

**Scenario 16: Gantry 1 has an alarm and gantry 2 goes on. Should HIVE be down?**
- **What happens:** With the `Sequences` section in `PlcSymbols.json`, the first alarm of gantry 1 puts HIVE (00) into downtime. After an operator chooses Running, 00 is running with `degraded_status` "degraded" and sequence 21 stays down until its alarm is cleared. More alarms of gantry 1 then open no pop-up.
- **What to do:** If every sequence always goes down together, the section is missing in `C:\TEAL\Data\PlcSymbols.json`.

## C2. More questions: what if...?

### C2.1 Payload size and content

**What if the payload is too big?**
**GAP: the HMI has no size check.** It does not measure, split or shorten a message. What happens depends on the gateway:

| The gateway... | Result in `HiveClient` | Sent again? |
|---|---|---|
| answers 413 (too large) or any other 4xx | the message is dropped; the full JSON goes to the error log. A unit also causes downtime `X03IPOO-01` | **no** |
| takes too long | "no 200/201 within 2 s"; tried 3 times, then downtime `X03IPOO-01` | yes, every 5 minutes for 3 days |
| closes the connection or answers 5xx | same as "takes too long" | yes |

What to do: find the size limit with the HIVE team; it is not in this code. The picture zip is normally the big part, not the JSON. To protect against it, check `new FileInfo(zip).Length` in `UnitImagePackager.Attach` before `BlobFiles.Add`.

**What if the picture zip is big but allowed?**
The 2 seconds of `HiveUnitTimeoutMs` cover the whole upload, zip included. A slow network then causes downtime although nothing is wrong. Raise `HiveUnitTimeoutMs`. A later retry from the queue has a fixed limit of 10 seconds, so a zip that needs longer than that never gets through.

**What if the payload has more keys than HIVE knows?**
The HMI sends every key it has and does not check the names. HIVE may answer `"Result":"FAIL"` with 200. The outcome is then `Refused`: no downtime and no retry; the unit counts as NG, and `Process.UnitUploadNg` is pulsed if it is mapped. Remove the key from `Parameters` or from `HiveUnitDataBuilder`.

**What if a required key is missing?**
The key is left out, never filled in, and the unit is still sent. HIVE decides. Missing `station_id`, `limits_version`, `ver_dig` and `mac_addr` are listed in the startup warnings.

**What if serial number, result or cycle time is missing?**
`HiveUnitDataBuilder.Build` returns null and the unit is **not sent**. The reason is in the log. There is no downtime and no NG signal. The same happens when the cycle time is negative.

**What if a value is empty, null or not a number?**
Empty texts and nulls are left out. **GAP:** a number that is NaN is not filtered; it goes out as the text `"NaN"`. This can happen for `R2` when the PLC does not report it.

**What if a value is outside its limit?**
The HMI does not check it. It sends the value and the limit, and HIVE judges. `pass` comes from the PLC only.

**What if a limit has no matching value, or is not a number?**
The limit is left out (`HivePayload.MachineData`, `AddLimits`). No error is shown.

**What if a failed unit has no failure code?**
`failure_code` is not sent and the log says so. A passed unit always gets "NA".

**What if the same unit is sent twice?**
**GAP: the HMI does not check for a repeated serial number.** It can happen by itself: the gateway saves the unit but answers after 2 seconds, so the HMI sends it again. HIVE has to recognise the repeat.

**What if there are special characters or Chinese text?**
The JSON is built with a library and sent as UTF-8, so quotes and Chinese text are safe. A **comma** inside `HiveErrorCodes.csv` is not safe, see C2.4.

### C2.2 Gateway and network

**What if the gateway cannot be reached?**
State and error messages wait in the queue: next try in 5 minutes, for up to 3 days. A production unit is tried 3 times, then HIVE goes to downtime `X03IPOO-01` and the unit joins the queue. The chip shows disconnected after the next check (every 30 seconds).

**What if it is down for more than 3 days?**
The message is removed and written to the HIVE log with "given up after 3 days". It is not sent any more; it has to be sent by hand from the log.

**What if the gateway comes back?**
The queue empties by itself, in order. **The downtime stays**: an operator must choose Running with a badge. The unit also stays marked NG if the PLC already diverted it.

**What if the gateway answers 401, 403, 408 or 429?**
**GAP:** every 4xx counts as "the message is wrong". 408 (timeout) and 429 (too many requests) are only temporary, but the message is still dropped. To change it, exclude those two where `Post` sets `IsClientError`.

**What if the gateway answers 200 with an unreadable answer?**
It counts as accepted (`RefusedBecause` returns null).

**What if one state message always gets a 5xx?**
It stays first in the queue and holds back all later state and error messages for up to 3 days. Units are still sent.

**What if a waiting unit fails again?**
Everything waiting is moved back by 5 minutes, state messages too. So one bad unit can delay them.

**What if `HiveGatewayUrl` is wrong?**
It looks the same as an unreachable gateway. Look for "no answer" in the HIVE log. A wrong path usually gives 404, which is a 4xx: the messages are **dropped**.

**What if many units finish while the gateway is slow?**
They are sent one after another, so they wait in memory. **GAP:** there is no maximum. Units not tried yet are not in `HivePending.json` and are lost if the HMI closes.

### C2.3 HMI, files and disk

**What if the HMI closes while messages are waiting?**
Queued messages are in `HivePending.json` and go out after the next start.

**What if `HivePending.json` is damaged?**
It is logged, the HMI starts with an empty queue, and the file is replaced at the next message. The old messages are lost; copy the file before restarting if you need them.

**What if `LatestHiveState.ini` is missing or damaged?**
HIVE starts in Idle, unless a state is still waiting in the queue. **A downtime from before is then forgotten.**

**What if the disk is full or the folder is write-protected?**
Sending goes on. "Could not write..." is in the error log, but the queue is only in memory then. HIVE cannot be switched on or off, because `HiveControl.json` cannot be saved; the tab shows the reason.

**What if the picture zip is deleted before it was sent?**
The unit is dropped ("blob file not found") and not tried again. The first time, this also causes downtime.

**What if no picture is found for the unit?**
The unit is sent without a zip and an error is logged. `PictureQuantityCheck` may raise `V99VSOO-01`.

**What if the zip folder fills the disk?**
**GAP:** nothing deletes the zips. `DeleteFilesJob` only deletes CSV files.

**What if HIVE is switched off for some time?**
New messages are not kept for later: they are only written to the log with "not sent". Messages that were already waiting are still sent.

### C2.4 Alarms and states

**What if an alarm code is not in `HiveErrorCodes.csv`?**
It is sent as `O99OOOO-01` "Others" and **counts as a stopping alarm**, so HIVE goes to downtime. The error log names the missing code.

**What if the CSV file is missing?**
Every alarm is then "Others", and so every alarm is downtime. The error log says so at start.

**What if a text in the CSV contains a comma?**
**GAP:** the line is split at every comma, quotes do not help. The columns shift, `StopsMachine` is read from the wrong column, and a stopping alarm can become a warning without downtime. Do not use commas in the texts.

**What if a line has fewer than 6 columns, or a code is there twice?**
A short line is ignored and logged. For a repeated code the last line wins, without a message.

**What if two alarms come at the same time?**
The first one becomes the cause of the downtime. The second gives its own pop-up, and its own error message when it is cleared.

**What if the alarm is cleared before the operator confirms it?**
The error message is sent and HIVE stays in downtime. The pop-up still waits for the badge.

**What if the machine stops without an alarm?**
After 3 seconds HIVE goes to downtime with "The machine stopped without an alarm".

**What if the connection to the PLC is lost?**
**HIVE keeps its last state.** No downtime is raised for it. Units finished in that time are not sent; when the connection returns, only the last unit's data can be read.

**What if the HMI was closed while units finished?**
They are not sent. The first counter value after a start is only the starting point.

**What if the unit counter goes back to 0 (PLC restart)?**
The HMI takes the new value as its starting point and counts on. Nothing is sent for the step back.

**What if the operator chooses a state that is not allowed?**
The button is refused and the reason shown (`CheckManualChange`). The badge is checked too: without the right level nothing changes.

**What if a fault happens during manual operation?**
It is only logged. An alarm that is still standing when manual ends is reported then.

### C2.5 MES and dry run

**What if MES does not answer (10 seconds) or answers something unreadable?**

| Check | What happens |
|---|---|
| hash keys, on Running | downtime `X02IPOO-01`; none if `HiveHashCheckOnMesError` is `ignore` |
| machine state report | only logged; not sent again |
| glue staging request | only logged; not sent again for that cartridge |
| pot life | the last answer counts down for 10 minutes, then unknown |

**What if `MesUrl` is blank?**
All these checks are skipped and production goes on. This is only written to the log.

**What if MES says the hash keys are wrong?**
Downtime `O99OOOO-01` with the text from MES. Upload the right keys with PD-15.

**What if a dry run unit finishes but was never seen entering?**
It is logged and left out, never given another unit's serial number. This happens when the dry run is switched on while units are already inside.

**What if the HMI restarts during the dry run?**
The dry run is off afterwards and the units inside are forgotten. Empty the machine and start again.

**What if `UUID.dll` fails for one unit?**
That unit is left out and logged. The others go on.
