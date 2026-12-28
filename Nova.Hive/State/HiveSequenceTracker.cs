using System;
using System.Collections.Generic;
using System.Linq;
using Nova.Abstractions.Machine;

namespace Nova.Hive
{
    /// <summary>One sub-sequence of the machine (Audio SW DFM v5.6 p.13), and where the PLC reports on it.</summary>
    public sealed class HiveSequence
    {
        public HiveSequence(SequenceMappingEntry mapping, IEnumerable<int> modules = null, string disabledSymbol = "", string workaroundSymbol = "")
        {
            //If left side is null use right side else it throws exception
            Mapping = mapping ?? throw new ArgumentNullException(nameof(mapping));
            //if no modules is passed it uses empty list
            Modules = (modules ?? Enumerable.Empty<int>()).ToList();

            DisabledSymbol = (disabledSymbol ?? string.Empty).Trim();
            WorkaroundSymbol = (workaroundSymbol ?? string.Empty).Trim();
        }

        public SequenceMappingEntry Mapping { get; }

        /// <summary>Serial and parallel digit together, e.g. "21" - how degraded_sequence names it (p.12).</summary>
        public string Id
        {
            get { return Mapping.SequenceId; }
        }

        /// <summary>The number sent as "sequence", e.g. 21.</summary>
        public int Number
        {
            get { return Mapping.SequenceSerial * 10 + Mapping.SequenceParallel; }
        }

        public string Name
        {
            get { return Mapping.SubComponent; }
        }

        /// <summary>The PLC module numbers whose alarms are this sequence's.</summary>
        public IReadOnlyList<int> Modules { get; }

        /// <summary>PLC BOOL: the sequence is taken out of production. Blank = the PLC has none.</summary>
        public string DisabledSymbol { get; }

        /// <summary>PLC BOOL: the manual workaround for this sequence is active (p.12). Blank = the PLC has none.</summary>
        public string WorkaroundSymbol { get; }
    }

    /// <summary>
    /// Machine State by Sequence (Audio SW DFM v5.6 pp.12-13): the HIVE state of each
    /// sub-sequence, and which of them the machine runs without ("degraded").
    /// </summary>
    /// <remarks>
    /// Sequence 00, the machine as a whole, stays with <see cref="HiveStateMachine"/>. This
    /// class works out what has to be sent for the others:
    /// <list type="bullet">
    /// <item>00 goes down for the machine as a whole: every sequence goes down with it</item>
    /// <item>00 goes down for one sequence's alarm: that sequence goes down, the others keep their state</item>
    /// <item>00 goes to running or idle: every sequence follows, except one that is still
    /// down; those are the degraded sequences</item>
    /// <item>an alarm on a sequence already degraded: 00 is left alone</item>
    /// </list>
    /// A sequence is down while one of its alarms is active or the PLC has it out of
    /// production. It comes back with 00 when the operator takes 00 out of downtime, or by
    /// itself when it recovers while 00 is up, as there is no state change of its own to swipe for.
    /// Nothing in here talks to the gateway or the PLC: each method returns the payloads to
    /// send, in order.
    /// </remarks>
    public sealed class HiveSequenceTracker
    {
        public const string AllRunning = "all running";
        public const string Degraded = "degraded";

        private sealed class Entry
        {
            public HiveSequence Sequence;
            public int State;
            public bool IsDisabled;
            public bool HasWorkaround;
            public bool IsDegraded;
            public HiveError DisabledError;
            public readonly List<KeyValuePair<object, HiveError>> Alarms = new List<KeyValuePair<object, HiveError>>();

            /// <summary>
            /// Left down by the last run, and the PLC has not yet said whether it is still out of
            /// production: it stays as it was until it does, or a restart would report it up and
            /// down again.
            /// </summary>
            public bool AwaitsPlc;

            public bool IsDown
            {
                get { return IsDisabled || AwaitsPlc || Alarms.Count > 0; }
            }

            public HiveError Error
            {
                get { return Alarms.Count > 0 ? Alarms[0].Value : DisabledError; }
            }
        }

        private readonly object _sync = new object();
        private readonly List<Entry> _entries;
        private readonly DfmSequencePrecedencePolicy _policy;
        private int _overall;

