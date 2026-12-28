# HIVE test results

Run on 2026-12-29 against the working copy, cases from [HIVE_Test_Cases.md](HIVE_Test_Cases.md).

| | Cases | Pass | Changed in v5.6 | Question | Fail |
|---|---|---|---|---|---|
| Before the fixes | 106 | 82 | 5 | 4 | 15 |
| After the fixes | 118 | 104 | 5 | 4 | 5 |

The twelve new cases cover the fixes. PD04-04, PD04-05, PD11-07, PD12-08, PD14-06 and PD17-04 were also extended or changed to fit them.
Not run: 2 cases, and NT-01 to NT-05.

**What was tested:** the real `Nova.Hive` code and dialogs, driven like an operator would (buttons, badge and scanner
input), and the app's hash key, nozzle, valve and MES classes compiled from their source. The PLC, HIVE gateway, MES and
badge list were local stand-ins. The complete HMI was not started, because its configuration points at a real PLC.

**Run again:** `Tests\Nova.Hive.Tests\Run-HiveTests.ps1` (all), or with the start of an ID, e.g. `Run-HiveTests.ps1 PD-A`.

## Not working on the machine until the PLC provides the variables

These entries are blank in `PlcSymbols.json`, both the shipped one and the one in this PC's `C:\TEAL\Data`. The cases passed because the test stands in for the PLC.

| Entry | Without it |
|---|---|
| `Status.UnitDoneCount`, `Status.UnitDoneSerial` | Units are not counted: no 5 unit pop-up in PD-17, no 10 unit limit in unplanned downtime, no "Continue test?" pop-up and no `machine_data` in a LAD test |
| `Process.HmiStopRequest` | "The PLC is asked to stop" has no effect: the machine is not stopped after the 5 units, after a LAD test, or at 0 h nozzle health |
| `ThirdPartyDevices.Dispenser.Members.SerialNumber` | PD-04 says the PLC does not give the controller's SN, and it is scanned as before |

## Defects

### Planned downtime: fixed

| # | Cases | Was | Now |
|---|---|---|---|
| 1 | PD-A14, PD-A17 to PD-A22, PD15-03 | An HMI restart forgot the PD code | The code, the unit count and the LAD test are kept in `HiveDowntime.json`, beside `LatestHiveState.ini`. PD-13 and PD-14 keep the code, but the test has to be started again |
| 2 | PD17-04 | The 5 unit warning came once | It comes at every unit from the 5th, one pop-up at a time, and the PLC is asked to stop |
| 3 | PD14-06, PD14-07 | PD-17 could not follow a finished pose calibration | It can, but not after a failed one |
| 4 | PD11-07, PD11-10 | After Cancel ended a LAD test, more units went to HIVE as ordinary units | They are not sent, the operator is told once, and the PLC is asked to stop. This also applies to PD-13 and PD-14 |
| 5 | PD11-08 | Every unit past the round opened another pop-up | One pop-up per round |
| 6 | PD04-05, PD04-07, PD04-08 | The internal valve SN was scanned | It is read from the controller, with "Read again" when that fails |
| 7 | PD12-08, PD12-10 to PD12-13 | MES was not asked for the nozzle health again | It is asked a minute after the HMI starts, every hour, and at the first Running after a start. At 0 h, or when MES fails the nozzle, HIVE goes to PD-12; choose PD-12 again to do the change. A gantry that is taken out is not checked |

Still open in 7: from a PD-12 the software entered by itself, another planned code (e.g. PD-03) can be chosen, which withdraws the stop request, and PD-17 can follow that one. The specification does not forbid it. The next switch to Running checks the old nozzle again and goes back to PD-12.

### Running, Idle and alarms: not changed

