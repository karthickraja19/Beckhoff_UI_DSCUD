using System;
using System.Collections.Generic;
using System.Linq;

namespace Nova.Abstractions.Machine
{
    public enum SequenceExecutionKind
    {
        Sequence_Serial = 0,
        Sequence_Parallel = 1,
    }

    public enum SequenceMachineFamily
    {
        Others = 0,
        DScud = 1,
        Scud31 = 2,
        Laser30 = 3,
        SScud = 4,
        MiniScud = 5,
        InlineHs = 6,
        Screw = 7,
        Solder = 8,
        Upcr = 9,
        Uicr = 10,
        Pnp = 11,
    }

    public enum SequenceComponentRole
    {
        Unspecified = 0,
        OverallMachine = 1,
        LulModule = 2,
        Gantry1 = 3,
        Gantry2 = 4,
        CalibrationModule = 5,
        AssemblyStation1 = 6,
        AssemblyStation2 = 7,
        PressStation = 8,
        LoadUnloadRobot = 9,
        LoadRobot = 10,
        UnloadRobot = 11,
    }

    public sealed class SequenceMappingEntry
    {
        public SequenceMappingEntry(
            string sequenceId,
            string subComponent,
            int sequenceSerial,
            int sequenceParallel,
            SequenceComponentRole role,
            bool optionalIfAbsent = false)
        {
            SequenceId = sequenceId;
            SubComponent = subComponent;
            SequenceSerial = sequenceSerial;
            SequenceParallel = sequenceParallel;
            Role = role;
            OptionalIfAbsent = optionalIfAbsent;
        }

        public string SequenceId { get; }
        public string SubComponent { get; }
        public int SequenceSerial { get; }
        public int SequenceParallel { get; }
        public SequenceComponentRole Role { get; }
        public bool OptionalIfAbsent { get; }
    }

    /// <summary>
    /// Machine-type-specific sequence mapping table from Audio SW DFM v5.6 page 13.
    /// </summary>
    public static class DfmSequenceCatalog
    {
        public static SequenceMachineFamily IdentifyMachineFamily(string machineType, string stationOrFolderHint = null)
        {
            string m = (machineType ?? string.Empty).Trim().ToLowerInvariant();
            string h = (stationOrFolderHint ?? string.Empty).Trim().ToLowerInvariant();

            if (h.Contains("dscud") || h.Contains("d-scud"))
                return SequenceMachineFamily.DScud;
            if (h.Contains("s-scud") || h.Contains("sscud"))
                return SequenceMachineFamily.SScud;
            if (h.Contains("scud3.1"))
                return SequenceMachineFamily.Scud31;
            if (h.Contains("laser3.0"))
                return SequenceMachineFamily.Laser30;
            if (h.Contains("mini scud") || h.Contains("miniscud"))
                return SequenceMachineFamily.MiniScud;

            switch (m)
            {
                case "disp_hm":
                case "disp_ab":
                    return SequenceMachineFamily.DScud;
                case "screw":
                    return SequenceMachineFamily.Screw;
                case "solder":
                case "laser_solder":
                    return SequenceMachineFamily.Solder;
                case "heat_stake_inline":
                    return SequenceMachineFamily.InlineHs;
                case "heat_stake_scud":
                    return SequenceMachineFamily.Scud31;
                case "upcr":
                    return SequenceMachineFamily.Upcr;
                case "uicr":
                    return SequenceMachineFamily.Uicr;
                case "pnp":
                case "pnp_press":
                    return SequenceMachineFamily.Pnp;
                default:
                    return SequenceMachineFamily.Others;
            }
        }

        public static IReadOnlyList<SequenceMappingEntry> ForMachine(SequenceMachineFamily family)
        {
            switch (family)
            {
                case SequenceMachineFamily.DScud:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "L/UL Module", 1, 0, SequenceComponentRole.LulModule),
                        new SequenceMappingEntry("21", "Gantry 1", 2, 1, SequenceComponentRole.Gantry1),
                        new SequenceMappingEntry("22", "Gantry 2", 2, 2, SequenceComponentRole.Gantry2),
                        new SequenceMappingEntry("30", "Calibration Module/auto scale", 3, 0, SequenceComponentRole.CalibrationModule, optionalIfAbsent: true),
                    };