        /// <param name="overallState">The state 00 starts in.</param>
        /// <param name="startState">The state each sequence was left in; null for one never reported.</param>
        public HiveSequenceTracker(IEnumerable<HiveSequence> sequences, SequenceMachineFamily family, int overallState, Func<int, int?> startState = null)
        {
            _overall = overallState;
            _policy = new DfmSequencePrecedencePolicy(family);
            _entries = (sequences ?? Enumerable.Empty<HiveSequence>())
                .Select(s => new Entry { Sequence = s, State = startState?.Invoke(s.Number) ?? overallState })
                .ToList();

            // Left down while the machine was up: it was running without it.
            foreach (Entry entry in _entries)
            {
                entry.IsDegraded = overallState != HiveStateMachine.Downtime && entry.State == HiveStateMachine.Downtime;
                entry.AwaitsPlc = entry.IsDegraded && entry.Sequence.DisabledSymbol.Length > 0;
            }
        }

        /// <summary>False on a machine with no sub-sequences: only sequence 00 is reported.</summary>
        public bool IsActive
        {
            get { return _entries.Count > 0; }
        }

        /// <summary>The sequence a PLC module belongs to, or null: its alarm is then the whole machine's.</summary>
        public string SequenceOfModule(int moduleNo)
        {
            Entry entry = moduleNo > 0 ? _entries.FirstOrDefault(e => e.Sequence.Modules.Contains(moduleNo)) : null;
            return entry != null ? entry.Sequence.Id : null;
        }

        public bool IsDegraded(string sequenceId)
        {
            lock (_sync)
            {
                Entry entry = Find(sequenceId);
                return entry != null && entry.IsDegraded;
            }
        }

        /// <summary>The degraded sequences' ids, as sent in degraded_sequence.</summary>
        public IReadOnlyList<string> DegradedSequences
        {
            get
            {
                lock (_sync)
                {
                    return _entries.Where(e => e.IsDegraded).Select(e => e.Sequence.Id).ToList();
                }
            }
        }

        /// <summary>A stopping alarm of this sequence started. <paramref name="key"/> names it again when it ends.</summary>
        public void AlarmStarted(string sequenceId, object key, HiveError error)
        {
            lock (_sync)
            {
                Entry entry = Find(sequenceId);
                if (entry != null)
                    entry.Alarms.Add(new KeyValuePair<object, HiveError>(key, error));
            }
        }

        public void AlarmEnded(object key)
        {
            lock (_sync)
            {
                foreach (Entry entry in _entries)
                    entry.Alarms.RemoveAll(a => ReferenceEquals(a.Key, key));
            }
        }

        /// <summary>The PLC took the sequence out of production, or put it back.</summary>
        public void SetDisabled(string sequenceId, bool disabled)
        {
            lock (_sync)
            {
                Entry entry = Find(sequenceId);
                if (entry == null)
                    return;

                entry.AwaitsPlc = false;
                entry.IsDisabled = disabled;
                entry.DisabledError = disabled
                    ? HiveErrorCodes.Others(entry.Sequence.Name + " is taken out of production")
                    : null;
            }
        }

        /// <summary>True while the PLC reports the sequence with this role as taken out of production.</summary>
        public bool IsTakenOut(SequenceComponentRole role)
        {
            lock (_sync)
            {
                return _entries.Any(e => e.Sequence.Mapping.Role == role && e.IsDisabled);
            }
        }

        public void SetWorkaround(string sequenceId, bool active)
        {
            lock (_sync)
            {
                Entry entry = Find(sequenceId);
                if (entry != null)
                    entry.HasWorkaround = active;
            }
        }

        /// <summary>
        /// Why the machine cannot process units with the sequences that are down now, or null
        /// when it can: then 00 "must stay in down state until sequences are recovered enough"
        /// (p.12).
        /// </summary>
        public string WhyCannotProcess(out HiveError error)
        {
            lock (_sync)
            {
                error = null;
                List<Entry> down = _entries.Where(e => e.IsDown).ToList();
                if (down.Count == 0)
                    return null;

                List<SequenceStateSnapshot> snapshots = _entries.Select(e => new SequenceStateSnapshot
                {
                    SequenceId = e.Sequence.Id,
                    Name = e.Sequence.Name,
                    Role = e.Sequence.Mapping.Role,
                    SequenceSerial = e.Sequence.Mapping.SequenceSerial,
                    SequenceParallel = e.Sequence.Mapping.SequenceParallel,
                    Kind = e.Sequence.Mapping.SequenceParallel > 0 ? SequenceExecutionKind.Sequence_Parallel : SequenceExecutionKind.Sequence_Serial,
                    RawState = e.IsDown ? HiveStateMachine.Downtime : HiveStateMachine.Running,
                    IsWorkaroundActive = e.HasWorkaround,
                    IsOnline = true,
                }).ToList();

                if (_policy.Aggregate(snapshots).CanProcessUnits)
                    return null;

                error = down.Select(e => e.Error).FirstOrDefault(e => e != null)
                    ?? HiveErrorCodes.Others(down[0].Sequence.Name + " is down");
                return "The machine cannot process units while these are down: "
                    + string.Join(", ", down.Select(e => e.Sequence.Name)) + ".";
            }
        }