| # | Cases | What happens | Specification | Where |
|---|---|---|---|---|
| 8 | ST-02 | HIVE never goes to Idle after 90 s without units: the check is commented out | DFM p.7, 8; v5.6 p.8, 9 | `HiveStateMachine.CheckIdle` |
| 9 | ST-03 | Pause puts HIVE to Idle at once, not after 90 s | DFM p.47; v5.6 p.59 | `HiveStateMachine.MachineStateChanged` |
| 10 | ST-04 | Start puts HIVE to Running before a unit has entered | DFM p.47; v5.6 p.59 | same |
| 11 | ST-15 | Changed to Running by hand while the alarm still stands: HIVE stays Running although the machine is in alarm | Inferred from DFM p.7, 8 (Running means units are processed) | `HiveStateMachine.ChangeManually` |
| 12 | UD-06 | Confirming the pop-up of a warning that does not stop the machine puts HIVE into Downtime. No code in the shipped `HiveErrorCodes.csv` is marked as not stopping, so this appears only once one is | DFM p.7 | `HiveStateMachine.AlarmAcknowledged` |

8 to 10 look like a deliberate change (the old lines are commented out), but they differ from both DFM versions. Left as they are, as decided on 2026-12-29.

## Questions for the customer

| Case | Question |
|---|---|
| PD-A12 | An alarm comes during planned downtime and the operator confirms its pop-up. The code then changes from, for example, PD-03 to the alarm's code, and the downtime is unplanned from there on: PD-17 can no longer follow. Is that wanted, or should the PD code stay? |
| PD14-03 | S3.5 p.14 disables any manual change during the pose calibration. The software still lets a Level 3 badge change to Running, which is the only way out. Is that accepted? |
| PD-A15 | An alarm comes while the Glue Change dialog is open. HIVE refuses PD-02, but the new glue SN is recorded, so HIVE and the consumables disagree. Keep the SN (the cartridge may be changed) or drop it? From the code, PD-04, PD-08 and PD-12 also save first; they were not run |
| MD-04 | A gateway that does not answer puts HIVE down after 6 s (3 tries of 2 s, as S12 seems to say; its text is cut in extraction). DFM p.14 says 3 s. Which one applies? |

## Differences from v5.4 that match v5.6

- `u_id` is the operator's level (1 to 3), not the badge number.
- PD-01 is "Maintenance" and includes PD-09, which is no longer offered.
- PD-16 is "Dry Run"; PD-18 to PD-21 are new and work as v5.6 p.38 says (PD-B18).

## Not run

| Case | Why |
|---|---|
| PD12-09 | The 4 h / 2 h prompts exist in `GlueWarningMonitor` but were not run |
| PD13-05 | Needs capture times from the PLC |
| NT-01 to NT-05 | Need the machine, the real gateway or MES, or the readers |

## Suspected, not run

- Confirming an alarm pop-up with a repair action changes the code, which seems to restart the count of 10 debug units.

## Every case

