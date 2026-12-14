using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    /// <summary>The operation mode of a CNC channel (the PLC's ST_UI_To_PLC mode requests).</summary>
    public enum CncMode
    {
        /// <summary>No mode is reported active.</summary>
        None = 0,
        Auto = 1,
        Mdi = 2,
        /// <summary>Jog (manual) mode.</summary>
        Jog = 3,
        /// <summary>Reference (homing) mode.</summary>
        Reference = 4,
    }

    /// <summary>The PLC's nJogMode: 1 rapid, 2 user defined speed, 3 inching.</summary>
    public enum CncJogType
    {
        Rapid = 1,
        UserSpeed = 2,
        Inching = 3,
    }

    /// <summary>One jog: which axis, which way and how.</summary>
    public sealed class CncJogRequest
    {
        /// <summary>The axis number inside its channel, 1 to the channel's axis count.</summary>
        public int AxisIndex { get; set; }

        public bool Forward { get; set; }

        /// <summary>Only the plus / minus key is written: the PLC decides the axis, jog type and speed.</summary>
        public bool KeyOnly { get; set; }

        public CncJogType Type { get; set; } = CncJogType.UserSpeed;

        /// <summary>mm/min (deg/min for a rotary axis); used by <see cref="CncJogType.UserSpeed"/> and <see cref="CncJogType.Inching"/>.</summary>
        public double SpeedMmPerMin { get; set; }

        /// <summary>Inching step in the PLC's unit: 1 = 0.001 mm, 10 = 0.01 mm, 100 = 0.1 mm.</summary>
        public uint InchingValue { get; set; }
    }

    /// <summary>A single-axis PLCopen move (MC_MoveAbsolute / MC_MoveRelative of the channel's axis).</summary>
    public sealed class CncAxisMove
    {
        /// <summary>Absolute target, or distance for a relative move (mm / deg).</summary>
        public double Position { get; set; }

        public double Velocity { get; set; }

        public double Acceleration { get; set; }

        public double Deceleration { get; set; }

        public double Jerk { get; set; }
    }

    /// <summary>
    /// A move run by the CNC in Auto mode: one G90 G01 block to these targets at this feed,
    /// written to a program file the channel runs.
    /// </summary>
    public sealed class CncAutoMove
    {
        /// <summary>Axis number in the channel to its target (mm / deg, program coordinates).</summary>
        public IDictionary<int, double> Targets { get; set; } = new Dictionary<int, double>();

        /// <summary>mm/min, above 0.</summary>
        public double FeedMmPerMin { get; set; }

        /// <summary>How near its target every axis must end, mm / deg (program coordinates).</summary>
        public double Tolerance { get; set; } = 0.05;
    }

    /// <summary>The PLC's answer to one PLCopen command (ST_PLCOpenAxisCmdStatus).</summary>
    public sealed class CncCommandStatus
    {
        public bool Done { get; set; }
        public bool Aborted { get; set; }
        public bool Error { get; set; }
        public int ErrorId { get; set; }
    }

    /// <summary>One axis of a channel as the PLC reports it (ST_AxisStatusData).</summary>
    public sealed class CncAxisStatus
    {
        public int Index { get; set; }
        public string Name { get; set; } = string.Empty;
        public double CommandVelocity { get; set; }
        public double ActualVelocity { get; set; }
        public double CommandPositionPcs { get; set; }
        public double ActualPositionPcs { get; set; }
        public double TargetPositionPcs { get; set; }
        public double DistanceToGoPcs { get; set; }
        public double CommandPositionAcs { get; set; }
        public double ActualPositionAcs { get; set; }
        public double TargetPositionAcs { get; set; }
        /// <summary>1 ready, 3 active, 5 hold, 7 error.</summary>
        public int State { get; set; }
        public bool HomingDone { get; set; }
        public double FollowingError { get; set; }
        public bool InPositionWindow { get; set; }
        public bool InPosition { get; set; }
        public bool Moving { get; set; }
        public bool Enabled { get; set; }
        public bool Error { get; set; }
        public CncCommandStatus Absolute { get; set; } = new CncCommandStatus();
        public CncCommandStatus Relative { get; set; } = new CncCommandStatus();
        public bool ReferenceDone { get; set; }
        public double PositionOffset { get; set; }
    }

    /// <summary>Everything the PLC reports about one CNC channel (ST_PLC_To_UI).</summary>
    public sealed class CncChannelStatus
    {
        public int Channel { get; set; }
        public bool Ready { get; set; }
        public bool CycleHold { get; set; }
        public bool Resetting { get; set; }
        public bool CycleRunning { get; set; }
        public bool ErrorState { get; set; }
        public bool AutoModeActive { get; set; }
        public bool MdiModeActive { get; set; }
        public bool JogModeActive { get; set; }
        public bool ReferenceModeActive { get; set; }

        /// <summary>The mode the PLC says is active (the first of Auto, MDI, Jog, Reference that is), None when none is.</summary>
        public CncMode ActiveMode
        {
            get
            {
                if (AutoModeActive) return CncMode.Auto;
                if (MdiModeActive) return CncMode.Mdi;
                if (JogModeActive) return CncMode.Jog;
                if (ReferenceModeActive) return CncMode.Reference;
                return CncMode.None;
            }
        }

        /// <summary>mm/min.</summary>
        public double ProgrammedFeed { get; set; }
        public double ActualFeed { get; set; }
        public int StopCondition { get; set; }
        public bool ErrorOccurred { get; set; }
        public bool WaitingForContinue { get; set; }
        public bool WaitingForTechFnAck { get; set; }
        public string RunningProgram { get; set; } = string.Empty;
        public bool MeasurementRunning { get; set; }
        public bool FeedHold { get; set; }
        public bool SingleBlock { get; set; }
        public bool OptionalStop { get; set; }
        public bool ResumeMotion { get; set; }

        /// <summary>M-code number to "on" (waiting for its acknowledge).</summary>
        public IReadOnlyDictionary<int, bool> MCodeOn { get; set; } = new Dictionary<int, bool>();

        /// <summary>VE variable number to the value the CNC holds.</summary>
        public IReadOnlyDictionary<int, double> VeValues { get; set; } = new Dictionary<int, double>();

        public IReadOnlyList<CncAxisStatus> Axes { get; set; } = new CncAxisStatus[0];
    }

    /// <summary>
    /// The PLC's CNC channel interface (GVL_Channel_Interface: ST_UI_To_PLC to the PLC, ST_PLC_To_UI back):
    /// modes, cycle start / stop, reset, feed override, program and MDI strings, jog, M-code
    /// acknowledges, VE variables and the single-axis PLCopen moves. Channels are numbered as the
    /// HMI numbers them (the stations, 1 and 2).
    /// </summary>
    public interface ICncChannelService
    {
        /// <summary>False when the channel interface is not mapped; <see cref="UnavailableReason"/> says why.</summary>
        bool IsAvailable { get; }

        string UnavailableReason { get; }

        /// <summary>The HMI channel numbers that are mapped to a PLC channel.</summary>
        IReadOnlyList<int> Channels { get; }

        /// <summary>The axis names by their number in the channel, in number order.</summary>
        IReadOnlyList<KeyValuePair<int, string>> AxisNames { get; }

        int MCodeFirst { get; }
        int MCodeLast { get; }
        int VeFirst { get; }
        int VeLast { get; }

        /// <summary>Follows the channel's status until disposed (only while a screen or a move needs it).</summary>
        IDisposable FollowStatus(int channel);

        /// <summary>The last status the PLC pushed, or null when there is none (not followed, not live).</summary>
        CncChannelStatus ReadStatus(int channel);

        /// <summary>The channel's status changed; raised on the ADS thread with the channel number.</summary>
        event EventHandler<int> StatusChanged;

        /// <summary>The CNC axes' enable (one BOOL for every channel), read once.</summary>
        Task<bool> ReadAxesEnabledAsync();

        Task SetAxesEnabledAsync(bool enabled);

        /// <summary>Pulses the mode request and waits up to <paramref name="timeout"/> for the PLC to report it active.</summary>
        Task SelectModeAsync(int channel, CncMode mode, TimeSpan timeout, CancellationToken token = default(CancellationToken));

        Task ResetAsync(int channel);

        Task CycleStartAsync(int channel);

        Task CycleStopAsync(int channel);

        /// <summary>0 to 100 %.</summary>
        Task SetFeedOverrideAsync(int channel, int percent);

        /// <summary>The feed override last written by the HMI, read once from the PLC.</summary>
        Task<int> ReadFeedOverrideAsync(int channel);

        Task WriteProgramPathAsync(int channel, string path);

        Task WriteMdiProgramAsync(int channel, string block);

        /// <summary>The axis and jog settings are written and the key set TRUE. The channel must already be in jog mode.</summary>
        Task JogStartAsync(int channel, CncJogRequest request);

        /// <summary>Both jog keys FALSE; the PLC releases the jog on their falling edge.</summary>
        Task JogStopAsync(int channel);

        /// <summary>Pulses the M-code's acknowledge.</summary>
        Task AcknowledgeMCodeAsync(int channel, int mcode);

        Task WriteVeVariableAsync(int channel, int index, double value);

        /// <summary>
        /// A single-axis PLCopen move: the parameters, then bExecute TRUE until the PLC reports done,
        /// aborted or error (or the timeout), then bExecute FALSE. The result is the PLC's status.
        /// </summary>
        Task<CncCommandStatus> MoveAxisAsync(int channel, int axisIndex, bool relative, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken));

        /// <summary>Pulses bSetReference (or bClearReference); the PLC acts on it only in MDI mode.</summary>
        Task SetReferenceAsync(int channel, int axisIndex, bool set);

        /// <summary>Empty when <see cref="MoveInAutoAsync"/> can be used, otherwise why not (the map lacks what it needs).</summary>
        string MoveUnavailableReason { get; }

        /// <summary>True when the axis has a G-code name, so <see cref="MoveInAutoAsync"/> can move it.</summary>
        bool CanMoveInAuto(int axisIndex);

        /// <summary>
        /// Moves in Auto mode: writes the block (and M30) to the move program file, gives the PLC
        /// its path (sProgramPath), selects Auto mode (bAutoMode) and waits for it and Ready, pulses
        /// Cycle Start and waits until the program has run and the axes are at their targets.
        /// Refused while a program runs or the channel is in error. An error, the timeout or
        /// <paramref name="token"/> pulses Cycle Stop. Returns the block that was run.
        /// </summary>
        Task<string> MoveInAutoAsync(int channel, CncAutoMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken));
    }
}
