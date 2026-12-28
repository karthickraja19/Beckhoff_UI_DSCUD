# HIVE test cases

Test cases for the HIVE reporting of this HMI, written from the specifications and not from the code.
Planned downtime (section 3 to 5) is covered in the most detail. The results are in
[HIVE_Test_Results.md](HIVE_Test_Results.md).

## Sources

| Short name | Document |
|---|---|
| DFM p.N | Audio SW DFM v5.4, page N |
| v5.6 p.N | Audio SW DFM v5.6, page N. Only used to tell a defect from a rule that changed after v5.4 |
| S1.1.2 | S2.2.1 Machine State Reporting to MES V5.0 |
| S3.1 | PD-04 Valve Change V4.1 |
| LAD | PD-11 LAD With HIVE V3.0 |
| S3.3 | PD-12 Nozzle Change V3.0 |
| S3.4 | PD-13 CCD Repeatability Testing V3.0 |
| S3.5 | PD-14 Dispensing Pose Calibration V3.0 |
| S3.6 | PD-15 Hash Key Mismatch V5.0 |

## Verdicts

- **Pass / Fail**: the application was run and does / does not do what the case expects.
- **Changed in v5.6**: differs from DFM v5.4, but matches v5.6, which this software follows.
- **Question**: the specification does not settle it. To be confirmed with the customer.
- **Not tested**: needs the machine, the real gateway or MES, or a source that is not mapped yet.

HIVE states: 1 = Running, 2 = Idle, 5 = Downtime. "Payload" is the `machine_state` JSON received by the gateway.

---

## 1. State rules

| ID | Source | Steps | Expected |
|---|---|---|---|
| ST-01 | DFM p.7, 8 | Idle, a unit enters | Payload 1, `previous_state` 2, no `code` / `error_message` / `error_detail`, no `u_id` |
| ST-02 | DFM p.7, 8 | Running, no unit for more than 90 s | HIVE goes to Idle by itself |
| ST-03 | DFM p.47 | Running, Pause pressed (PLC PAUSE) | HIVE stays Running; Idle only after 90 s |
| ST-04 | DFM p.47, 48 | Idle, Running / Start pressed (PLC AUTO), no unit yet | HIVE stays Idle until a unit enters |
| ST-05 | DFM p.7, 11, 30 | Running, a stopping alarm starts | Payload 5, `previous_state` 1, with `code`, `error_message`, `error_detail` of the alarm |
| ST-06 | DFM p.7 | Down, a second alarm starts | No second payload |
| ST-07 | DFM p.7, 48 | Down, alarm resets and the PLC goes back to AUTO; a unit enters | HIVE stays Down, no payload |
| ST-08 | DFM p.7 | Running, the machine stops with no alarm in the list | Payload 5 with a valid code and message |
| ST-09 | DFM p.47 | Running, GUI Stop, badge read | Badge dialog first; then payload 5 with an error code and the operator |
| ST-10 | DFM p.47 | Running, GUI Stop, badge dialog cancelled | HIVE state not changed by the button |
| ST-11 | DFM p.48 | Down, GUI Stop | No dialog, no payload |
| ST-12 | DFM p.11 | Any payload | Keys and types as the table: integer state, `machine_type`, `sw_version`, `previous_state`, `sequence`, a `*_SHA1` key; time `YYYY-mm-ddTHH:MM:ss.SSS+hhmm` |
| ST-13 | DFM p.11 | Manual change | `u_id` is the operator's badge number |
| ST-14 | DFM p.8, 49 | Down, change to Running by hand | Level 2 badge accepted; payload 1, `previous_state` 5, no error keys |
| ST-15 | DFM p.7, 8 (inferred) | Down with the alarm still standing and the PLC still in ALARM, change to Running by hand | HIVE does not stay Running while the machine cannot process units |
| ST-16 | S3.6 p.21 | Down to Running, a configured hash key file cannot be read | HIVE goes back to 5; the key's name is in `error_detail` |
| ST-17 | DFM p.7 (payload rules) | Gateway not reachable, state changes | Payload kept on disk and sent after a restart; HIVE resumes in that state |

## 2. Unplanned and manual downtime

