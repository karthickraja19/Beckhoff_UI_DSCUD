using System;
using System.Collections.Generic;
using Nova.Abstractions.Services;

namespace Nova.Hive
{
    /// <summary>
    /// Everything HIVE reporting needs to know about this machine. Filled in at startup
    /// from App.config and the station profile.
    /// </summary>
    public sealed class HiveSettings
    {
        /// <summary>
        /// False on a desk with no HIVE gateway: nothing is sent, but alarms and the
        /// pop-up still work. On the line HIVE may not be switched off without AME approval.
        /// Starts from App.config and can be switched on the HIVE Control tab
        /// (<see cref="HiveControl"/>), so it is read every time something is sent.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>Address of the HIVE gateway, e.g. "http://10.0.0.2:5008".</summary>
        public string GatewayUrl { get; set; } = "http://10.0.0.2:5008";

        /// <summary>Machine type from the DFM list, e.g. "disp_hm".</summary>
        public string MachineType { get; set; } = "";

        /// <summary>Software version in the DFM's format, e.g. "APL_1.0.1.1_251216_POR".</summary>
        public string SoftwareVersion { get; set; } = "";

        /// <summary>
        /// SHA-1 of the main software, sent as MS_SHA1 when <see cref="ReadHashKeys"/> is
        /// not set.
        /// </summary>
        public string MainSoftwareHash { get; set; } = "";

        /// <summary>
        /// Reads every hash key set on the PD-15 page, live (slide 12: "Hash keys are sent
        /// with every machine_state payload ... live values from software"). Called on every
        /// state change. Null sends only <see cref="MainSoftwareHash"/>.
        /// </summary>
        public Func<IReadOnlyList<HashKeyReading>> ReadHashKeys { get; set; }

        /// <summary>Sub-machine number. 0 means the machine as a whole.</summary>
        public int Sequence { get; set; }

        /// <summary>DFM v5.6 pp.12-13: Serial sequence identifier (0 for overall station).</summary>
        public int SequenceSerial { get; set; }

        /// <summary>DFM v5.6 pp.12-13: Parallel sequence identifier (0 for overall/serial).</summary>
        public int SequenceParallel { get; set; }

        /// <summary>True when the station has multiple sub-sequences reporting degraded_status/degraded_sequence.</summary>
        public bool IsMultiSequence { get; set; }

        /// <summary>
        /// The machine's sub-sequences (DFM v5.6 p.13; symbol map section Sequences), without
        /// the overall machine. Empty: only the machine itself is reported.
        /// </summary>
        public IReadOnlyList<HiveSequence> Sequences { get; set; } = new List<HiveSequence>();

        /// <summary>The p.13 machine type, which decides whether the machine can still process units with a sequence down.</summary>
        public Nova.Abstractions.Machine.SequenceMachineFamily MachineFamily { get; set; }

        /// <summary>Folder for the HIVE log: what was sent and what came back.</summary>
        public string LogFolder { get; set; } = @"C:\TEAL_Log_Data\HIVE";

        /// <summary>File that keeps the last state, so the state is still right after a restart.</summary>
        public string StateFile { get; set; } = @"C:\Hive\LatestHiveState.ini";

        /// <summary>
        /// File that keeps the payloads the gateway has not accepted yet, so they are still
        /// sent after the HMI was closed (HIVE PayloadSpec 5.6). Blank puts it beside
        /// <see cref="StateFile"/> as HivePending.json.
        /// </summary>
        public string PendingFile { get; set; } = "";

        /// <summary>CSV file that maps PLC alarm codes to HIVE error codes.</summary>
        public string ErrorCodeFile { get; set; } = "";

        /// <summary>
        /// The PLC variable that says what state the machine is in. The HIVE state is
        /// worked out from it - see <see cref="HiveStateMachine.MachineStateChanged"/>.
        /// Leave blank to leave the machine state unread.
        /// </summary>
        public string MachineStateSymbol { get; set; } = "";

        /// <summary>
        /// The PLC variable that says a unit entered the machine (slides 7 and 8: Running
        /// follows units, not the PLC mode). Leave blank to keep the 90 s rule that starts
        /// when the PLC leaves auto. See <see cref="PlcUnitReader"/>.
        /// </summary>
        public string UnitEnteredSymbol { get; set; } = "";

        /// <summary>True when <see cref="UnitEnteredSymbol"/> is an INT counter, false for a BOOL pulse.</summary>
        public bool UnitEnteredIsCounter { get; set; }

        /// <summary>
        /// How long one machine_data upload may wait for the gateway's 200/201 (S12 Data
        /// Upload Process Flow: 2 seconds, then the next attempt).
        /// </summary>
        public TimeSpan UnitTimeout { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>
        /// How many times a machine_data upload is tried before HIVE counts as not answering
        /// (S12: three). The DFM (slide 14) wants the 200/201 within 3 seconds; set 1 attempt
        /// of 3 seconds to follow that to the letter.
        /// </summary>
        public int UnitAttempts { get; set; } = 3;
    }
}
