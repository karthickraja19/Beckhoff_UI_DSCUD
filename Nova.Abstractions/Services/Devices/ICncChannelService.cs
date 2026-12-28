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

    /// <summary>The PLC's nJOG_MODE: 1 rapid, 2 user defined speed, 3 inching.</summary>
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

        public CncJogType Type { get; set; } = CncJogType.UserSpeed;

        /// <summary>mm/min (deg/min for a rotary axis); used by <see cref="CncJogType.UserSpeed"/> and <see cref="CncJogType.Inching"/>.</summary>
        public double SpeedMmPerMin { get; set; }

        /// <summary>Inching step in 0.001 mm: 1 = 0.001 mm, 10 = 0.01 mm, 100 = 0.1 mm.</summary>
        public uint InchingValue { get; set; }
    }

    /// <summary>A single-axis move (the PLC runs it as MC_MoveAbsolute).</summary>
    public sealed class CncAxisMove
    {
        /// <summary>Absolute target, or distance for a relative move (mm / deg).</summary>
        public double Position { get; set; }

        /// <summary>mm/s (deg/s).</summary>
        public double Velocity { get; set; }

        public double Acceleration { get; set; }

        public double Deceleration { get; set; }

        /// <summary>Only <see cref="ICncChannelService.MoveAxisAsync"/> has one; the axis's own block takes none.</summary>
        public double Jerk { get; set; }
    }

    /// <summary>The PLC's answer to one PLCopen command (ST_PLCOpenAxisCmdStatus).</summary>
    public sealed class CncCommandStatus
    {
        public bool Done { get; set; }
        public bool Aborted { get; set; }
        public bool Error { get; set; }
        public int ErrorId { get; set; }
    }

    /// <summary>One axis of a channel as the PLC reports it (ST_AxisStatusData, and its own block's CNC_SD_HMI_DISPLAY).</summary>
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
        /// <summary>The drive's control loop is on: the axis can jog and move.</summary>
        public bool Enabled { get; set; }
        public bool Error { get; set; }

        /// <summary>The axis's own block (FB_CncSD) reports; while false the five values below mean nothing.</summary>
        public bool HasBlock { get; set; }

        /// <summary>The PLC switches this axis on; <see cref="Enabled"/> follows a moment later.</summary>
        public bool SwitchedOn { get; set; }

        /// <summary>The axis has its reference, which a move needs (a jog does not).</summary>
        public bool Referenced { get; set; }

        /// <summary>The axis's block has an alarm: it takes no jog or move until the machine is RESET.</summary>
        public bool AlarmActive { get; set; }

        /// <summary>The channel's manual mode is jogging this axis.</summary>
        public bool JogActive { get; set; }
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

        /// <summary>
        /// Writes an exception a screen caught into the error log, with its stack, so it can be traced.
        /// The same one again (status is shown up to ten times a second) is not written twice in a row.
        /// </summary>
        void LogScreenFault(string where, Exception ex);

        /// <summary>The channel's status changed; raised on the ADS thread with the channel number.</summary>
        event EventHandler<int> StatusChanged;

        /// <summary>
        /// Empty when the PLC's block for one axis (FB_CncSD) is mapped, otherwise why not: enable,
        /// jog, the moves by <see cref="MoveAxisToAsync"/> and the stop of an axis go through it.
        /// </summary>
        string AxisControlUnavailableReason { get; }

        /// <summary>
        /// Switches one axis on or off - the others are left as they are - and waits until the PLC
        /// reports it. The PLC takes it only in MANUAL. An axis that does not come on is switched
        /// off again, so it cannot come on later by itself.
        /// </summary>
        Task SetAxisEnabledAsync(int channel, int axisIndex, bool enabled, CancellationToken token = default(CancellationToken));

        /// <summary>
        /// Moves one axis through its own block and waits until it stands at its target (axis
        /// coordinates). A relative move's target is fixed once, from where the axis stands. Refused
        /// when the axis is off, has no reference, has an alarm, or a program runs. The timeout or
        /// <paramref name="token"/> stops the axis. Returns the target.
        /// </summary>
        Task<double> MoveAxisToAsync(int channel, int axisIndex, bool relative, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken));

        /// <summary>Ends the block-driven move of every axis of the channel; the PLC takes it in every mode.</summary>
        Task StopAxesAsync(int channel);

        /// <summary>The axis's own error reset. An alarm of its block needs the machine's RESET.</summary>
        Task ClearAxisErrorAsync(int channel, int axisIndex);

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

        /// <summary>
        /// The jog settings written, the axis's jog bit set TRUE, and the PLC seen to jog it. The
        /// PLC selects the channel's manual mode itself. The axis must be on.
        /// </summary>
        Task JogStartAsync(int channel, CncJogRequest request);

        /// <summary>The jog bits of the channel's jogging axis FALSE: the PLC stops it.</summary>
        Task JogStopAsync(int channel);

        /// <summary>Pulses the M-code's acknowledge.</summary>
        Task AcknowledgeMCodeAsync(int channel, int mcode);

        Task WriteVeVariableAsync(int channel, int index, double value);

        /// <summary>
        /// The 5 axis calibration's single-axis absolute move, through the channel interface (stAbsCmd),
        /// not the axis's block: the parameters, then bExecute TRUE until the PLC reports done, aborted
        /// or error (or the timeout), then bExecute FALSE. The result is the PLC's status.
        /// </summary>
        Task<CncCommandStatus> MoveAxisAsync(int channel, int axisIndex, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken));

        /// <summary>Pulses bSetReference (or bClearReference); the PLC acts on it only in MDI mode.</summary>
        Task SetReferenceAsync(int channel, int axisIndex, bool set);
    }
}