        /// <summary>
        /// 00 is changing. Writes degraded_status / degraded_sequence into its payload and
        /// returns the payloads of the sequences that change with it.
        /// </summary>
        /// <param name="originSequence">The sequence whose alarm put 00 down; null when it is the machine's own state.</param>
        public IReadOnlyList<HiveStateChange> OverallChanged(HiveStateChange change, string originSequence)
        {
            var changes = new List<HiveStateChange>();
            lock (_sync)
            {
                _overall = change.State;
                bool down = change.State == HiveStateMachine.Downtime;

                foreach (Entry entry in _entries)
                {
                    // Up: whatever is still down, the machine now runs without. Down: what it
                    // already ran without stays listed; the new fault is not "degraded" yet.
                    entry.IsDegraded = down ? entry.IsDegraded && entry.IsDown || entry.IsDisabled : entry.IsDown;

                    if (down)
                    {
                        if (originSequence == null || Is(entry, originSequence))
                            changes.Add(Move(entry, HiveStateMachine.Downtime, change.Time, change.Error, change));
                    }
                    else
                    {
                        int state = entry.IsDown ? HiveStateMachine.Downtime : change.State;
                        if (entry.State != state)
                            changes.Add(Move(entry, state, change.Time, entry.Error, state == change.State ? change : null));
                    }
                }

                if (IsActive)
                {
                    List<string> degraded = _entries.Where(e => e.IsDegraded).Select(e => e.Sequence.Id).ToList();
                    change.DegradedStatus = degraded.Count > 0 ? Degraded : AllRunning;
                    change.DegradedSequences = degraded;
                }
            }

            return changes;
        }

        /// <summary>
        /// Brings the sequences in line with their alarms and the PLC while 00 stays as it is:
        /// one that went down goes to 5, one that recovered follows 00 again. While 00 is down
        /// nothing comes back up: that waits for the operator, as it does for 00.
        /// </summary>
        public IReadOnlyList<HiveStateChange> Settle(DateTime time)
        {
            var changes = new List<HiveStateChange>();
            lock (_sync)
            {
                foreach (Entry entry in _entries)
                {
                    if (entry.IsDown && entry.State != HiveStateMachine.Downtime)
                        changes.Add(Move(entry, HiveStateMachine.Downtime, time, entry.Error, null));
                    else if (!entry.IsDown && entry.State == HiveStateMachine.Downtime && _overall != HiveStateMachine.Downtime)
                        changes.Add(Move(entry, _overall, time, null, null));

                    if (_overall != HiveStateMachine.Downtime)
                        entry.IsDegraded = entry.IsDown;
                }
            }

            return changes;
        }

        private Entry Find(string sequenceId)
        {
            return _entries.FirstOrDefault(e => Is(e, sequenceId));
        }

        private static bool Is(Entry entry, string sequenceId)
        {
            return string.Equals(entry.Sequence.Id, sequenceId, StringComparison.OrdinalIgnoreCase);
        }

        /// <param name="by">00's change this one goes with, for the operator who made it; null when the sequence changed by itself.</param>
        private static HiveStateChange Move(Entry entry, int state, DateTime time, HiveError error, HiveStateChange by)
        {
            int previous = entry.State;
            entry.State = state;
            return new HiveStateChange
            {
                State = state,
                PreviousState = previous,
                Time = time,
                Error = state == HiveStateMachine.Downtime ? error : null,
                OperatorId = by != null ? by.OperatorId : null,
                OperatorAccessLevel = by != null ? by.OperatorAccessLevel : null,
                SequenceNumber = entry.Sequence.Number,
                SequenceSerial = entry.Sequence.Mapping.SequenceSerial,
                SequenceParallel = entry.Sequence.Mapping.SequenceParallel,
            };
        }
    }
}
