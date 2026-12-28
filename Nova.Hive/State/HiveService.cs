using System;
using System.Collections.Generic;
using System.Threading;
using Nova.Abstractions.Machine;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.RemoteQualification;
using Teal.Library.Contracts.Models;
using Teal.Library.Log;

namespace Nova.Hive
{
    /// <summary>
    /// Puts the HIVE pieces together: alarms from the PLC decide the machine state, and
    /// every state change is sent to the gateway and remembered in LatestHiveState.ini.
    /// </summary>
    /// <remarks>
    /// This is the one class the rest of the HMI talks to. What happens where:
    /// <list type="bullet">
    /// <item>the PLC reports its machine state - <see cref="HiveStateMachine"/> turns it into the HIVE state</item>
    /// <item>an alarm starts - <see cref="HiveStateMachine"/> decides whether HIVE goes down</item>
    /// <item>an alarm is cleared - the alarm is reported to HIVE with its start and end time</item>
    /// <item>a state change - <see cref="HiveClient"/> sends it, then the state is saved to the file</item>
    /// </list>
    /// Clearing the alarm does not bring HIVE back out of downtime; only the operator can,
    /// with a badge (DFM slide 8).
    ///
    /// HIVE is off during manual operation (<see cref="IsSuspended"/>): while the PLC is in
    /// MANUAL or HOMING, and while a screen that drives the machine by hand is open
    /// (<see cref="SetManualScreenActive"/>; not while the PLC runs in auto or paused). An alarm
    /// or a fault raised then neither puts HIVE down nor opens the pop-up, no idle change is
    /// made, no unit changes the state, the PLC's stop request for an HMI downtime is withdrawn,
    /// and the chip shows HIVE disabled. The PLC's state is taken in, and the idle and alarm
    /// timers start afresh, when manual operation ends. An alarm still active then is
    /// reported to HIVE as if it had just started; one cleared in manual is never sent.
    ///
    /// On a machine with sub-sequences (DFM v5.6 pp.12-13) the state above is sequence 00, and
    /// <see cref="HiveSequenceTracker"/> adds a payload of its own for each sequence that
    /// changes. <see cref="StateChanged"/> and <see cref="StateChangeSent"/> are 00's only.
    /// </remarks>
    public sealed class HiveService : IDisposable
    {
        private static readonly TimeSpan IdleCheckInterval = TimeSpan.FromSeconds(1);

        private readonly HiveSettings _settings;
        private readonly AlarmMonitor _alarms;
        private readonly HiveErrorCodes _codes;
        private readonly LatestHiveStateFile _stateFile;
        private readonly HiveDowntimeFile _downtimeFile;
        private readonly HiveStateMachine _machine;
        private readonly HiveClient _client;
        private readonly PlcMachineStateReader _plcState;   // null when no symbol is configured
        private readonly PlcUnitReader _plcUnits;           // null when no symbol is configured
        private readonly HiveSequenceTracker _sequences;
        private readonly PlcSequenceFlags _plcSequences;

        /// <summary>
        /// The sequence whose alarm the state change being made on this thread is for; null for
        /// the machine as a whole. The state machine raises its change before it returns.
        /// </summary>
        [ThreadStatic]
        private static string _originSequence;

        private Timer _idleTimer;

        private readonly object _manualGate = new object();
        private bool _inManual;                          // HIVE is off: the PLC is in manual / homing, or a manual screen is open
        private bool _plcInManual;                       // the PLC reports MANUAL or HOMING
        private bool _screenManual;                      // a screen that drives the machine by hand is on screen
        private PlcMachineState _lastPlcState = PlcMachineState.Idle;
        private readonly List<AlarmRecord> _heldInManual = new List<AlarmRecord>();   // started in manual, not sent yet

        /// <summary>Raised, on a worker thread, when the PLC goes into or out of MANUAL.</summary>
        public event EventHandler SuspendedChanged;

        /// <summary>
        /// An alarm HIVE has taken in: one that started outside manual, or one still active
        /// when the PLC left manual. The alarm pop-up follows this, not the alarm list.
        /// </summary>
        public event EventHandler<AlarmRecord> AlarmReported;

        /// <summary>True during manual operation (PLC in MANUAL or HOMING, or a manual screen open): HIVE is off.</summary>
        public bool IsSuspended
        {
            get
            {
                lock (_manualGate)
                {
                    return _inManual;
                }
            }
        }

        /// <summary>Raised after the state changed, with the new state (1, 2 or 5).</summary>
        public event EventHandler<int> StateChanged;

        /// <summary>
        /// Raised after each machine_state payload was queued for HIVE, with the whole change:
        /// previous state, time, error, badge and the hash keys it was sent with. 5 to 5
        /// changes (a new reason, an acknowledged alarm) are included.
        /// </summary>
        public event EventHandler<HiveStateChange> StateChangeSent;