| ID | Source | Steps | Expected |
|---|---|---|---|
| UD-01 | DFM p.9, 30, 31 | Unplanned downtime, open the state dialog | Planned downtime cannot be chosen, for any PD code |
| UD-02 | DFM p.7 | Unplanned downtime, 10 debug units | Pop-up at the 10th unit |
| UD-03 | DFM p.30, 49 | Manual downtime from Running through the selection steps, badge | Payload 5; code follows the formula `X00XXXX-00[-00]`; nothing is typed |
| UD-04 | DFM p.50 | Alarm pop-up: add a repair action, change the detail, Confirm, badge | Payload 5, `previous_state` 5, code with the repair action, the new detail, the operator |
| UD-05 | DFM p.50 | Alarm pop-up: Confirm, then cancel the badge | Pop-up stays open, no payload |
| UD-06 | DFM p.7, 50 | An alarm configured as not stopping (`StopsMachine` = no) while Running; confirm its pop-up | HIVE stays Running: the alarm did not put it down |

---

## 3. Planned downtime: rules for every code

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD-A01 | DFM p.31, 49 | Compare the list with the table | Every code of v5.4 is offered with its name |
| PD-A02 | DFM p.49 | Open the list | Codes are only selectable, there is no field to type one; OK is disabled until one is chosen |
| PD-A03 | DFM p.49 | Cancel at the state dialog, at the list, and at the badge | HIVE state unchanged, no payload at any step |
| PD-A04 | DFM p.8, 49 | Choose a code, swipe a Level 1 badge, then a Level 2 badge | Level 1 refused with a reason, OK stays disabled; Level 2 accepted |
| PD-A05 | DFM p.37, 49 | Type the badge number by hand (slower than 200 ms) | Refused, text cleared, OK disabled |
| PD-A06 | DFM p.37 | Badge shorter than the nominal length; unknown badge | Refused, OK disabled |
| PD-A07 | DFM p.31 | PD-99 and PD-100 without details | OK disabled until details are entered; details are sent as `error_detail` |
| PD-A08 | DFM p.31 | PD-05 on a machine with MES | Not selectable (non-MES stress test only); selectable without MES |
| PD-A09 | DFM p.7 | In a PD code, choose the same code again | Not selectable, no repeat payload |
| PD-A10 | DFM p.7 | In PD-01, change to PD-03 | Payload 5, `previous_state` 5, code PD-03 |
| PD-A11 | DFM p.7 | In a PD code, a machine alarm starts | No second state 5 payload; the PD code stays |
| PD-A12 | DFM p.9, 50 | As PD-A11, then the alarm pop-up is confirmed with a badge | p.50 sends 5 to 5 with the alarm's code. Not specified: whether the planned code may be lost, as it can never be chosen again |
| PD-A13 | DFM p.8 | PD code to Running, Level 2 badge | Payload 1, `previous_state` 5, no error keys |
| PD-A14 | DFM p.7, 31 | HMI closed and started again during PD-02 | Still Down, and still known as PD-02: PD-17 can be chosen |
| PD-A15 | DFM p.9, 37 | An alarm puts HIVE down while the PD-02 dialog is open, operator presses OK | Change refused with a message. Not specified: whether the scanned SN is kept |
| PD-A16 | S1.1.2 | Enter a PD code, then go to Running | MES gets both changes: `uid` = badge, `code` / `message` of the PD; on 5 to 1 the same code with `occurrence_Time` and `resolved_Time` |
| PD-A17 | DFM p.31 | HMI closed and started again during PD-17, 5 more units | The limit of 5 units still applies |
| PD-A18 | LAD p.2 | HMI closed and started again during a LAD test, a unit finishes | The unit is not sent as an ordinary unit without the audit keys |
| PD-A19 | LAD p.2 | As PD-A18, after 4 of 10 units | Same `TestSeriesID`; the pop-up comes after 6 more units |
| PD-A20 | S3.5 p.14 | HMI closed and started again during PD-13 / PD-14 | The PD code is kept, the test is ended as not completed and has to be started again; PD-17 cannot follow |
| PD-A21 | DFM p.31 | PD-03, Running, restart; then an alarm, restart | No downtime is carried over after Running; the unplanned code is kept and still cannot become planned |
| PD-A22 | - | `HiveDowntime.json` is damaged, restart | HIVE is down with no code; the HMI starts |