| ID | Case | Result | Found |
|---|---|---|---|
| ST-01 | Idle, a unit enters: Running | Pass |  |
| ST-02 | No unit for 90 s: Idle | **Fail** | state 91 s after the last unit is 2 - found: 1<br>state 1 hour after the last unit is 2 - found: 1 |
| ST-03 | Pause while Running: stays Running until 90 s | **Fail** | state right after Pause is 1 - found: 2 |
| ST-04 | Start pressed while Idle, no unit yet: stays Idle | **Fail** | state after Start without a unit is 2 - found: 1 |
| ST-05 | Stopping alarm while Running: Downtime with its code | Pass |  |
| ST-06 | Second alarm while down: no second payload | Pass |  |
| ST-07 | Reset and Start do not leave Downtime | Pass |  |
| ST-08 | Machine stops without an alarm: Downtime | Pass |  |
| ST-09 | GUI Stop: badge first, then Downtime | Pass |  |
| ST-10 | GUI Stop, badge cancelled | Pass |  |
| ST-11 | GUI Stop while down: nothing | Pass |  |
| ST-12 | Payload keys, types and time format | Pass |  |
| ST-13 | u_id of a manual change | Changed in v5.6 | u_id is the operator's level (2), not the badge number: v5.6 changed it |
| ST-14 | Downtime to Running by hand | Pass |  |
| ST-15 | Running by hand while the alarm still stands | **Fail** | state 6 s after changing to Running with the alarm still on is 5 - found: 1 |
| ST-16 | Hash key file cannot be read: Downtime | Pass |  |
| ST-17 | Gateway down: payload kept and sent after a restart | Pass |  |
| UD-05 | Alarm pop-up stays until a badge is read | Pass |  |
| UD-06 | Confirming an alarm that does not stop the machine | **Fail** | state after confirming the warning is 1 - found: 5 |
| UD-01 | Unplanned to planned is prohibited | Pass |  |
| UD-02 | 10 debug units under an unplanned code | Pass |  |
| UD-03 | Manual downtime by selection only | Pass |  |
| UD-04 | Alarm pop-up confirmed with a repair action | Pass |  |
| PD-A01 | The list has every code of the table | Changed in v5.6 | name of PD-01 is "Maintenance" (v5.4: "Daily Maintenance")<br>PD-09 Weekly Maintenance is not in the list: v5.6 merged it into PD-01<br>name of PD-16 is "Dry Run" (v5.4: "24hr Dry Run")<br>also offered: PD-18, PD-19, PD-20, PD-21 (added in v5.6) |
| PD-A02 | Codes are chosen, never typed | Pass |  |
| PD-A03 | Cancel at every step changes nothing | Pass |  |
| PD-A04 | Level 1 refused, Level 2 accepted | Pass |  |
| PD-A05 | A typed badge number is refused | Pass |  |
| PD-A06 | Badge of the wrong length, unknown badge | Pass |  |
| PD-A07 | PD-99 and PD-100 need details | Pass |  |
| PD-A08 | PD-05 only without MES | Pass |  |
| PD-A09 | The same code again is not possible | Pass |  |
| PD-A10 | One planned code to another | Pass |  |
| PD-A11 | Alarm during planned downtime: no second payload | Pass |  |
| PD-A12 | Alarm pop-up confirmed during planned downtime | Question | the downtime changes from PD-03 to M03CVSO-01; Planned downtime is then disabled, so the needle change goes on as unplanned downtime and PD-17 cannot follow |
| PD-A13 | Planned downtime to Running | Pass |  |
| PD-A14 | HMI restarted during PD-02 | Pass |  |
| PD-A15 | Alarm while the PD-02 dialog is open | Question | HIVE refuses PD-02 but the new glue SN is recorded all the same. The specification does not say whether to keep it: the cartridge may really have been changed |
| PD-A16 | Planned downtime reported to MES | Pass |  |
| PD-A17 | HMI restarted during PD-17: limit of 5 units | Pass |  |
| PD-A18 | HMI restarted during a LAD test | Pass |  |
| PD-A19 | HMI restarted during a LAD test: the test goes on | Pass |  |
| PD-A20 | HMI restarted during PD-13 or PD-14: the test has to be started again | Pass |  |
| PD-A21 | No downtime is carried over once HIVE left it | Pass |  |
| PD-A22 | Damaged downtime file | Pass |  |
| PD-B01 | PD-01 Daily Maintenance | Changed in v5.6 | error_message of PD-01 is "Maintenance" (v5.4: "Daily Maintenance") |
| PD-B03 | PD-03 Needle Change | Pass |  |
| PD-B05 | PD-05 Stress Test | Pass |  |
| PD-B06 | PD-06 Laser Calibration | Pass |  |
| PD-B07 | PD-07 Consumable Part Replacement | Pass |  |
| PD-B09 | PD-09 Weekly Maintenance | Changed in v5.6 | not offered: v5.6 merged it into PD-01 Maintenance |
| PD-B10 | PD-10 Glue Weighing | Pass |  |
| PD-B16 | PD-16 24hr Dry Run | Changed in v5.6 | error_message of PD-16 is "Dry Run" (v5.4: "24hr Dry Run") |
| PD-B17 | PD-17 Tuning/Debug Material Run | Pass |  |
| PD-B99 | PD-99 Other | Pass |  |
| PD-B100 | PD-100 Offline Processing | Pass |  |
| PD-B18 | PD-18 to PD-21, the ORBIT codes of v5.6 | Pass |  |
| PD02-01 | Glue change recorded and reported | Pass |  |
| PD02-02 | OK needs the badge and an SN | Pass |  |
| PD02-03 | Typed or short SN refused | Pass |  |
| PD02-04 | Cancel after scanning | Pass |  |
| PD04-01 | Valve with a QR label | Pass |  |
| PD04-02 | SN of another valve model | Pass |  |
| PD04-03 | MES refuses the valve | Pass |  |
| PD04-04 | Valve with an internal SN: MES order | Pass |  |
| PD04-05 | Internal SN is read from the controller | Pass |  |
| PD04-07 | The controller's SN cannot be read | Pass |  |
| PD04-08 | Controller SN not provided by the PLC: scanned | Pass |  |
| PD04-06 | 5 minute check of the internal SN | Pass |  |
| PD08-01 | Material replacement | Pass |  |
| PD08-02 | No PD-17 after PD-08 | Pass |  |
| PD11-01 | LAD starts an audit run | Pass |  |
| PD11-02 | Audit keys in machine_data | Pass |  |
| PD11-03 | Units per round | Pass |  |
| PD11-04 | GRR operators 1, 2, 3 | Pass |  |
| PD11-05 | Continue with the same operator | Pass |  |
| PD11-06 | Cancel ends the test, HIVE stays down | Pass |  |
| PD11-07 | After Cancel the machine may not go on testing | Pass |  |
| PD11-10 | Exit chosen at the end of the round, badge cancelled | Pass |  |
| PD11-08 | One pop-up when more units finish | Pass |  |
| PD11-09 | New TestSeriesID for a new run | Pass |  |
| PD12-01 | Nozzle change with the MES check | Pass |  |
| PD12-02 | First change shows 0000 | Pass |  |
| PD12-03 | Nozzle without a QR label may be typed | Pass |  |
| PD12-04 | Wrong valve: no MES request | Pass |  |
| PD12-05 | MES refuses the nozzle | Pass |  |
| PD12-06 | Health check before the first unit | Pass |  |
| PD12-07 | No health left at the first unit: PD-12 by itself | Pass |  |
| PD12-08 | Nozzle health asked again during production | Pass |  |
| PD12-10 | After the machine went to PD-12 by itself | Pass |  |
| PD12-12 | MES fails the nozzle during production | Pass |  |
| PD12-13 | HMI started while HIVE is Running | Pass |  |
| PD12-11 | One gantry taken out: the other goes on | Pass |  |
| PD13-01 | Repeatability types | Pass |  |
| PD13-02 | Captures per round | Pass |  |
| PD13-03 | Delta against the first capture | Pass |  |
| PD13-04 | Gateway answers for audit units | Pass |  |
| PD14-01 | PD-14 only for Level 3 | Pass |  |
| PD14-02 | Badge and test SN | Pass |  |
| PD14-03 | No other downtime during the calibration | Question | Running can still be chosen (Level 3 badge). S3.5 p.14 says any manual change is disabled; it is also the only way out |
| PD14-04 | Alarm during the calibration | Pass |  |
| PD14-05 | One calibration per run | Pass |  |
| PD14-06 | PD-17 after the finished calibration | Pass |  |
| PD14-07 | No PD-17 after a failed calibration | Pass |  |
| PD15-01 | PD-15 only for Level 3 | Pass |  |
| PD15-02 | Hash Key page only in PD-15 | Pass |  |
| PD15-03 | Hash Key page after a restart in PD-15 | Pass |  |
| PD15-04 | MES refuses the hash keys | Pass |  |
| PD15-05 | MES accepts the hash keys | Pass |  |
| MD-01 | Unit not confirmed by the gateway | Pass |  |
| MD-04 | Gateway does not answer a unit | Question | Downtime 6.1 s after the payload is sent (3 tries of 2 s, after S12). DFM p.14 allows 3 s |
| MD-02 | Planned downtime goes to every sequence | Pass |  |
| MD-03 | Alarm on one dispensing gantry | Pass |  |
| PD17-01 | Which codes PD-17 may follow | Pass |  |
| PD17-02 | PD-10 needs a manual weighing | Pass |  |
| PD17-03 | Pop-up at the 5th unit | Pass |  |
| PD17-04 | Units after the limit | Pass |  |
| PD17-05 | New corrective action, new 5 units | Pass |  |