        /// <param name="subscriptions">The HMI's shared PLC subscriptions; the machine state is pushed through them.</param>
        public HiveService(HiveSettings settings, AlarmMonitor alarms, PlcSubscriptions subscriptions)
        {
            _settings = settings;
            _alarms = alarms;
            //reads the hive error codes
            _codes = HiveErrorCodes.Load(settings.ErrorCodeFile);

            _stateFile = new LatestHiveStateFile(settings.StateFile);
            _client = new HiveClient(settings);

            // Carry on in the state the machine was left in (sequence logic, rule #1).
            // Payloads still waiting from the last run are newer than the state file, and
            // each one rewrites the file as the gateway accepts it, so HIVE ends up in the
            // last of them: start there, or the machine and HIVE disagree.

            //starting state is searched if it fails then last state is searched from C:\Hive\LatestHiveState.ini if not found then idle
            int startState = _client.LastQueuedState ?? _stateFile.Read(settings.Sequence, HiveStateMachine.Idle);

            // Left in downtime: carry on with its code, unit counts and audit run.
            _downtimeFile = new HiveDowntimeFile(settings.StateFile);
            SavedDowntime left = startState == HiveStateMachine.Downtime ? _downtimeFile.Read() : null;
            _machine = new HiveStateMachine(startState, DateTime.Now, left != null ? left.Error : null);
            if (left != null)
            {
                _lastCode = left.Error.Code;
                _debugUnits = left.DebugUnits;
                _hmiStop = left.HmiStop;
                if (left.Audit != null)
                    _audit = new AuditSession(left.Audit);

                Logger.WriteLog(LogType.Info, "Hive", "State", "Started in the downtime the HMI was closed in: "
                    + left.Error.Code + " " + left.Error.Detail
                    + (_audit != null ? "; " + _audit.Describe() : string.Empty)
                    + (_audit != null && _audit.FailedBecause != null ? " (" + _audit.FailedBecause + ")" : string.Empty), "");
            }

            _machine.PoseCalibrationCompleted = () =>
            {
                AuditSession audit = Audit;
                return audit != null && audit.Code == AuditSession.PoseCalibrationCode && audit.IsFinished && audit.FailedBecause == null;
            };

            // Until the first change there is no earlier state; the dry run may not be given 0.
            _previousState = startState;


            //creates the machine state,plc trackers,readers and sequence trackers
            // so the machine if the HMI closes in downtime when opened it is in downtime only 
            _sequences = new HiveSequenceTracker(settings.Sequences, settings.MachineFamily, startState, number =>
            {
                int saved = _client.LastQueuedStateOf(number) ?? _stateFile.Read(number, 0);
                return saved > 0 ? saved : (int?)null;
            });
            _plcSequences = new PlcSequenceFlags(subscriptions, settings.Sequences, OnSequenceDisabled, OnSequenceWorkaround);

            if (!string.IsNullOrWhiteSpace(settings.MachineStateSymbol))
            {
                _plcState = new PlcMachineStateReader(subscriptions, settings.MachineStateSymbol);
            }

            if (!string.IsNullOrWhiteSpace(settings.UnitEnteredSymbol))
            {
                _plcUnits = new PlcUnitReader(subscriptions, settings.UnitEnteredSymbol, settings.UnitEnteredIsCounter);
                _machine.FollowsUnits = true;
            }
        }

        /// <summary>Whether the last glue weighing was done by hand; null when the PLC does not say.</summary>
        public Func<bool?> LastGlueWeighingManual
        {
            get { return _machine.LastGlueWeighingManual; }
            set { _machine.LastGlueWeighingManual = value; }
        }

        /// <summary>The state shown on the HIVE chip: 1 running, 2 idle, 5 downtime.</summary>
        public int CurrentState
        {
            get { return _machine.CurrentState; }
        }

        /// <summary>The alarm that put the machine into downtime, or null.</summary>
        public HiveError RootError
        {
            get { return _machine.RootError; }
        }

        /// <summary>The settings this service reports with; the HIVE Control tab switches Enabled.</summary>
        public HiveSettings Settings
        {
            get { return _settings; }
        }

        /// <summary>How one PLC alarm is reported to HIVE. The pop-up shows this.</summary>
        public HiveError ErrorFor(AlarmRecord alarm)
        {
            return _codes.Find(alarm);
        }


        //switching the hive on()
        //this calls the alarm started
        public void Start()
        {
            _machine.StateChanged += OnStateChanged;
            _client.MachineStateSent += OnMachineStateSent;
            _client.UnitDataSent += OnUnitDataSent;
            _alarms.AlarmStarted += OnAlarmStarted;
            _alarms.AlarmEnded += OnAlarmEnded;

            if (_plcState != null)
            {
                _plcState.MachineStateChanged += OnMachineStateChanged;
                _plcState.Start();
            }

            if (_plcUnits != null)
            {
                _plcUnits.UnitEntered += OnPlcUnitEntered;
                _plcUnits.Start();
            }

            _plcSequences.Start();

            // A stop request carried over from before the HMI was closed. With a PLC state to
            // follow it waits for the first one (Reevaluate): the PLC is connected then.
            if (_plcState == null)
                PublishHmiStop();

            _client.Start();
            _idleTimer = new Timer(_ =>
            {
                if (!IsSuspended)
                    _machine.CheckIdle(DateTime.Now);
            }, null, IdleCheckInterval, IdleCheckInterval);
        }