## 4. Planned downtime: what happens after each option

All are run through the real dialogs from Running: HIVE chip, Planned downtime, the option, badge.
The expected payload is always `machine_state` 5, `previous_state` 1, and the code and message below.

| ID | Option | Source | After selection | Expected in HIVE |
|---|---|---|---|---|
| PD-B01 | PD-01 Daily Maintenance | DFM p.31 | Badge | `PD-01`, "Daily Maintenance" |
| PD-B03 | PD-03 Needle Change | DFM p.31 | Badge | `PD-03`, "Needle Change"; PD-17 can follow |
| PD-B05 | PD-05 Stress Test | DFM p.31 | Badge (non-MES) | `PD-05`, "Stress Test" |
| PD-B06 | PD-06 Laser Calibration | DFM p.31 | Badge | `PD-06`, "Laser Calibration"; PD-17 can follow |
| PD-B07 | PD-07 Consumable Part Replacement | DFM p.31 | Badge | `PD-07`, "Consumable Part Replacement"; PD-17 can follow |
| PD-B09 | PD-09 Weekly Maintenance | DFM p.31 | Badge | `PD-09`, "Weekly Maintenance" |
| PD-B10 | PD-10 Glue Weighing | DFM p.31 | Badge | `PD-10`, "Glue Weighing"; PD-17 only after a manual weighing |
| PD-B16 | PD-16 24hr Dry Run | DFM p.31 | Badge | `PD-16`, "24hr Dry Run" |
| PD-B17 | PD-17 Tuning/Debug Material Run | DFM p.31 | Badge (line warm-up) | `PD-17`, "Tuning/Debug Material Run" |
| PD-B18 | PD-18 to PD-21 ORBIT codes | v5.6 p.38 | Badge | The code with its v5.6 name; PD-17 does not follow |
| PD-B99 | PD-99 Other | DFM p.31 | Details, badge | `PD-99`, "Other", details in `error_detail` |
| PD-B100 | PD-100 Offline Processing | DFM p.31 | DOE details, badge | `PD-100`, "Offline Processing", details in `error_detail` |

### PD-02 Glue Change

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD02-01 | DFM p.31, 37 | Badge, scan the new cartridge SN, OK | Old SN shown; payload `PD-02`; new SN recorded for that gantry only; the other gantry's SN unchanged |
| PD02-02 | DFM p.37 | OK before a badge, and before an SN | Disabled in both cases |
| PD02-03 | DFM p.37 | Type the SN by hand; scan one that is too short | Refused, field cleared |
| PD02-04 | DFM p.37 | Badge and SN scanned, then Cancel | No payload, no SN recorded |

### PD-04 Valve Change

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD04-01 | S3.1 p.9 | Model with a QR label: badge, scan `XXX-YYY-001_YYMMDD`, OK | Old SN shown; MES asked for the usage; SN and MES's counters recorded; payload `PD-04` |
| PD04-02 | S3.1 p.9 | Model "Others", scan an SN containing `EFD-PICO` | Cleared, "Valve model selection error, pls select the correct valve model on the settings page" |
| PD04-03 | S3.1 p.11 | MES answers false | Error text shown in the dialog, OK does not close it; nothing recorded; HIVE unchanged |
| PD04-04 | S3.1 p.11 | Model with an internal SN | MES asked in order: `GET_RUBBERBODY_SN`, then the usage; the standard SN is recorded |
| PD04-05 | S3.1 p.11 | Model with an internal SN, look at the dialog | New SN is read from the valve controller, not scanned |
| PD04-06 | S3.1 p.12 | 5 minute check: controller SN differs, while Running / in PD-01 / in PD-11 | Running: downtime. PD-01: check paused. PD-11 (LAD): check still made |
| PD04-07 | S3.1 p.11 | The controller cannot be read, then "Read again" | Reason shown, OK disabled, nothing sent; OK after a good read |
| PD04-08 | - | The PLC does not provide the controller's SN | The dialog says so and the SN is scanned |

### PD-08 Material Replacement

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD08-01 | DFM p.31, 37 | Badge, scan the new material SN, OK | Payload `PD-08`; SN recorded |
| PD08-02 | DFM p.31 | In PD-08, look at PD-17 | Not selectable (PD-08 has no `*`) |