                case SequenceMachineFamily.SScud:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "L/UL Module", 1, 0, SequenceComponentRole.LulModule),
                        new SequenceMappingEntry("21", "Gantry 1", 2, 1, SequenceComponentRole.Gantry1),
                        new SequenceMappingEntry("30", "Calibration Module/auto scale", 3, 0, SequenceComponentRole.CalibrationModule, optionalIfAbsent: true),
                    };

                case SequenceMachineFamily.Scud31:
                case SequenceMachineFamily.Laser30:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("21", "Gantry 1", 2, 1, SequenceComponentRole.Gantry1),
                        new SequenceMappingEntry("22", "Gantry 2", 2, 2, SequenceComponentRole.Gantry2),
                        new SequenceMappingEntry("30", "Calibration Module/auto scale", 3, 0, SequenceComponentRole.CalibrationModule, optionalIfAbsent: true),
                    };

                case SequenceMachineFamily.MiniScud:
                case SequenceMachineFamily.InlineHs:
                case SequenceMachineFamily.Screw:
                case SequenceMachineFamily.Solder:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "Assembly Station 1", 1, 0, SequenceComponentRole.AssemblyStation1),
                        new SequenceMappingEntry("20", "Assembly Station 2", 2, 0, SequenceComponentRole.AssemblyStation2),
                    };

                case SequenceMachineFamily.Upcr:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "Load/Unload Robot", 1, 0, SequenceComponentRole.LoadUnloadRobot),
                    };

                case SequenceMachineFamily.Uicr:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "Load Robot", 1, 0, SequenceComponentRole.LoadRobot),
                        new SequenceMappingEntry("20", "Unload Robot", 2, 0, SequenceComponentRole.UnloadRobot),
                    };

                case SequenceMachineFamily.Pnp:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                        new SequenceMappingEntry("10", "Assembly Station 1", 1, 0, SequenceComponentRole.AssemblyStation1),
                        new SequenceMappingEntry("20", "Assembly Station 2", 2, 0, SequenceComponentRole.AssemblyStation2, optionalIfAbsent: true),
                        new SequenceMappingEntry("31", "Press Station 1", 3, 1, SequenceComponentRole.PressStation, optionalIfAbsent: true),
                    };

                default:
                    return new[]
                    {
                        new SequenceMappingEntry("00", "Overall Machine", 0, 0, SequenceComponentRole.OverallMachine),
                    };
            }
        }
    }

    public sealed class SequenceStateSnapshot
    {
        public string SequenceId { get; set; } = string.Empty;
        public short ModuleNo { get; set; }
        public string Name { get; set; } = string.Empty;
        public SequenceExecutionKind Kind { get; set; } = SequenceExecutionKind.Sequence_Serial;
        public SequenceComponentRole Role { get; set; } = SequenceComponentRole.Unspecified;
        public int SequenceSerial { get; set; }
        public int SequenceParallel { get; set; }
        public int? RawState { get; set; }
        public bool IsDegraded { get; set; }
        public bool IsWorkaroundActive { get; set; }
        public bool IsOnline { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    public sealed class SequenceAggregationResult
    {
        public int? AggregatedState { get; set; }
        public bool HasPrecedenceRule { get; set; }
        public bool DegradedStatus { get; set; }

        /// <summary>
        /// Emits <c>"degraded"</c> or <c>null</c> per DFM p.12 Logic Description.
        /// Note DFM ambiguity: p.12 Bullet 1 &amp; p.14 table list <c>"all running"</c> as default,
        /// whereas p.12 Logic Description specifies <c>null</c> when fully recovered.
        /// </summary>
        public string DegradedStatusPayloadValue => DegradedStatus ? "degraded" : null;

        public IReadOnlyList<string> DegradedSequences { get; set; } = new List<string>();

        /// <summary>
        /// List of down sequence IDs (DFM p.12 string format ex. <c>["11", "21"]</c>; p.14 shows <c>[1, 2]</c>),
        /// or <c>null</c> if no sequence is down.
        /// </summary>
        public IReadOnlyList<string> DegradedSequencePayloadValue =>
            DegradedSequences != null && DegradedSequences.Count > 0 ? DegradedSequences : null;

        public bool CanProcessUnits { get; set; } = true;

        /// <summary>
        /// DFM p.12 "Sequence 0 Down Logic" targets that must emit state 5 payloads on a down trigger
        /// (e.g. ["00", "21"], ["00", "10", "21", ...], or ["21"] only when 21 is already degraded).
        /// </summary>
        public IReadOnlyList<string> State5PayloadTargets { get; set; } = new List<string>();

        public IReadOnlyList<SequenceStateSnapshot> SerialStates { get; set; } = new List<SequenceStateSnapshot>();
        public IReadOnlyList<SequenceStateSnapshot> ParallelStates { get; set; } = new List<SequenceStateSnapshot>();
        public string DiagnosticsMessage { get; set; } = string.Empty;
    }

    public interface ISequenceStatePrecedencePolicy
    {
        SequenceAggregationResult Aggregate(IReadOnlyList<SequenceStateSnapshot> sequences);
    }

    /// <summary>
    /// Implements Audio SW DFM v5.6 pp.12-13 Machine State by Sequence aggregation rules,
    /// including D-SCUD serial/parallel station capability, degraded status/list tracking,
    /// and Sequence 0 Down Logic payload suppression/emission.
    /// </summary>
    public sealed class DfmSequencePrecedencePolicy : ISequenceStatePrecedencePolicy
    {
        public DfmSequencePrecedencePolicy(SequenceMachineFamily machineFamily)
        {
            MachineFamily = machineFamily;
            Mappings = DfmSequenceCatalog.ForMachine(machineFamily);
        }

        public SequenceMachineFamily MachineFamily { get; }
        public IReadOnlyList<SequenceMappingEntry> Mappings { get; }

        public SequenceAggregationResult EvaluateState5Event(
            IReadOnlyList<SequenceStateSnapshot> sequences,
            string triggeredSequenceId,
            bool wasOverallDegraded,
            IReadOnlyCollection<string> previousDegradedSequences)
        {
            SequenceAggregationResult baseResult = Aggregate(sequences);
            var targets = new List<string>();
            string trigger = (triggeredSequenceId ?? string.Empty).Trim();

            if (string.Equals(trigger, "00", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trigger, "0", StringComparison.OrdinalIgnoreCase))
            {
                targets.Add("00");
                foreach (SequenceStateSnapshot seq in sequences ?? new SequenceStateSnapshot[0])
                {
                    if (!string.IsNullOrWhiteSpace(seq.SequenceId)
                        && !string.Equals(seq.SequenceId.Trim(), "00", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(seq.SequenceId.Trim(), "0", StringComparison.OrdinalIgnoreCase))
                    {
                        targets.Add(seq.SequenceId.Trim());
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(trigger))
            {
                bool alreadyInDegraded = wasOverallDegraded
                    && previousDegradedSequences != null
                    && previousDegradedSequences.Any(d => string.Equals(d, trigger, StringComparison.OrdinalIgnoreCase));

                if (!wasOverallDegraded || !alreadyInDegraded)
                    targets.Add("00");

                targets.Add(trigger);
            }

            baseResult.State5PayloadTargets = targets.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return baseResult;
        }

        public SequenceAggregationResult Aggregate(IReadOnlyList<SequenceStateSnapshot> sequences)
        {
            IReadOnlyList<SequenceStateSnapshot> list = sequences ?? new List<SequenceStateSnapshot>();
            List<SequenceStateSnapshot> serial = list.Where(s => s.Kind == SequenceExecutionKind.Sequence_Serial).ToList();
            List<SequenceStateSnapshot> parallel = list.Where(s => s.Kind == SequenceExecutionKind.Sequence_Parallel).ToList();
            List<SequenceStateSnapshot> subSequences = list
                .Where(s => s.SequenceSerial > 0 || (!string.Equals(s.SequenceId, "00", StringComparison.OrdinalIgnoreCase)
                                                    && !string.Equals(s.SequenceId, "0", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (subSequences.Count == 0)
            {
                SequenceStateSnapshot overall = list.FirstOrDefault();
                int? state = overall != null && overall.IsOnline ? overall.RawState : (int?)0;
                return new SequenceAggregationResult
                {
                    AggregatedState = state,
                    HasPrecedenceRule = true,
                    DegradedStatus = false,
                    DegradedSequences = new List<string>(),
                    CanProcessUnits = state != 5,
                    SerialStates = serial,
                    ParallelStates = parallel,
                    DiagnosticsMessage = "Single-sequence evaluation completed for " + MachineFamily + ".",
                };
            }

            bool anyExplicitOffline = list.All(s => !s.IsOnline);
            bool anyWithRawState = subSequences.Any(s => s.RawState.HasValue);
            if (!anyExplicitOffline && !anyWithRawState)
            {
                return new SequenceAggregationResult
                {
                    AggregatedState = null,
                    HasPrecedenceRule = true,
                    DegradedStatus = false,
                    DegradedSequences = new List<string>(),
                    CanProcessUnits = true,
                    SerialStates = serial,
                    ParallelStates = parallel,
                    DiagnosticsMessage = "Per-sequence PLC ADS state symbols are unavailable; sequence aggregation cannot determine machine state.",
                };
            }

            List<string> degradedIds = subSequences
                .Where(s => s.IsDegraded || !s.IsOnline || s.RawState == 5)
                .Select(s => string.IsNullOrWhiteSpace(s.SequenceId) ? s.Name : s.SequenceId.Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            bool anyOnline = subSequences.Any(s => s.IsOnline && s.RawState.HasValue);
            bool overallFaulted = list.Any(s =>
                (s.SequenceSerial == 0 && s.SequenceParallel == 0 || string.Equals(s.SequenceId, "00", StringComparison.OrdinalIgnoreCase))
                && s.IsOnline && s.RawState == 5);
            bool unrecoveredActiveFault = subSequences.Any(s => s.IsOnline && s.RawState == 5 && !s.IsDegraded);
            bool canProcess = CanMachineProcessUnits(subSequences);
            bool isDegraded = degradedIds.Count > 0 && canProcess && !unrecoveredActiveFault && !overallFaulted;

            int? overallState;
            if (!anyOnline)
            {
                overallState = 0;
            }
            else if (overallFaulted || unrecoveredActiveFault || !canProcess)
            {
                overallState = 5;
            }
            else if (subSequences.Any(s => s.IsOnline && !s.IsDegraded && s.RawState == 1))
            {
                overallState = 1;
            }
            else if (subSequences.Any(s => s.IsOnline && !s.IsDegraded && s.RawState.HasValue && s.RawState.Value != 0))
            {
                overallState = 2;
            }
            else
            {
                overallState = 2;
            }

            return new SequenceAggregationResult
            {
                AggregatedState = overallState,
                HasPrecedenceRule = true,
                DegradedStatus = isDegraded || (overallState != 5 && degradedIds.Count > 0),
                DegradedSequences = degradedIds,
                CanProcessUnits = canProcess,
                SerialStates = serial,
                ParallelStates = parallel,
                DiagnosticsMessage = "DFM v5.6 p.12-13 evaluation (" + MachineFamily + "): State=" + overallState
                    + ", CanProcessUnits=" + canProcess
                    + ", Degraded=" + (isDegraded ? string.Join(",", degradedIds) : "null"),
            };
        }

        private bool CanMachineProcessUnits(IReadOnlyList<SequenceStateSnapshot> subSequences)
        {
            if (MachineFamily == SequenceMachineFamily.DScud
                || MachineFamily == SequenceMachineFamily.Scud31
                || MachineFamily == SequenceMachineFamily.Laser30
                || MachineFamily == SequenceMachineFamily.SScud)
            {
                // L/UL (Serial = 1): if present and down/disabled, manual workaround must be active.
                SequenceStateSnapshot lul = subSequences.FirstOrDefault(s => s.SequenceSerial == 1 || s.Role == SequenceComponentRole.LulModule);
                if (lul != null && (!lul.IsOnline || lul.RawState == 5 || lul.IsDegraded) && !lul.IsWorkaroundActive)
                    return false;

                // Parallel gantries (Serial = 2): at least one gantry must be operational (not down/disabled).
                List<SequenceStateSnapshot> gantries = subSequences
                    .Where(s => s.SequenceSerial == 2 || s.Role == SequenceComponentRole.Gantry1 || s.Role == SequenceComponentRole.Gantry2)
                    .ToList();
                if (gantries.Count > 0 && !gantries.Any(g => g.IsOnline && !g.IsDegraded && g.RawState != 5))
                    return false;

                return true;
            }

            // Generic multi-sequence rule (p.12 High Level Sequence 0 Logic):
            // Any serial sequence down without workaround halts production; parallel groups need >= 1 operational.
            foreach (SequenceStateSnapshot serial in subSequences.Where(s => s.Kind == SequenceExecutionKind.Sequence_Serial))
            {
                if ((!serial.IsOnline || serial.RawState == 5 || serial.IsDegraded) && !serial.IsWorkaroundActive)
                    return false;
            }

            List<SequenceStateSnapshot> parallel = subSequences.Where(s => s.Kind == SequenceExecutionKind.Sequence_Parallel).ToList();
            if (parallel.Count > 0 && !parallel.Any(p => p.IsOnline && !p.IsDegraded && p.RawState != 5))
                return false;

            return true;
        }
    }
}