        public void Stop()
        {
            _machine.StateChanged -= OnStateChanged;
            _client.MachineStateSent -= OnMachineStateSent;
            _client.UnitDataSent -= OnUnitDataSent;
            _alarms.AlarmStarted -= OnAlarmStarted;
            _alarms.AlarmEnded -= OnAlarmEnded;

            if (_plcState != null)
            {
                _plcState.MachineStateChanged -= OnMachineStateChanged;
                _plcState.Stop();
            }

            if (_plcUnits != null)
            {
                _plcUnits.UnitEntered -= OnPlcUnitEntered;
                _plcUnits.Stop();
            }

            _plcSequences.Stop();

            if (_idleTimer != null)
            {
                _idleTimer.Dispose();
                _idleTimer = null;
            }

            _client.Stop();
        }

        public void Dispose()
        {
            Stop();

            if (_plcState != null)
                _plcState.Dispose();

            if (_plcUnits != null)
                _plcUnits.Dispose();

            _client.Dispose();
        }

        /// <summary>Call when a unit enters the machine: HIVE goes from idle back to running.</summary>
        public void UnitEntered()
        {
            // HIVE is off for manual operation: a unit then must not take it from idle to running.
            if (IsSuspended)
                return;

            _machine.UnitEntered(DateTime.Now);
        }

        /// <summary>
        /// The operator closed the alarm pop-up after swiping a badge. Sends the state
        /// again (5 to 5) with the access level and the wording the operator confirmed.
        /// </summary>
        /// <param name="alarm">The alarm acknowledged, so its sequence gets the confirmed wording too.</param>
        public void AlarmAcknowledged(HiveError error, string errorDetail, string repairActionCode, string operatorId, int? operatorAccessLevel = null, AlarmRecord alarm = null)
        {
            HiveError confirmed = error.Copy();
            confirmed.Detail = errorDetail;

            // The DFM appends the repair action to the error code, e.g. M03CVSO-01-09.
            if (!string.IsNullOrWhiteSpace(repairActionCode))
                confirmed.Code = error.Code + repairActionCode;

            ForSequence(SequenceOf(alarm), () =>
                _machine.AlarmAcknowledged(confirmed, operatorId, DateTime.Now, operatorAccessLevel));
        }

        /// <summary>Slide 47: the GUI Stop button was pressed and the operator swiped a badge.</summary>
        public void StopPressed(string operatorId, HiveError error, int? operatorAccessLevel = null)
        {
            _machine.StopPressed(error, operatorId, DateTime.Now, operatorAccessLevel);
        }

        /// <summary>Why this state change cannot be made by hand right now, or null when it can.</summary>
        public string CheckManualChange(int newState, HiveError reason = null)
        {
            string refused = _machine.CheckManualChange(newState, reason);
            if (refused != null || newState != HiveStateMachine.Running)
                return refused;

            // DFM v5.6 p.12: 00 stays down until enough sequences are recovered to process units.
            HiveError ignored;
            return _sequences.WhyCannotProcess(out ignored);
        }

        /// <summary>
        /// The operator changed the state by hand from the HIVE chip (level 2/3 with a
        /// badge). This is the only way out of downtime.
        /// </summary>
        /// <returns>Null when the change was made; otherwise why it was refused.</returns>
        public string ChangeStateManually(int newState, string operatorId, HiveError reason = null, int? operatorAccessLevel = null)
        {
            return CheckManualChange(newState, reason)
                ?? _machine.ChangeManually(newState, operatorId, DateTime.Now, reason, operatorAccessLevel);
        }

        /// <summary>
        /// A screen that drives the machine by hand (the Setting page's Manual tab, Calibration,
        /// the Recipe page's Gantry and CNC tabs) came on screen or went away. HIVE is off for
        /// as long as one is, from before the PLC enters manual until after it has left, so an
        /// alarm raised by a movement made there cannot put HIVE down. It is not switched off
        /// while the PLC is running the machine in auto or paused with a unit inside.
        /// </summary>
        public void SetManualScreenActive(bool active)
        {
            lock (_manualGate)
            {
                _screenManual = active;
            }

            Reevaluate(false);
        }

        private void OnMachineStateChanged(object sender, PlcMachineState state)
        {
            lock (_manualGate)
            {
                _lastPlcState = state;
                // Homing is started from the Manual page: it is manual work too.
                _plcInManual = state == PlcMachineState.Manual || state == PlcMachineState.Homing;
            }

            Reevaluate(true);
        }