### PD-11 LAD

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD11-01 | LAD p.4 | Choose CPK, badge | Payload `PD-11`; audit run starts with Mode 1, Operator_ID 1 |
| PD11-02 | LAD p.2 | A unit is processed | `machine_data` has `audit` true (boolean), `Mode`, `Operator_ID`, `TestSeriesID` (numbers); `hive_state` 5 |
| PD11-03 | LAD p.4, 6 | Units per round | Pop-up after 32 (CPK), 30 (GRR, per operator), 10 (SCS), not before |
| PD11-04 | LAD p.6 | GRR: next operator, twice | Operator_ID 2, then 3; same `TestSeriesID`; no fourth operator |
| PD11-05 | LAD p.4 | CPK round complete, Continue | Same Operator_ID and `TestSeriesID`; counting starts again |
| PD11-06 | LAD p.2 | Round complete, Cancel | HIVE stays in Downtime; the test ends; a new test needs Running first |
| PD11-07 | LAD p.2 | After Cancel, the machine finishes another unit | The machine is prevented from testing further: the PLC is asked to stop, and the unit is not sent as an ordinary unit |
| PD11-08 | LAD p.4 | Another unit finishes while the round-complete pop-up is open | One pop-up only |
| PD11-09 | LAD p.4 | Leave PD-11 and enter it again | New `TestSeriesID` |
| PD11-10 | LAD p.4 | Round complete, Exit chosen, badge cancelled | The question is asked again |

### PD-12 Nozzle Change

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD12-01 | S3.3 p.16 to 22 | Gantry, badge, nozzle SN, valve SN, To MES Check, OK | MES order `GET_RUBBER_VALVE_STATUS`, `UPDATE_RUBBER_BODY_SN`; OK enabled only after true; SN recorded; payload `PD-12` |
| PD12-02 | S3.3 p.22 (2.1.2) | First change, no nozzle recorded | Old SN shown as "0000" |
| PD12-03 | S3.3 p.18, 22 | Nozzle without a QR label | SN may be typed |
| PD12-04 | S3.3 p.16 | Scan a valve that is not the recorded one | Refused; no MES request is sent |
| PD12-05 | S3.3 p.18 (5.1.2) | MES answers false to the status / to the link | Error shown, OK stays disabled; nothing recorded; HIVE unchanged |
| PD12-06 | S3.3 p.16 | After the change, switch to Running | MES asked for the nozzle's health before the first unit |
| PD12-07 | S3.3 p.22 (2.2.3) | As PD12-06, `REMAINING_TIME` = 0 | HIVE goes to `PD-12` by itself |
| PD12-08 | S3.3 p.22 (2.2) | Nozzle in use, health falls to 0 during production | MES asked every hour; at 0 h the machine stops after the current unit and HIVE goes to `PD-12` |
| PD12-09 | S3.3 p.22 (2.2.1, 2.2.2) | Health 12 to 24 h / 0 to 12 h | Prompt every 4 h / every 2 h, machine keeps running |
| PD12-10 | S3.3 p.21 (2.2.3, 2.2.5) | HIVE went to PD-12 by itself, HMI restarted, nozzle changed | PD-12 can be chosen again and PD-17 cannot, until the change is done; Running with the old nozzle goes back to PD-12 |
| PD12-11 | S3.3 p.21 (2.2.4) | Nozzle at 0 h on a gantry that is taken out | The machine runs on the other gantry; checked again when the gantry is back |
| PD12-12 | S3.3 p.21 (1.4) | MES answers false to the health check during production | HIVE goes to PD-12 with MES's text; the last known hours are kept |
| PD12-13 | S3.3 p.21 (2.2) | HMI started while HIVE is Running | MES is asked without waiting for a switch to Running |

### PD-13 CCD Repeatability Testing

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD13-01 | S3.4 | Choose each repeatability type and the analysis, badge | Payload `PD-13`; keys end in `_test1`, `_test2`, `_test3` |
| PD13-02 | S3.4 p.11, 13 | Captures per round | 100 (CPK, SCS); GRR 30 per operator, then 10 more as Operator_ID 3 |
| PD13-03 | S3.4 | Captures (1.00), (1.02), (0.99) | First is the reference, nothing sent; then 0.02, then 0.03 (max - min so far) |
| PD13-04 | S3.4, S3.5 p.10 | Gateway answers 1024 or 1025 / another error code | 1024 and 1025 count as uploaded; any other is shown to the operator |
| PD13-05 | S3.4 p.9 | Two captures less than 2 s apart | `input_time` of adjacent tests differs by more than 2 s |