        /// <summary>
        /// Works out again whether HIVE is off. While it is off the PLC's state is not taken in
        /// (it is, in one go, when HIVE is on again); alarms are held and reported then.
        /// </summary>
        private void Reevaluate(bool plcStateChanged)
        {
            bool changed;
            bool suspended;
            PlcMachineState state;
            List<AlarmRecord> resumed = null;

            lock (_manualGate)
            {
                state = _lastPlcState;
                suspended = _plcInManual
                    || (_screenManual && state != PlcMachineState.AutoRunning && state != PlcMachineState.Pause);

                changed = suspended != _inManual;
                _inManual = suspended;

                if (changed && !suspended && _heldInManual.Count > 0)
                {
                    resumed = new List<AlarmRecord>(_heldInManual);
                    _heldInManual.Clear();
                }
            }

            if (!suspended)
            {
                if (changed)
                    _machine.Resume(state, DateTime.Now);
                else if (plcStateChanged)
                    _machine.MachineStateChanged(state, DateTime.Now);
            }

            if (changed)
            {
                Logger.WriteLog(LogType.Info, "Hive", "Manual",
                    suspended ? "Manual operation: HIVE is off (no state change, no downtime, no stop request)" : "Manual operation ended: HIVE is on again", "");

                // The stop request is withdrawn for the manual work and asserted again after it,
                // if the downtime is still there.
                PublishHmiStop();
                SuspendedChanged?.Invoke(this, EventArgs.Empty);
            }
            else if (plcStateChanged)
            {
                PublishHmiStop();
            }

            // Faults still there after manual: HIVE hears of them now.
            if (resumed != null)
            {
                foreach (AlarmRecord alarm in resumed)
                    Report(alarm, DateTime.Now);
            }

            // Sequences taken out, put back or recovered during manual operation.
            if (changed && !suspended)
                SettleSequences();
        }

        private void OnAlarmStarted(object sender, AlarmRecord alarm)
        {
            lock (_manualGate)
            {
                if (_inManual)
                {
                    _heldInManual.Add(alarm);
                    return;
                }
            }

            Report(alarm, alarm.StartTime);
        }

        private void Report(AlarmRecord alarm, DateTime time)
        {
            // S3.5: "If the machine is down during the calibration period, the calibration
            // process needs to be restarted."
            HiveError alarmError = _codes.Find(alarm);
            AuditSession running = Audit;
            if (running != null && running.Code == AuditSession.PoseCalibrationCode && alarmError.StopsMachine)
                FailAudit("a machine alarm during the calibration (" + alarmError.Code + " " + alarmError.Detail + ")");

            string sequence = SequenceOf(alarm);
            if (sequence != null && alarmError.StopsMachine)
            {
                // DFM v5.6 p.12: the machine already runs without this sequence, so its alarm
                // is not the machine's. No pop-up either: confirming one puts 00 down.
                bool degraded = _sequences.IsDegraded(sequence) && _machine.CurrentState != HiveStateMachine.Downtime;
                _sequences.AlarmStarted(sequence, alarm, alarmError);
                if (degraded)
                {
                    Logger.WriteLog(LogType.Info, "Hive", "Sequence",
                        "Alarm on sequence " + sequence + ", which the machine already runs without: sequence 00 stays as it is. " + alarmError.Detail, "");
                    SettleSequences();
                    return;
                }
            }

            ForSequence(sequence, () => _machine.AlarmStarted(alarmError, time));
            SettleSequences();   // 00 was down already: the sequence still goes down itself
            AlarmReported?.Invoke(this, alarm);
        }

        // ------------------------------------------------------------------
        // Sub-sequences (DFM v5.6 pp.12-13)
        // ------------------------------------------------------------------

        /// <summary>The sequence an alarm belongs to; null when it stops the whole machine or its module is not mapped.</summary>
        private string SequenceOf(AlarmRecord alarm)
        {
            const short WholeMachine = 2;   // PlcAlarm.Level: STATION
            return alarm == null || alarm.Level == WholeMachine ? null : _sequences.SequenceOfModule(alarm.ModuleNo);
        }

        private static void ForSequence(string sequence, Action change)
        {
            _originSequence = sequence;
            try
            {
                change();
            }
            finally
            {
                _originSequence = null;
            }
        }

        private void OnSequenceDisabled(string sequence, bool disabled)
        {
            _sequences.SetDisabled(sequence, disabled);
            SettleSequences();
        }

        /// <summary>
        /// True while the PLC reports this dispensing gantry as taken out of production.
        /// 0 = the first gantry of the consumables (Gantry 1), 1 = the second (Gantry 2).
        /// </summary>
        public bool IsGantryOut(int gantryIndex)
        {
            return gantryIndex == 0 ? _sequences.IsTakenOut(SequenceComponentRole.Gantry1)
                : gantryIndex == 1 && _sequences.IsTakenOut(SequenceComponentRole.Gantry2);
        }

        private void OnSequenceWorkaround(string sequence, bool active)
        {
            _sequences.SetWorkaround(sequence, active);
            SettleSequences();
        }

        /// <summary>
        /// Sends what changed for the sequences while 00 did not, and puts 00 down when the
        /// machine can no longer process units without them.
        /// </summary>
        private void SettleSequences()
        {
            if (!_sequences.IsActive || IsSuspended)
                return;

            HiveError error;
            if (_machine.CurrentState != HiveStateMachine.Downtime && _sequences.WhyCannotProcess(out error) != null)
            {
                HiveError cause = error.Copy();
                cause.StopsMachine = true;
                // Only 00: the sequences that are down are settled below, each with its own error.
                ForSequence("00", () => _machine.AlarmStarted(cause, DateTime.Now));
            }

            SendSequences(_sequences.Settle(DateTime.Now));
        }

        private void SendSequences(IReadOnlyList<HiveStateChange> changes)
        {
            foreach (HiveStateChange change in changes)
            {
                change.HashKeys = _lastHashKeys;   // "sent with every machine_state payload" (p.15)
                _client.Send(change);
            }
        }

        /// <summary>The hash keys as last read for sequence 00, sent with the other sequences too.</summary>
        private IReadOnlyList<HashKeyReading> _lastHashKeys;

        private void OnAlarmEnded(object sender, AlarmRecord alarm)
        {
            // Started and cleared in manual: HIVE never had it.
            lock (_manualGate)
            {
                if (_heldInManual.Remove(alarm))
                    return;
            }

            if (alarm.EndTime.HasValue)
            {
                // An alarm that stops the machine is downtime, also when the operator has
                // already gone back to Running by the time it clears.
                HiveError error = _codes.Find(alarm);
                _client.SendError(error, alarm.StartTime, alarm.EndTime.Value,
                    error.StopsMachine ? HiveStateMachine.Downtime : _machine.CurrentState);
            }

            _sequences.AlarmEnded(alarm);
            SettleSequences();
        }

        // ------------------------------------------------------------------
        // Units processed while down: audit runs (PD-11/13/14) and the debug-unit
        // limits (slides 7 and 31). Fed by UnitProcessed from the unit hand-off.
        // ------------------------------------------------------------------

        /// <summary>Slide 31: "LIMITED TO UP TO 5x UNITS, THEN POP UP REQUIRES OSS TO SWITCH TO RUN MODE".</summary>
        public const int DebugRunUnitLimit = 5;

        /// <summary>Slide 7: under a non "PD-" code, 10x debug units may be used under the same error code.</summary>
        public const int UnplannedDebugUnitLimit = 10;

        private readonly object _unitGate = new object();
        private AuditSession _audit;
        private int _debugUnits;

        /// <summary>Raised when an audit round has its units; the operator decides how to go on.</summary>
        public event EventHandler<AuditSession> AuditRoundComplete;

        /// <summary>Raised when the debug units allowed in this downtime are used up, with what to tell the operator.</summary>
        public event EventHandler<string> DebugLimitReached;

        /// <summary>The audit run in progress (LAD, CCD repeatability, pose calibration), or null.</summary>
        public AuditSession Audit
        {
            get
            {
                lock (_unitGate)
                {
                    return _audit;
                }
            }
        }

        /// <summary>Debug units used in this downtime so far.</summary>
        public int DebugUnits
        {
            get
            {
                lock (_unitGate)
                {
                    return _debugUnits;
                }
            }
        }

        /// <summary>Starts an audit run once its planned downtime has been applied.</summary>
        public void StartAudit(AuditSession session)
        {
            lock (_unitGate)
            {
                _audit = session;
            }

            SaveDowntime();
            Logger.WriteLog(LogType.Info, "Hive", "Audit", "Audit run started: " + session.Describe(), "");
        }

        /// <summary>GRR: the next operator tests (Operator_ID + 1).</summary>
        public void NextAuditOperator()
        {
            lock (_unitGate)
            {
                if (_audit != null)
                    _audit.NextOperator();
            }

            SaveDowntime();
        }

        /// <summary>CCD repeatability GRR: the last 10 captures, still as operator 3 (S3.4).</summary>
        public void StartAuditFinalTen()
        {
            lock (_unitGate)
            {
                if (_audit != null)
                    _audit.StartFinalTen();
            }

            SaveDowntime();
        }

        /// <summary>
        /// Cancel at the end of a test: HIVE stays in the planned downtime and the run takes no
        /// more units. Another test needs Running and then the PD code again (S3.4, S3.5).
        /// </summary>
        public void FinishAudit()
        {
            AuditSession ended = null;
            lock (_unitGate)
            {
                if (_audit != null && !_audit.IsFinished)
                {
                    _audit.Finish();
                    ended = _audit;
                }
            }

            if (ended == null)
                return;

            SaveDowntime();
            Logger.WriteLog(LogType.Info, "Hive", "Audit", "Audit run ended by the operator: " + ended.Describe(), "");

            // "Prohibits the machine from being restarted for further testing."
            PublishHmiStop();
        }

        /// <summary>
        /// The audit run cannot be uploaded any more - a machine alarm during a pose
        /// calibration means it has to be started again (S3.5).
        /// </summary>
        public void FailAudit(string why)
        {
            lock (_unitGate)
            {
                if (_audit != null)
                    _audit.Fail(why);
            }

            SaveDowntime();
        }

        /// <summary>Another round with the same operator.</summary>
        public void ContinueAudit()
        {
            lock (_unitGate)
            {
                if (_audit != null)
                    _audit.ContinueSameOperator();
            }

            SaveDowntime();
        }