### PD-14 Dispensing Pose Calibration

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD14-01 | S3.5 p.4 | Level 2 / Level 3 user signed in | Only selectable for Level 3 |
| PD14-02 | S3.5 p.8, 9 | Badge, scan the test SN | Level 2 badge refused; SN cannot be typed; payload `PD-14`; the run keeps the SN |
| PD14-03 | S3.5 p.14 | During the calibration, try any other downtime | Not selectable |
| PD14-04 | S3.5 p.14 | A machine alarm during the calibration | The run cannot be uploaded and must be restarted |
| PD14-05 | S3.5 p.16 | One calibration | Pop-up after 1 |
| PD14-06 | DFM p.31 | Calibration finished, choose PD-17 | Selectable (PD-14 has a `*`) |
| PD14-07 | DFM p.31, S3.5 p.14 | Calibration failed by an alarm, choose PD-17 | Not selectable |

### PD-15 Hash Key Mismatch

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD15-01 | S3.6 | Level 2 / Level 3 user signed in; badge | Only for Level 3; payload `PD-15` |
| PD15-02 | S3.6 p.10 | Look for the Hash Key page before, in, and after PD-15 | Offered only in PD-15 |
| PD15-03 | S3.6 p.10 | HMI restarted during PD-15 | Page still offered |
| PD15-04 | S3.6 | Back to Running, MES `CHECK_AUDIO_INFO` answers false | HIVE goes to 5 with MES's text |
| PD15-05 | S3.6 | Back to Running, MES answers true | HIVE stays Running |

## 5. PD-17 Tuning / Debug Material Run

| ID | Source | Steps | Expected |
|---|---|---|---|
| PD17-01 | DFM p.31 | From each code in the table | Allowed after 02, 03, 04, 06, 07, 10 (manual), 12, 14; refused after 01, 05, 08, 11, 13, 15, 99, 100 |
| PD17-02 | DFM p.31 | After PD-10, last weighing manual / automatic / unknown | Allowed only after a manual one |
| PD17-03 | DFM p.31 | 4, then 5 debug units | Nothing at 4; at 5 a pop-up tells the operator to switch to Running, and the state dialog opens |
| PD17-04 | DFM p.31 | Pop-up at 5 is cancelled, units 6 and 7 are run | The operator is stopped again: no more than 5 units |
| PD17-05 | DFM p.31 | After 5 units: PD-17 to PD-02 and back to PD-17 | Up to 5 units after each corrective action, so counting starts again |

## 6. Machine data and sequences

| ID | Source | Steps | Expected |
|---|---|---|---|
| MD-01 | DFM p.14 | Gateway gives no 200/201 | Tried again, then downtime `X03IPOO-01`, payload kept for retry, PLC asked to stop |
| MD-04 | DFM p.14 | The gateway does not answer a unit at all | Downtime once 3 s have passed without 200/201 |
| MD-02 | v5.6 p.12, 13; DFM p.10 | Planned downtime on a machine with sequences | Every sequence goes to 5 with the PD code; `degraded_status` "all running" on sequence 0 |
| MD-03 | v5.6 p.12, 13; DFM p.10 | Alarm on one dispensing gantry | That sequence and the overall state go to 5; the other gantry does not |

## 7. Not testable on this PC

| ID | What | Why |
|---|---|---|
| NT-01 | Real HIVE gateway and MES answers | Replaced by local stand-ins |
| NT-02 | Production `machine_data` from the machine | `Status.UnitDoneCount` / `UnitDoneSerial` are blank in `PlcSymbols.json` |
| NT-03 | The machine really stopping for an HMI-raised downtime | `Process.HmiStopRequest` has to be mapped, and the PLC running |
| NT-04 | PD-13 captures and PD-14 results from the PLC | Need the PLC's calibration symbols |
| NT-05 | A real badge reader and SN scanner | Keyboard events are generated instead |