        /// <summary>
        /// One unit finished processing. Counts audit and debug units while HIVE is down;
        /// does nothing while running or idle. Call from the unit hand-off.
        /// </summary>
        public void UnitProcessed(string unitSn)
        {
            if (_machine.CurrentState != HiveStateMachine.Downtime)
                return;

            HiveError root = _machine.RootError;
            string code = root != null ? root.Code : null;
            AuditSession roundDone = null;
            string limit = null;

            lock (_unitGate)
            {
                if (_audit != null && string.Equals(_audit.Code, code, StringComparison.OrdinalIgnoreCase))
                {
                    if (_audit.CountUnit())
                        roundDone = _audit;
                }
                else if (string.Equals(code, PlannedDowntimeReason.DebugRunCode, StringComparison.OrdinalIgnoreCase))
                {
                    // Every unit from the 5th on: the operator may have closed the pop-up.
                    _debugUnits++;
                    if (_debugUnits >= DebugRunUnitLimit)
                    {
                        limit = _debugUnits + " debug units have been run in Tuning/Debug Material Run (PD-17); "
                            + DebugRunUnitLimit + " are allowed. Switch the HIVE state to Running before the next unit.";
                    }
                }
                else if (!HiveStateMachine.IsPlanned(code))
                {
                    _debugUnits++;
                    if (_debugUnits == UnplannedDebugUnitLimit)
                    {
                        limit = UnplannedDebugUnitLimit + " debug units have been run under " + code
                            + ". No more debug units may be used under this error code.";
                    }
                }
            }

            SaveDowntime();
            PublishHmiStop();

            if (roundDone != null)
                AuditRoundComplete?.Invoke(this, roundDone);

            if (limit != null)
            {
                Logger.WriteLog(LogType.Error, "Hive", "Debug", "[Error/Alert] " + limit + " Last unit: " + unitSn, "");
                DebugLimitReached?.Invoke(this, limit);
            }
        }

        // ------------------------------------------------------------------
        // machine_data: each finished unit (DFM S1.2)
        // ------------------------------------------------------------------

        /// <summary>
        /// Slide 33: Traceability Error, "HIVE upload unsuccessful" (X03), on the IPC. The
        /// downtime a unit goes to when the gateway does not confirm it (slide 14 rule 2).
        /// </summary>
        public const string UploadFailedCode = "X03IPOO-01";

        /// <summary>
        /// Raised, on a worker thread, with what HIVE made of a unit's machine_data:
        /// accepted, refused by the gateway's own check, or not confirmed.
        /// </summary>
        public event EventHandler<HiveUnitResult> UnitDataResult;

        /// <summary>Raised, on a worker thread, with a message for the OSS when an audit unit's upload failed.</summary>
        public event EventHandler<string> AuditUploadFailed;

        /// <summary>
        /// Sends one finished unit to HIVE as machine_data. Call from the unit hand-off,
        /// before <see cref="UnitProcessed"/>. Adds what only HIVE knows: the HIVE state the
        /// unit ran in, and the LAD keys while an audit run is on (slides 68 to 74:
        /// "audit", "Mode", "Operator_ID", "TestSeriesID").
        /// </summary>
        public void SendUnit(HiveUnitData unit)
        {
            if (unit == null)
                return;

            int state = _machine.CurrentState;
            unit.Data["hive_state"] = state;

            HiveError root = _machine.RootError;
            AuditSession audit = Audit;
            if (audit != null && state == HiveStateMachine.Downtime && root != null
                && string.Equals(audit.Code, root.Code, StringComparison.OrdinalIgnoreCase))
            {
                // The test has ended: the unit belongs to no test series and is not production.
                if (audit.IsFinished)
                {
                    HoldUnitAfterTest(unit, audit);
                    return;
                }

                unit.IsAudit = true;
                foreach (KeyValuePair<string, object> key in audit.MachineDataKeys)
                    unit.Data[key.Key] = key.Value;
            }

            _client.SendUnit(unit);
        }

        private AuditSession _toldAfterTest;

        /// <summary>
        /// A unit finished after its LAD, CCD or pose test was ended (S3.4: no further testing).
        /// It is not sent to HIVE; it is in the machine log, and the operator is told once.
        /// </summary>
        private void HoldUnitAfterTest(HiveUnitData unit, AuditSession audit)
        {
            string message = "Unit " + unit.UnitSn + " finished after the " + audit.Code + " test had ended. Units are not sent to HIVE "
                + "until the HIVE state is changed to Running.";
            Logger.WriteLog(LogType.Error, "Hive", "Audit", "[Error/Alert] " + message, "");

            if (!ReferenceEquals(_toldAfterTest, audit))
            {
                _toldAfterTest = audit;
                AuditUploadFailed?.Invoke(this, message);
            }

            UnitDataResult?.Invoke(this, new HiveUnitResult { Unit = unit, Outcome = HiveUnitOutcome.NotSent, Detail = message });
        }

        private void OnUnitDataSent(object sender, HiveUnitResult result)
        {
            string sn = result.Unit != null ? result.Unit.UnitSn : string.Empty;

            // 24-hour dry run: a unit the gateway did not confirm is only logged. No downtime,
            // and the unit is not sent to the NG conveyor. It is still sent again later.
            if (result.Outcome == HiveUnitOutcome.NotConfirmed && result.Unit != null && result.Unit.IsDryRun)
            {
                Logger.WriteLog(LogType.Info, "Hive", "UnitData",
                    "Dry run: unit " + sn + " was not confirmed by the HIVE gateway (" + result.Detail + "). No downtime.", "");
                return;
            }

            switch (result.Outcome)
            {
                case HiveUnitOutcome.NotConfirmed:
                    // Slide 14: "If success message 200/201 is not received within 3 sec,
                    // machine must go into unplanned downtime to confirm HIVE operational status."
                    ReportFault(new HiveError
                    {
                        Code = UploadFailedCode,
                        Message = "Traceability Error",
                        Detail = "HIVE upload unsuccessful: unit " + sn + " was not confirmed by the HIVE gateway (" + result.Detail + ")",
                        Severity = "error",
                        StopsMachine = true,
                    });
                    break;

                case HiveUnitOutcome.Refused:
                    // HIVE has the unit, but its own check failed it (out of limits, a missing
                    // or unknown key). What the machine does with the unit is the PLC's.
                    Logger.WriteLog(LogType.Error, "Hive", "UnitData",
                        "[Error/Alert] HIVE failed unit " + sn + ": " + result.Detail, "");

                    // An audit upload that fails with any other code than 1024 / 1025 is shown
                    // to the OSS so they can troubleshoot (S3.4, S3.5).
                    if (result.Unit != null && result.Unit.IsAudit)
                        AuditUploadFailed?.Invoke(this, "Audit data of unit " + sn + " was not accepted by HIVE: " + result.Detail);
                    break;
            }

            UnitDataResult?.Invoke(this, result);
        }

        private string _lastCode;

        /// <summary>The state HIVE was in before the current one. Never 0.</summary>
        private int _previousState;

        /// <summary>True when this change carries a different downtime code from the last one sent.</summary>
        private bool RootCodeChanged(HiveStateChange change)
        {
            string code = change.Error != null ? change.Error.Code : null;
            bool changed = !string.Equals(code, _lastCode, StringComparison.OrdinalIgnoreCase);
            _lastCode = code;
            return changed;
        }

        private readonly object _saveGate = new object();

        /// <summary>Keeps the downtime for the next start of the HMI; out of downtime, removes it.</summary>
        private void SaveDowntime()
        {
            lock (_saveGate)
            {
                HiveError root = _machine.RootError;
                if (_machine.CurrentState != HiveStateMachine.Downtime || root == null)
                {
                    _downtimeFile.Save(null);
                    return;
                }

                var downtime = new SavedDowntime { Error = root };
                lock (_unitGate)
                {
                    downtime.DebugUnits = _debugUnits;
                    downtime.HmiStop = _hmiStop;
                    downtime.Audit = _audit != null ? _audit.Save() : null;
                }

                _downtimeFile.Save(downtime);
            }
        }

        /// <summary>A new state or a new downtime code starts the counts again.</summary>
        private void ResetUnitCounts(HiveStateChange change)
        {
            string code = change.Error != null ? change.Error.Code : null;
            lock (_unitGate)
            {
                _debugUnits = 0;
                if (_audit != null && (change.State != HiveStateMachine.Downtime
                                       || !string.Equals(_audit.Code, code, StringComparison.OrdinalIgnoreCase)))
                {
                    Logger.WriteLog(LogType.Info, "Hive", "Audit", "Audit run ended: " + _audit.Describe(), "");
                    _audit = null;
                }
            }
        }

        private void OnStateChanged(object sender, HiveStateChange change)
        {
            // An acknowledgement (5 to 5 with the same code) keeps the counts.
            bool codeChanged = RootCodeChanged(change);
            if (change.State != change.PreviousState || change.Error == null || codeChanged)
                ResetUnitCounts(change);

            // The operator chose this planned downtime: a stop request of the HMI's own downtime
            // before it (PD-12, no nozzle health left) is dealt with.
            if (change.State == HiveStateMachine.Downtime && change.OperatorId != null
                && change.Error != null && !change.Error.ProcedurePending && HiveStateMachine.IsPlanned(change.Error.Code))
            {
                lock (_unitGate)
                {
                    _hmiStop = false;
                }
            }

            SaveDowntime();
            PublishHmiStop();

            // Slide 43: "Refresh Hash key each time machine state changes".
            IReadOnlyList<HashKeyReading> hashKeys = ReadHashKeys();
            change.HashKeys = hashKeys;
            _lastHashKeys = hashKeys;
            _previousState = change.PreviousState;

            // 24-hour dry run: the id of this change, and its time, come from UMSID.dll.
            // Null while the dry run is off. Sequence 0 only.
            StateId stateId = _settings.Sequence == 0 ? DryRun.StateChanged(change.State, change.PreviousState) : null;
            if (stateId != null)
            {
                change.UniqueMachineStateId = stateId.Id;
                change.Time = stateId.Time;
            }

            IReadOnlyList<HiveStateChange> sequences = _sequences.OverallChanged(change, _originSequence);
            _client.Send(change);
            SendSequences(sequences);
            StateChanged?.Invoke(this, change.State);
            StateChangeSent?.Invoke(this, change);

            // Out of downtime by the operator's hand: the stop request ends with it.
            if (change.State != HiveStateMachine.Downtime)
                SetHmiStop(false);

            // Slide 91: a hash key that cannot be collected is a severe machine failure.
            if (change.State != HiveStateMachine.Downtime)
            {
                HiveError hashError = HashKeyError(hashKeys);
                if (hashError != null)
                    ReportFault(hashError);
            }
        }

        /// <summary>
        /// A fault the HMI found itself - a hash key that cannot be read, a unit with the
        /// wrong number of pictures - put to HIVE like a machine alarm: running or idle
        /// goes to downtime with this error; already down, nothing more is sent.
        /// </summary>
        public void ReportFault(HiveError error)
        {
            if (error == null)
                return;

            Logger.WriteLog(LogType.Error, "Hive", "Fault", "[Error/Alert] " + error.Code + " " + error.Message + ": " + error.Detail, "");

            // HIVE is off in manual; the machine log above still has the fault.
            if (IsSuspended)
                return;

            _machine.AlarmStarted(error, DateTime.Now);

            // The PLC knows nothing of a fault the HMI found itself, so it is asked to stop
            // the machine - or HIVE would say down while the machine goes on producing.
            if (_machine.CurrentState == HiveStateMachine.Downtime && ReferenceEquals(_machine.RootError, error))
                SetHmiStop(true);
        }

        private bool _hmiStop;            // the HMI's downtime is on, so the PLC is to stop the machine
        private bool _hmiStopPublished;   // what the PLC was last told: _hmiStop, but never while HIVE is off in manual

        /// <summary>
        /// Raised, on a worker thread, with TRUE when the downtime was raised by the HMI itself
        /// (a hash key error, a unit HIVE did not confirm, a short picture count) or the units it
        /// allows have been run (the 5 of PD-17, an audit test that has ended), and the PLC
        /// is to stop the machine, and FALSE once HIVE leaves downtime - or while HIVE is off
        /// for manual operation, so the PLC's stop request never gets in the way of a manual
        /// movement. It is raised TRUE again when manual operation ends, if the downtime is still on.
        /// </summary>
        public event EventHandler<bool> HmiStopChanged;

        /// <summary>True while the HMI is asking the PLC to stop the machine.</summary>
        public bool HmiStopRequested
        {
            get
            {
                lock (_unitGate)
                {
                    return _hmiStopPublished;
                }
            }
        }

        private void SetHmiStop(bool on)
        {
            lock (_unitGate)
            {
                if (_hmiStop == on)
                    return;

                _hmiStop = on;
            }

            SaveDowntime();
            PublishHmiStop();
        }

        /// <summary>
        /// The units this downtime allows have been run: the 5 of PD-17, or an audit test that
        /// has ended. Call with <c>_unitGate</c> held.
        /// </summary>
        private bool UnitsUsedUp()
        {
            HiveError root = _machine.RootError;
            if (_machine.CurrentState != HiveStateMachine.Downtime || root == null)
                return false;

            if (_audit != null && _audit.IsFinished && string.Equals(_audit.Code, root.Code, StringComparison.OrdinalIgnoreCase))
                return true;

            return _debugUnits >= DebugRunUnitLimit
                && string.Equals(root.Code, PlannedDowntimeReason.DebugRunCode, StringComparison.OrdinalIgnoreCase);
        }

        private void PublishHmiStop()
        {
            bool suspended = IsSuspended;
            bool wanted;
            bool want;

            lock (_unitGate)
            {
                wanted = _hmiStop || UnitsUsedUp();
                want = wanted && !suspended;

                if (want == _hmiStopPublished)
                    return;

                _hmiStopPublished = want;
            }

            Logger.WriteLog(LogType.Info, "Hive", "Stop", want
                ? "The PLC is asked to stop the machine: HIVE downtime raised by the HMI, or the units this downtime allows have been run"
                : wanted
                    ? "HIVE is off for manual operation: the PLC's stop request is withdrawn until it ends"
                    : "HIVE left that downtime: the PLC's stop request is withdrawn", "");
            HmiStopChanged?.Invoke(this, want);
        }

        private IReadOnlyList<HashKeyReading> ReadHashKeys()
        {
            if (_settings.ReadHashKeys == null)
                return null;

            try
            {
                return _settings.ReadHashKeys();
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "HashKeys", "Reading the hash keys failed: " + ex.Message, ex.ToString());
                return null;
            }
        }

        /// <summary>
        /// Slide 91: every key that could not be collected, named in error_detail. The
        /// file paths go to the machine log, where OSS/FE/AME look for them.
        /// </summary>
        private static HiveError HashKeyError(IReadOnlyList<HashKeyReading> keys)
        {
            if (keys == null)
                return null;

            var failed = new List<string>();
            foreach (HashKeyReading key in keys)
            {
                if (key.IsConfigured && key.Value == null)
                {
                    failed.Add(key.Key);
                    Logger.WriteLog(LogType.Error, "Hive", "HashKeys",
                        "[Error/Alert] Hash key " + key.Key + " could not be collected from " + key.FilePath + ": " + key.Error, "");
                }
            }

            if (failed.Count == 0)
                return null;

            return HiveErrorCodes.Others("Hash key collection error: " + string.Join(", ", failed)
                + ". Check the file paths on the PD-15 hash key page.");
        }

        private void OnPlcUnitEntered(object sender, int number)
        {
            // First the state (idle to running), then the dry run, which uses it.
            UnitEntered();
            DryRun.UnitEntered(number, _machine.CurrentState, _previousState);
        }

        private void OnMachineStateSent(object sender, HiveStateChange change)
        {
            // Only after the gateway accepted it, so the file cannot claim a state HIVE never got.
            _stateFile.Save(change.SequenceNumber ?? _settings.Sequence, change.State);
        }
    }
}
