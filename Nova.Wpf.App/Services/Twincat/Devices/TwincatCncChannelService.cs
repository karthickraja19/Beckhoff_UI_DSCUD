using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.HmiDisplay;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// <see cref="ICncChannelService"/> over the PLC's CNC channel interface
    /// (GVL_Channel_Interface.CNCData.CNC_Ch[n], ST_ChannelData): every member of ST_UI_To_PLC is
    /// written one by one (never the whole struct - the PLC's dispensing sequence writes some of
    /// them itself), and ST_PLC_To_UI is followed whole as one ADS notification
    /// (<see cref="ST_PLC_To_UI"/>) while a screen or a move needs it. One axis - enable, jog,
    /// move, stop - goes through its own block, FB_CncSD (MAIN.cnccall, Cnc.AxisBlock), whose
    /// status (<see cref="CNC_SD_HMI_DISPLAY"/>) is followed with the channel's. Every variable
    /// name comes from the symbol map, section Cnc.
    /// </summary>
    /// <remarks>
    /// The PLC takes the mode requests, reset, cycle start / stop, the M-code acknowledges and the
    /// reference commands on a rising edge (FB_WriteCNCData's R_TRIGs), so each is held TRUE for
    /// 200 ms. The one exception is bAutoMode: it stays TRUE until the PLC reports Auto, and the
    /// HMI writes it FALSE whenever both are TRUE, whoever set it (by decision, 2026-12-13).
    /// FB_CncSD's command bits are written TRUE once: the PLC clears them itself, taken or not, so
    /// each command is confirmed from the status. Its two jog bits are levels it never clears:
    /// TRUE while the key is held, FALSE when let go, and FALSE again whenever the PLC connects.
    /// </remarks>
    public sealed class TwincatCncChannelService : ICncChannelService
    {
        private const int PulseMs = 200;

        /// <summary>How long an axis may take to come on or go off (it stops first when it moves).</summary>
        private static readonly TimeSpan EnableTimeout = TimeSpan.FromSeconds(5);

        private readonly TwincatPlcConnection _plc;
        private readonly PlcSubscriptions _subscriptions;
        private readonly CncSymbols _cnc;
        private readonly Dictionary<int, int> _plcChannels = new Dictionary<int, int>();
        private readonly ConcurrentDictionary<string, int> _channelOfStatus =
            new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Each channel's (bAutoMode, bAutoModeEnabled), found by either symbol. Filled in the constructor only.
        private readonly Dictionary<string, KeyValuePair<string, string>> _autoRequests =
            new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);

        public TwincatCncChannelService(TwincatPlcConnection plc, PlcSubscriptions subscriptions, CncSymbols cnc)
        {
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            _cnc = cnc ?? new CncSymbols();
            _cnc.Members = _cnc.Members ?? new CncMemberSymbols();
            _cnc.AxisCommand = _cnc.AxisCommand ?? new CncAxisCommandSymbols();
            _cnc.AxisBlock = _cnc.AxisBlock ?? new CncAxisBlockSymbols();

            foreach (var channel in _cnc.Channels ?? new Dictionary<string, CncChannelSymbols>())
            {
                int number;
                if (channel.Value != null && channel.Value.PlcChannel >= 1 && int.TryParse(channel.Key, out number))
                {
                    _plcChannels[number] = channel.Value.PlcChannel;
                    string status = _cnc.PathOf(channel.Value.PlcChannel, _cnc.Members.Status);
                    if (status.Length > 0)
                        _channelOfStatus[status] = number;
                    foreach (KeyValuePair<string, Type> axisStatus in AxisStatusSymbols(channel.Value.PlcChannel))
                        _channelOfStatus[axisStatus.Key] = number;

                    // Watched for the life of the HMI: the Auto request is cleared whoever set it.
                    string request = _cnc.PathOf(channel.Value.PlcChannel, _cnc.Members.AutoModeRequest);
                    string active = _cnc.PathOf(channel.Value.PlcChannel, _cnc.Members.AutoModeActive);
                    if (request.Length > 0 && active.Length > 0)
                    {
                        _autoRequests[request] = _autoRequests[active] = new KeyValuePair<string, string>(request, active);
                        _subscriptions.Watch(request, typeof(bool));
                        _subscriptions.Watch(active, typeof(bool));
                    }
                }
            }

            Channels = _plcChannels.Keys.OrderBy(n => n).ToList();
            AxisNames = (_cnc.AxisIndex ?? new Dictionary<string, int>())
                .Where(a => a.Value >= 1 && a.Value <= ST_PLC_To_UI.AxisCount)
                .OrderBy(a => a.Value)
                .Select(a => new KeyValuePair<int, string>(a.Value, a.Key))
                .ToList();

            _subscriptions.ValueChanged += OnValueChanged;
            _subscriptions.LiveChanged += OnLiveChanged;
            OnLiveChanged(this, EventArgs.Empty);
        }

        /// <summary>The status of each of the channel's axis blocks and its alarm flag; none when they are not mapped.</summary>
        private IEnumerable<KeyValuePair<string, Type>> AxisStatusSymbols(int plcChannel)
        {
            for (int axis = 1; axis <= ST_PLC_To_UI.AxisCount; axis++)
            {
                string status = _cnc.AxisBlockPath(_cnc.AxisBlock.Status, plcChannel, axis);
                if (status.Length > 0)
                    yield return new KeyValuePair<string, Type>(status, typeof(CNC_SD_HMI_DISPLAY));

                string alarm = _cnc.AxisBlockPath(_cnc.AxisBlock.AlarmActive, plcChannel, axis);
                if (alarm.Length > 0)
                    yield return new KeyValuePair<string, Type>(alarm, typeof(bool));
            }
        }

        public bool IsAvailable => UnavailableReason.Length == 0;

        public string UnavailableReason
        {
            get
            {
                if (!_cnc.IsMapped)
                    return "Cnc.Channel is blank in Data\\" + PlcSymbolMap.FileName + ": the CNC channel interface is not mapped.";
                if (!PlcSymbolMap.Has(_cnc.Members.Status))
                    return "Cnc.Members.Status is blank in Data\\" + PlcSymbolMap.FileName + ": the channel's status (ST_PLC_To_UI) is not mapped.";
                if (_plcChannels.Count == 0)
                    return "Cnc.Channels in Data\\" + PlcSymbolMap.FileName + " maps no channel.";
                return string.Empty;
            }
        }

        public IReadOnlyList<int> Channels { get; }

        public IReadOnlyList<KeyValuePair<int, string>> AxisNames { get; }

        public int MCodeFirst => ST_PLC_To_UI.MCodeFirst;
        public int MCodeLast => ST_PLC_To_UI.MCodeFirst + ST_PLC_To_UI.MCodeCount - 1;
        public int VeFirst => ST_PLC_To_UI.VeFirst;
        public int VeLast => ST_PLC_To_UI.VeFirst + ST_PLC_To_UI.VeCount - 1;

        public event EventHandler<int> StatusChanged;

        // ==================================================================
        // Status
        // ==================================================================

        public IDisposable FollowStatus(int channel)
        {
            string symbol = StatusSymbol(channel);
            var symbols = new List<KeyValuePair<string, Type>> { new KeyValuePair<string, Type>(symbol, typeof(ST_PLC_To_UI)) };
            symbols.AddRange(AxisStatusSymbols(PlcChannel(channel)));

            // The other channels too: an axis swapped in from one is still reported there (TryGetDrive).
            foreach (int other in _plcChannels.Keys.Where(c => c != channel))
                symbols.Add(new KeyValuePair<string, Type>(StatusSymbol(other), typeof(ST_PLC_To_UI)));
            return _subscriptions.Follow(symbols);
        }

        public CncChannelStatus ReadStatus(int channel)
        {
            string symbol;
            try
            {
                symbol = StatusSymbol(channel);
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            ST_PLC_To_UI raw;
            return _subscriptions.TryGet(symbol, out raw) ? Convert(channel, raw) : null;
        }

        private string _lastScreenFault;

        public void LogScreenFault(string where, Exception ex)
        {
            string fault = where + ": " + ex.GetType().Name + ": " + ex.Message;
            if (Interlocked.Exchange(ref _lastScreenFault, fault) != fault)
                Logger.WriteLog(LogType.Error, "CNC", "Screen", fault, ex.ToString());
        }

        private void OnValueChanged(object sender, string symbol)
        {
            int channel;
            if (symbol != null && _channelOfStatus.TryGetValue(symbol, out channel))
            {
                StatusChanged?.Invoke(this, channel);
                foreach (int other in Channels.Where(c => c != channel && HasAxisOf(c, _plcChannels[channel])))
                    StatusChanged?.Invoke(this, other);
            }

            // Request TRUE and Auto reported: the request has been taken, so it goes FALSE again.
            // This is the ADS thread; Write does the PLC call on a worker thread.
            KeyValuePair<string, string> auto;
            if (symbol != null && _autoRequests.TryGetValue(symbol, out auto)
                && _subscriptions.Get<bool>(auto.Key) && _subscriptions.Get<bool>(auto.Value))
            {
                _ = Write("Auto mode request", () => _plc.WriteSymbol(auto.Key, false));
            }
        }

        /// <summary>
        /// The PlcToUi entry of the drive that is behind an axis block now. PlcToUi's drive values stay with
        /// the channel the drive belongs to by configuration (gpAxIndexOffset: drives 0..6 = channel 1,
        /// 7..13 = channel 2), also after an axis swap; the block says which drive it has.
        /// False while that channel's status has not arrived.
        /// </summary>
        private bool TryGetDrive(CNC_SD_HMI_DISPLAY block, int plcChannel, ST_PLC_To_UI own, out ST_AxisStatusData drive)
        {
            drive = default(ST_AxisStatusData);
            if (block.nHLI_AXIS_IDX < 0)
                return false;

            int driveChannel = DriveChannel(block);
            int place = block.nHLI_AXIS_IDX % ST_PLC_To_UI.AxisCount;
            ST_PLC_To_UI status = own;
            if (driveChannel != plcChannel && !_subscriptions.TryGet(_cnc.PathOf(driveChannel, _cnc.Members.Status), out status))
                return false;
            if (status.stAxisCmdStatus == null || place >= status.stAxisCmdStatus.Length)
                return false;

            drive = status.stAxisCmdStatus[place];
            return true;
        }

        /// <summary>The PLC channel the block's drive belongs to by configuration.</summary>
        private static int DriveChannel(CNC_SD_HMI_DISPLAY block)
        {
            return block.nHLI_AXIS_IDX / ST_PLC_To_UI.AxisCount + 1;
        }

        /// <summary>True while the channel has an axis swapped in from <paramref name="plcChannel"/>.</summary>
        private bool HasAxisOf(int channel, int plcChannel)
        {
            for (int axis = 1; axis <= ST_PLC_To_UI.AxisCount; axis++)
            {
                CNC_SD_HMI_DISPLAY block;
                if (_subscriptions.TryGet(_cnc.AxisBlockPath(_cnc.AxisBlock.Status, _plcChannels[channel], axis), out block)
                    && block.bAXIS_EXISTS && block.nHLI_AXIS_IDX >= 0 && DriveChannel(block) == plcChannel)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Each axis from its own block (FB_CncSD), which follows an axis swap. From PlcToUi come only the program
        /// (PCS) positions and the command answers, which belong to the place in the channel, and what the block
        /// does not have (control loop on, commanded values, state), read where the block's drive is.
        /// An axis in no channel (released) has HasBlock false and zeros.
        /// </summary>
        private CncChannelStatus Convert(int channel, ST_PLC_To_UI raw)
        {
            var mcodes = new Dictionary<int, bool>();
            for (int i = 0; i < ST_PLC_To_UI.MCodeCount; i++)
                mcodes[ST_PLC_To_UI.MCodeFirst + i] = raw.MCodeOn != null && i < raw.MCodeOn.Length && raw.MCodeOn[i];

            var ve = new Dictionary<int, double>();
            for (int i = 0; i < ST_PLC_To_UI.VeCount; i++)
                ve[ST_PLC_To_UI.VeFirst + i] = raw.stVEVar != null && i < raw.stVEVar.Length ? raw.stVEVar[i] : 0d;

            var names = AxisNames.ToDictionary(a => a.Key, a => a.Value);
            int plcChannel = PlcChannel(channel);
            var axes = new List<CncAxisStatus>(ST_PLC_To_UI.AxisCount);
            for (int i = 0; i < ST_PLC_To_UI.AxisCount; i++)
            {
                ST_AxisStatusData a = raw.stAxisCmdStatus != null && i < raw.stAxisCmdStatus.Length ? raw.stAxisCmdStatus[i] : default(ST_AxisStatusData);
                string name;
                CNC_SD_HMI_DISPLAY block;
                ST_AxisStatusData drive = default(ST_AxisStatusData);
                bool hasBlock = _subscriptions.TryGet(_cnc.AxisBlockPath(_cnc.AxisBlock.Status, plcChannel, i + 1), out block) && block.bAXIS_EXISTS
                    && TryGetDrive(block, plcChannel, raw, out drive);
                if (!hasBlock)
                    block = default(CNC_SD_HMI_DISPLAY);
                axes.Add(new CncAxisStatus
                {
                    HasBlock = hasBlock,
                    SwitchedOn = hasBlock && block.bAXIS_ENABLE,
                    Referenced = hasBlock && block.bAXIS_REFERENCED,
                    JogActive = hasBlock && block.bJOG_ACTIVE,
                    AlarmActive = hasBlock && _subscriptions.Get(_cnc.AxisBlockPath(_cnc.AxisBlock.AlarmActive, plcChannel, i + 1), false),
                    Index = i + 1,
                    Name = names.TryGetValue(i + 1, out name) ? name : "Axis " + (i + 1),
                    CommandVelocity = drive.rCmdVelo,
                    ActualVelocity = block.lAXIS_CUR_VELOCITY,
                    CommandPositionPcs = a.rCmdPosPCS,
                    ActualPositionPcs = a.rActPosPCS,
                    TargetPositionPcs = a.rTargetPosPCS,
                    DistanceToGoPcs = a.rDisToGoPosPCS,
                    CommandPositionAcs = drive.rCmdPosACS,
                    ActualPositionAcs = block.lAXIS_CUR_POS,
                    TargetPositionAcs = block.lAXIS_TARGET_POS,
                    State = drive.nState,
                    HomingDone = block.bAXIS_REFERENCED,
                    FollowingError = block.lAXIS_FOLLOW_ERR,
                    InPositionWindow = drive.bInPosWindow,
                    InPosition = block.bAXIS_IN_POS,
                    Moving = block.bAXIS_RUNNING,
                    Enabled = drive.bEnabled,
                    Error = block.bAXIS_ERROR,
                    Absolute = Convert(a.stAbsCmdStatus),
                    Relative = Convert(a.stRelCmdStatus),
                    ReferenceDone = a.bReferenceDone,
                    PositionOffset = a.bPostitionOffset,
                });
            }

            return new CncChannelStatus
            {
                Channel = channel,
                Ready = raw.bReadyState,
                CycleHold = raw.bCyclehold,
                Resetting = raw.bReseting,
                CycleRunning = raw.bCycleRunning,
                ErrorState = raw.bErrorState,
                AutoModeActive = raw.bAutoModeEnabled,
                MdiModeActive = raw.bMDIModeEnabled,
                JogModeActive = raw.bJogModeEnabled,
                ReferenceModeActive = raw.bReferenceModeEnabled,
                ProgrammedFeed = raw.nPrgFeedRate,
                ActualFeed = raw.nActFeedRate,
                StopCondition = raw.nStopCondition,
                ErrorOccurred = raw.bErrorOccured,
                WaitingForContinue = raw.bWaitingForContinue,
                WaitingForTechFnAck = raw.bWaitingForTechFnAck,
                RunningProgram = raw.sCNCProgramFileNameRunning ?? string.Empty,
                MeasurementRunning = raw.bMeasurementRunning,
                FeedHold = raw.bFeedHold,
                SingleBlock = raw.bSingleBlock,
                OptionalStop = raw.bOptionalStop,
                ResumeMotion = raw.bResumeMotion,
                MCodeOn = mcodes,
                VeValues = ve,
                Axes = axes,
            };
        }

        private static CncCommandStatus Convert(ST_PLCOpenAxisCmdStatus s)
        {
            return new CncCommandStatus { Done = s.bDone, Aborted = s.bCommandAborted, Error = s.bError, ErrorId = s.nErrorID };
        }

        /// <summary>
        /// Follows the channel's status and waits for the PLC's first value: for a command that
        /// must see the channel's state, whatever is on screen.
        /// </summary>
        private CncChannelStatus WaitForStatus(int channel, TimeSpan timeout, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                CncChannelStatus status = ReadStatus(channel);
                if (status != null)
                    return status;

                token.ThrowIfCancellationRequested();

                // A missing symbol is not tried again until the PLC is subscribed anew: say so at once.
                string symbol = StatusSymbol(channel);
                if (_subscriptions.IsMissing(symbol) || DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException(_subscriptions.IsMissing(symbol)
                        ? symbol + " could not be subscribed (see the error log: missing in the PLC or a different size than ST_PLC_To_UI)"
                        : "no status from CNC channel " + channel + " (" + (_subscriptions.NotLiveReason ?? "no value yet") + ")");
                }

                Thread.Sleep(20);
            }
        }

        // ==================================================================
        // One axis through its own block (FB_CncSD): status, enable, stop, error reset
        // ==================================================================

        public string AxisControlUnavailableReason
        {
            get
            {
                string reason = UnavailableReason;
                if (reason.Length > 0)
                    return reason;
                return _cnc.AxisBlock.IsMapped
                    ? string.Empty
                    : "Cnc.AxisBlock is blank in Data\\" + PlcSymbolMap.FileName + ": the PLC's axis blocks (FB_CncSD) are not mapped, so no CNC axis can be enabled, jogged or moved.";
            }
        }

        /// <summary>The path of one command member of the axis's block; says which map entry is blank.</summary>
        private string AxisCommand(int channel, int axisIndex, string member, string mapEntry)
        {
            string reason = AxisControlUnavailableReason;
            if (reason.Length > 0)
                throw new InvalidOperationException(reason);
            if (axisIndex < 1 || axisIndex > ST_PLC_To_UI.AxisCount)
                throw new ArgumentOutOfRangeException(nameof(axisIndex), "Axis number " + axisIndex + " is not 1 to " + ST_PLC_To_UI.AxisCount + ".");

            string symbol = _cnc.AxisCommandPath(member, PlcChannel(channel), axisIndex);
            Require(symbol, "Cnc.AxisBlock." + mapEntry);
            return symbol;
        }

        private string AxisName(int axisIndex)
        {
            return AxisNames.Where(a => a.Key == axisIndex).Select(a => a.Value).FirstOrDefault() ?? "Axis " + axisIndex;
        }

        /// <summary>The axis as last pushed, or null while there is none from the channel or from its block.</summary>
        private CncAxisStatus ReadAxis(int channel, int axisIndex)
        {
            CncChannelStatus status = ReadStatus(channel);
            CncAxisStatus axis = status != null && axisIndex <= status.Axes.Count ? status.Axes[axisIndex - 1] : null;
            return axis != null && axis.HasBlock ? axis : null;
        }

        /// <summary>The axis's first status after the caller has followed the channel.</summary>
        private CncAxisStatus WaitForAxis(int channel, int axisIndex, TimeSpan timeout, CancellationToken token)
        {
            WaitForStatus(channel, timeout, token);
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                CncAxisStatus axis = ReadAxis(channel, axisIndex);
                if (axis != null)
                    return axis;

                token.ThrowIfCancellationRequested();

                // As in WaitForStatus. The PLC programs from before FB_CncMapping have no axis blocks.
                string symbol = _cnc.AxisBlockPath(_cnc.AxisBlock.Status, PlcChannel(channel), axisIndex);
                if (_subscriptions.IsMissing(symbol) || DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException(_subscriptions.IsMissing(symbol)
                        ? "the PLC program running has no " + symbol + " (or it is not a CNC_SD_HMI_DISPLAY of the same size). The CNC tab needs the PLC project with FB_CncMapping (MAIN.cnccall): download that version"
                        : "the PLC's block of axis " + AxisName(axisIndex) + " (" + symbol + ") reports no axis: the CNC is not running or has no such axis");
                }

                Thread.Sleep(20);
            }
        }

        public Task SetAxisEnabledAsync(int channel, int axisIndex, bool enabled, CancellationToken token = default(CancellationToken))
        {
            return Task.Run(() =>
            {
                string name = "Channel" + channel;
                try
                {
                    RequireLive();
                    string on = AxisCommand(channel, axisIndex, _cnc.AxisBlock.Enable, "Enable");
                    string off = AxisCommand(channel, axisIndex, _cnc.AxisBlock.Disable, "Disable");
                    using (FollowStatus(channel))
                    {
                        CncAxisStatus axis = WaitForAxis(channel, axisIndex, TimeSpan.FromSeconds(3), token);
                        if (enabled && axis.SwitchedOn && axis.Enabled)
                            return;

                        // Written once: the PLC clears the bit itself, whether or not it took it, so
                        // only its status says that it did.
                        _plc.WriteSymbol(enabled ? on : off, true);

                        DateTime deadline = DateTime.UtcNow + EnableTimeout;
                        while (true)
                        {
                            axis = ReadAxis(channel, axisIndex);
                            if (axis != null && (enabled ? axis.SwitchedOn && axis.Enabled : !axis.SwitchedOn))
                                break;

                            if (token.IsCancellationRequested || DateTime.UtcNow > deadline)
                            {
                                // The PLC keeps an enable it could not carry out (STO open) and would
                                // switch the axis on by itself later: take it back.
                                if (enabled)
                                    _plc.WriteSymbol(off, true);
                                token.ThrowIfCancellationRequested();
                                throw new TimeoutException(!enabled
                                    ? "the PLC did not switch it off (it takes this only with the axis's module in MANUAL)"
                                    : axis != null && axis.SwitchedOn
                                        ? "the PLC switched it on but its drive did not become enabled; it was switched off again"
                                        : "the PLC did not switch it on: the axis's module must be in MANUAL and its STO closed");
                            }

                            Thread.Sleep(20);
                        }
                    }

                    Logger.WriteLog(LogType.RunningLog, "CNC", name, AxisName(axisIndex) + (enabled ? " enabled." : " disabled."), string.Empty);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", name, AxisName(axisIndex) + " could not be " + (enabled ? "enabled" : "disabled") + ": " + ex.Message, ex.ToString());
                    throw;
                }
            }, token);
        }

        public Task StopAxesAsync(int channel)
        {
            return Write("Axis stop", () =>
            {
                // Every axis, each on its own: a failed write must not skip the others.
                var errors = new List<string>();
                for (int axis = 1; axis <= ST_PLC_To_UI.AxisCount; axis++)
                {
                    int index = axis;
                    Try(errors, () => _plc.WriteSymbol(AxisCommand(channel, index, _cnc.AxisBlock.Stop, "Stop"), true));
                }

                if (errors.Count > 0)
                    throw new InvalidOperationException(string.Join("; ", errors.Distinct()));
            });
        }

        public Task ClearAxisErrorAsync(int channel, int axisIndex)
        {
            return Write("Clear error of " + AxisName(axisIndex), () =>
                _plc.WriteSymbol(AxisCommand(channel, axisIndex, _cnc.AxisBlock.ClearError, "ClearError"), true));
        }

        /// <summary>
        /// Why the axis cannot jog (or move) now, or null. The PLC answers such a command with an
        /// alarm that blocks the axis until the machine is RESET, so it is not sent.
        /// </summary>
        private static string AxisRefusal(int channel, CncChannelStatus status, CncAxisStatus axis)
        {
            if (status.ErrorState)
                return "CNC channel " + channel + " is in error: Clear Error first";
            if (axis.AlarmActive)
                return axis.Name + " has an alarm in the PLC: press the machine's RESET first (Setting > Log)";
            if (!axis.SwitchedOn || !axis.Enabled)
                return axis.Name + " is not enabled: switch it on first";
            return null;
        }

        // ==================================================================
        // Mode, reset, cycle
        // ==================================================================

        public Task SelectModeAsync(int channel, CncMode mode, TimeSpan timeout, CancellationToken token = default(CancellationToken))
        {
            return Task.Run(() =>
            {
                RequireLive();
                using (FollowStatus(channel))
                {
                    SelectMode(channel, mode, timeout, token);
                }
            }, token);
        }

        /// <summary>The caller follows the channel's status.</summary>
        private void SelectMode(int channel, CncMode mode, TimeSpan timeout, CancellationToken token)
        {
            CncChannelStatus status = WaitForStatus(channel, timeout, token);
            if (IsActive(status, mode))
                return;

            string member;
            switch (mode)
            {
                case CncMode.Auto: member = _cnc.Members.AutoModeRequest; break;
                case CncMode.Mdi: member = _cnc.Members.MdiModeRequest; break;
                case CncMode.Jog: member = _cnc.Members.JogModeRequest; break;
                case CncMode.Reference: member = _cnc.Members.ReferenceModeRequest; break;
                default: throw new ArgumentOutOfRangeException(nameof(mode), "No mode to select.");
            }

            string request = Path(channel, member, "Cnc.Members." + mode + "ModeRequest");
            // Auto is held TRUE until the PLC reports it (PlcToUi.bAutoModeEnabled); the other modes are pulsed.
            bool hold = mode == CncMode.Auto;
            _plc.WriteSymbol(request, false);
            try
            {
                if (hold)
                    _plc.WriteSymbol(request, true);
                else
                    Pulse(request);

                DateTime deadline = DateTime.UtcNow + timeout;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    status = ReadStatus(channel);
                    if (status != null && IsActive(status, mode))
                        return;
                    if (status != null && status.ErrorState)
                        throw new InvalidOperationException("CNC channel " + channel + " is in error: reset it before changing the mode");
                    if (DateTime.UtcNow > deadline)
                        throw new TimeoutException("CNC channel " + channel + " did not go to " + ModeText(mode) + " mode"
                            + (mode == CncMode.Reference ? " (the PLC does not take this request: it is commented out in FB_WriteCNCData for safety)"
                                : status != null && status.CycleRunning ? " (a program is running)" : string.Empty));
                    Thread.Sleep(20);
                }
            }
            finally
            {
                // Confirmed or given up: FALSE again, so the next request is a new rising edge.
                if (hold)
                    _plc.WriteSymbol(request, false);
            }
        }

        private static bool IsActive(CncChannelStatus status, CncMode mode)
        {
            switch (mode)
            {
                case CncMode.Auto: return status.AutoModeActive;
                case CncMode.Mdi: return status.MdiModeActive;
                case CncMode.Jog: return status.JogModeActive;
                case CncMode.Reference: return status.ReferenceModeActive;
                default: return false;
            }
        }

        public static string ModeText(CncMode mode)
        {
            switch (mode)
            {
                case CncMode.Auto: return "Auto";
                case CncMode.Mdi: return "MDI";
                case CncMode.Jog: return "Jog";
                case CncMode.Reference: return "Reference";
                default: return "no";
            }
        }

        public Task ResetAsync(int channel)
        {
            return Write("Reset", () => Pulse(Path(channel, _cnc.Members.Reset, "Cnc.Members.Reset")));
        }

        public Task CycleStartAsync(int channel)
        {
            return Write("Cycle start", () => Pulse(Path(channel, _cnc.Members.CycleStart, "Cnc.Members.CycleStart")));
        }

        public Task CycleStopAsync(int channel)
        {
            return Write("Cycle stop", () => Pulse(Path(channel, _cnc.Members.CycleStop, "Cnc.Members.CycleStop")));
        }

        public Task SetFeedOverrideAsync(int channel, int percent)
        {
            return Write("Feed override", () =>
                _plc.WriteSymbol(Path(channel, _cnc.Members.FeedOverride, "Cnc.Members.FeedOverride"), (ushort)Math.Max(0, Math.Min(100, percent))));
        }

        public Task<int> ReadFeedOverrideAsync(int channel)
        {
            return Task.Run(() =>
            {
                string symbol = Path(channel, _cnc.Members.FeedOverride, "Cnc.Members.FeedOverride");
                RequireLive();
                return System.Convert.ToInt32(_plc.ReadSymbol(symbol), CultureInfo.InvariantCulture);
            });
        }

        public Task WriteProgramPathAsync(int channel, string path)
        {
            return Write("Program path", () =>
                _plc.WriteSymbol(Path(channel, _cnc.Members.ProgramPath, "Cnc.Members.ProgramPath"), path ?? string.Empty));
        }

        public Task WriteMdiProgramAsync(int channel, string block)
        {
            return Write("MDI program", () =>
                _plc.WriteSymbol(Path(channel, _cnc.Members.MdiProgram, "Cnc.Members.MdiProgram"), block ?? string.Empty));
        }

        // ==================================================================
        // Jog
        // ==================================================================

        /// <summary>
        /// Per channel: a lock taken by the whole of a jog start and of a jog stop, and a count
        /// every stop raises. A start that had not run yet when the key was let go sees the count
        /// changed and does not write its key, so a quick tap can never leave the key TRUE.
        /// </summary>
        private readonly Dictionary<int, object> _jogLocks = new Dictionary<int, object>();
        private readonly Dictionary<int, int> _jogStops = new Dictionary<int, int>();

        /// <summary>The axis whose jog bit this HMI set and has not cleared yet, by channel.</summary>
        private readonly ConcurrentDictionary<int, int> _jogAxes = new ConcurrentDictionary<int, int>();

        private object JogLock(int channel)
        {
            lock (_jogLocks)
            {
                object gate;
                if (!_jogLocks.TryGetValue(channel, out gate))
                {
                    gate = new object();
                    _jogLocks[channel] = gate;
                }

                return gate;
            }
        }

        private int JogStops(int channel)
        {
            lock (_jogLocks)
            {
                int count;
                return _jogStops.TryGetValue(channel, out count) ? count : 0;
            }
        }

        public Task JogStartAsync(int channel, CncJogRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            // Taken before anything is awaited: a stop issued after this call returns wins.
            int stopsAtStart = JogStops(channel);

            return Task.Run(() =>
            {
                try
                {
                    RequireLive();
                    CncAxisBlockSymbols b = _cnc.AxisBlock;
                    int index = request.AxisIndex;
                    string forward = AxisCommand(channel, index, b.JogForward, "JogForward");
                    string backward = AxisCommand(channel, index, b.JogBackward, "JogBackward");
                    string velocity = AxisCommand(channel, index, b.JogVelocity, "JogVelocity");
                    string mode = AxisCommand(channel, index, b.JogMode, "JogMode");
                    string increment = AxisCommand(channel, index, b.JogIncrement, "JogIncrement");

                    // The PLC raises an alarm for a speed or step of 0.
                    if (request.Type != CncJogType.Rapid && !(request.SpeedMmPerMin > 0d))
                        throw new InvalidOperationException("the jog speed must be above 0");
                    if (request.Type == CncJogType.Inching && request.InchingValue == 0)
                        throw new InvalidOperationException("the inching step must be above 0");

                    using (FollowStatus(channel))
                    {
                        // The start under the channel's jog lock: a stop never lands between the
                        // settings and the key. A stop asked for meanwhile waits, and the key is
                        // not set (the count has moved), so the wait is harmless.
                        lock (JogLock(channel))
                        {
                            if (Released(channel, stopsAtStart))
                                return;

                            CncAxisStatus axis = WaitForAxis(channel, index, TimeSpan.FromSeconds(3), CancellationToken.None);
                            CncChannelStatus status = WaitForStatus(channel, TimeSpan.FromSeconds(3), CancellationToken.None);
                            if (status.CycleRunning && !status.JogModeActive)
                                throw new InvalidOperationException("a CNC program is running in channel " + channel);
                            string refusal = AxisRefusal(channel, status, axis);
                            if (refusal != null)
                                throw new InvalidOperationException(refusal);

                            // Only one axis of a channel can jog: the one before must be let go.
                            StopJog(channel);

                            _plc.WriteSymbol(velocity, request.SpeedMmPerMin / 60d);
                            _plc.WriteSymbol(mode, (ushort)request.Type);
                            _plc.WriteSymbol(increment, request.InchingValue / 1000d);
                            if (Released(channel, stopsAtStart))
                                return;

                            // Known before the bit is set, so a stop always finds the axis.
                            _jogAxes[channel] = index;
                            _plc.WriteSymbol(request.Forward ? forward : backward, true);
                        }

                        WaitJogActive(channel, index, stopsAtStart);
                    }
                }
                catch (Exception ex)
                {
                    // The bit is a level the PLC never clears: left TRUE, the axis would jog as soon
                    // as whatever held it back goes away.
                    try
                    {
                        lock (JogLock(channel))
                        {
                            StopJog(channel);
                        }
                    }
                    catch (Exception)
                    {
                        // Logged by StopJog; the caller's own stop tries again.
                    }

                    Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Jog could not be started: " + ex.Message, ex.ToString());
                    throw;
                }
            });
        }

        /// <summary>
        /// Waits until the PLC jogs the axis (FB_CncMapping selects the channel's manual mode first)
        /// or the key is let go.
        /// </summary>
        private void WaitJogActive(int channel, int axisIndex, int stopsAtStart)
        {
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (JogStops(channel) == stopsAtStart)
            {
                CncAxisStatus axis = ReadAxis(channel, axisIndex);
                if (axis != null && axis.JogActive)
                    return;
                if (axis != null && axis.AlarmActive)
                    throw new InvalidOperationException("the PLC refused the jog of " + axis.Name + " with an alarm (see Setting > Log); it needs the machine's RESET");
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("the PLC did not start the jog of " + AxisName(axisIndex)
                        + ": the axis's module must be in MANUAL, the channel ready, and no other axis of the channel moving");
                Thread.Sleep(20);
            }
        }

        /// <summary>True (and logged) when a stop was asked for since the start began: the key is not set.</summary>
        private bool Released(int channel, int stopsAtStart)
        {
            if (JogStops(channel) == stopsAtStart)
                return false;

            Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Jog key not set: the jog was released before it started.", string.Empty);
            return true;
        }

        public Task JogStopAsync(int channel)
        {
            CountJogStop(channel);
            return Task.Run(() =>
            {
                lock (JogLock(channel))
                {
                    StopJog(channel);
                }
            });
        }

        /// <summary>Counted at once, before the stop runs: a start still on its way will not set its key.</summary>
        private void CountJogStop(int channel)
        {
            lock (_jogLocks)
            {
                int count;
                _jogStops.TryGetValue(channel, out count);
                _jogStops[channel] = count + 1;
            }
        }

        /// <summary>
        /// Both jog bits of the channel's jogging axis FALSE: the PLC stops it. Nothing to do when no
        /// jog was started. Under the channel's jog lock. The axis is forgotten only once both are written.
        /// </summary>
        private void StopJog(int channel)
        {
            int axis;
            if (!_jogAxes.TryGetValue(channel, out axis))
                return;

            var errors = new List<string>();
            ReleaseJogBits(channel, axis, errors);
            if (errors.Count > 0)
            {
                string message = "The jog of CNC channel " + channel + " could not be released: " + string.Join("; ", errors);
                Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, message, string.Empty);
                throw new InvalidOperationException(message);
            }

            int removed;
            _jogAxes.TryRemove(channel, out removed);
        }

        /// <summary>Each bit on its own: a failed write must not skip the other.</summary>
        private void ReleaseJogBits(int channel, int axis, List<string> errors)
        {
            Try(errors, () => _plc.WriteSymbol(AxisCommand(channel, axis, _cnc.AxisBlock.JogForward, "JogForward"), false));
            Try(errors, () => _plc.WriteSymbol(AxisCommand(channel, axis, _cnc.AxisBlock.JogBackward, "JogBackward"), false));
        }

        /// <summary>
        /// The PLC is there (again): every axis's jog bits FALSE. A HMI that was lost during a jog
        /// left one TRUE, and that axis would move by itself at the next MANUAL.
        /// </summary>
        private void OnLiveChanged(object sender, EventArgs e)
        {
            if (!_subscriptions.IsLive || AxisControlUnavailableReason.Length > 0)
                return;

            // This may be the ADS thread: the writes go to a worker.
            Task.Run(() =>
            {
                foreach (int channel in Channels)
                {
                    CountJogStop(channel);
                    var errors = new List<string>();
                    lock (JogLock(channel))
                    {
                        for (int axis = 1; axis <= ST_PLC_To_UI.AxisCount; axis++)
                            ReleaseJogBits(channel, axis, errors);

                        int removed;
                        if (errors.Count == 0)
                            _jogAxes.TryRemove(channel, out removed);
                    }

                    if (errors.Count > 0)
                    {
                        Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel,
                            "The jog bits of the CNC axes could not be cleared after connecting: " + errors[0], string.Join(Environment.NewLine, errors));
                    }
                }
            });
        }

        private static void Try(List<string> errors, Action write)
        {
            try
            {
                write();
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
        }

        // ==================================================================
        // M-codes, VE variables
        // ==================================================================

        public Task AcknowledgeMCodeAsync(int channel, int mcode)
        {
            if (mcode < MCodeFirst || mcode > MCodeLast)
                throw new ArgumentOutOfRangeException(nameof(mcode), "M" + mcode + " is not M" + MCodeFirst + " to M" + MCodeLast + ".");

            return Write("M" + mcode + " acknowledge", () =>
                Pulse(Path(channel, _cnc.Members.MCodeAck, "Cnc.Members.MCodeAck", 0, mcode)));
        }

        public Task WriteVeVariableAsync(int channel, int index, double value)
        {
            if (index < VeFirst || index > VeLast)
                throw new ArgumentOutOfRangeException(nameof(index), "VE variable " + index + " is not " + VeFirst + " to " + VeLast + ".");

            return Write("VE variable " + index, () =>
                _plc.WriteSymbol(Path(channel, _cnc.Members.VeVariable, "Cnc.Members.VeVariable", 0, index), value));
        }

        // ==================================================================
        // The 5 axis calibration's single-axis move (stAbsCmd), and the reference
        // ==================================================================

        public Task<CncCommandStatus> MoveAxisAsync(int channel, int axisIndex, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken))
        {
            if (move == null)
                throw new ArgumentNullException(nameof(move));

            return Task.Run(() =>
            {
                RequireLive();
                if (axisIndex < 1 || axisIndex > ST_PLC_To_UI.AxisCount)
                    throw new ArgumentOutOfRangeException(nameof(axisIndex), "Axis number " + axisIndex + " is not 1 to " + ST_PLC_To_UI.AxisCount + ".");

                CncAxisCommandSymbols c = _cnc.AxisCommand;
                string block = Path(channel, _cnc.Members.AxisAbsCommand, "Cnc.Members.AxisAbsCommand", axisIndex);
                string execute = Member(block, c.Execute, "Cnc.AxisCommand.Execute");

                using (FollowStatus(channel))
                {
                    WaitForStatus(channel, TimeSpan.FromSeconds(3), token);

                    // Execute low first, and the answer of the last command gone, so its Done is not taken for this one.
                    _plc.WriteSymbol(execute, false);
                    WaitCommand(channel, axisIndex, s => !s.Done && !s.Aborted && !s.Error, TimeSpan.FromSeconds(1), token);

                    _plc.WriteSymbol(Member(block, c.Position, "Cnc.AxisCommand.Position"), move.Position);
                    _plc.WriteSymbol(Member(block, c.Velocity, "Cnc.AxisCommand.Velocity"), move.Velocity);
                    _plc.WriteSymbol(Member(block, c.Acceleration, "Cnc.AxisCommand.Acceleration"), move.Acceleration);
                    _plc.WriteSymbol(Member(block, c.Deceleration, "Cnc.AxisCommand.Deceleration"), move.Deceleration);
                    _plc.WriteSymbol(Member(block, c.Jerk, "Cnc.AxisCommand.Jerk"), move.Jerk);
                    _plc.WriteSymbol(execute, true);

                    try
                    {
                        CncCommandStatus result = WaitCommand(channel, axisIndex, s => s.Done || s.Aborted || s.Error, timeout, token);
                        if (result == null)
                            throw new TimeoutException("axis " + axisIndex + " of CNC channel " + channel + " did not finish the move in " + timeout.TotalSeconds + " s");
                        return result;
                    }
                    finally
                    {
                        try
                        {
                            _plc.WriteSymbol(execute, false);
                        }
                        catch (Exception ex)
                        {
                            Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Execute could not be cleared: " + ex.Message, ex.ToString());
                        }
                    }
                }
            }, token);
        }

        /// <summary>Waits until the axis's command status passes <paramref name="until"/>; null on timeout.</summary>
        private CncCommandStatus WaitCommand(int channel, int axisIndex, Func<CncCommandStatus, bool> until, TimeSpan timeout, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                CncChannelStatus status = ReadStatus(channel);
                if (status != null && axisIndex <= status.Axes.Count)
                {
                    CncCommandStatus command = status.Axes[axisIndex - 1].Absolute;
                    if (until(command))
                        return command;
                }

                if (DateTime.UtcNow > deadline)
                    return null;
                Thread.Sleep(20);
            }
        }

        public Task SetReferenceAsync(int channel, int axisIndex, bool set)
        {
            return Write(set ? "Set reference" : "Clear reference", () =>
            {
                string member = set ? _cnc.Members.AxisSetReference : _cnc.Members.AxisClearReference;
                Pulse(Path(channel, member, set ? "Cnc.Members.AxisSetReference" : "Cnc.Members.AxisClearReference", axisIndex));
            });
        }

        // ==================================================================
        // Single-axis move through the axis's own block (the CNC tab's moves)
        // ==================================================================

        /// <summary>FB_CncSD's own window around the target, mm / deg.</summary>
        private const double MoveTolerance = 0.05;

        /// <summary>FB_CncSD's tMoveTimeout, seconds: a longer move ends in alarm E219, which needs the machine's RESET.</summary>
        private const double PlcMoveTimeoutSeconds = 20d;

        /// <summary>Refuses a move the PLC would stop half way with an alarm.</summary>
        private void RefuseTooLongMove(int channel, double distance, double velocity)
        {
            string feedOverride = Path(channel, _cnc.Members.FeedOverride, "Cnc.Members.FeedOverride");
            double percent = System.Convert.ToDouble(_plc.ReadSymbol(feedOverride), CultureInfo.InvariantCulture);
            double seconds = distance / (velocity * Math.Min(100d, percent) / 100d);
            if (seconds > PlcMoveTimeoutSeconds)
            {
                throw new InvalidOperationException("at this feed and " + Text(percent) + " % override the move takes about " + Math.Ceiling(seconds)
                    + " s, and the PLC ends a move after " + PlcMoveTimeoutSeconds + " s with an alarm: use a higher feed or a shorter move");
            }
        }

        public Task<double> MoveAxisToAsync(int channel, int axisIndex, bool relative, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken))
        {
            if (move == null)
                throw new ArgumentNullException(nameof(move));
            foreach (double value in new[] { move.Position, move.Velocity, move.Acceleration, move.Deceleration })
            {
                if (double.IsNaN(value) || double.IsInfinity(value))
                    throw new ArgumentOutOfRangeException(nameof(move), "A value of the move is not a number.");
            }
            if (!(move.Velocity > 0d))
                throw new ArgumentOutOfRangeException(nameof(move), "The velocity must be above 0.");

            return Task.Run(() =>
            {
                string what = AxisName(axisIndex) + (relative ? " by " : " to ") + Text(move.Position);
                try
                {
                    RequireLive();
                    CncAxisBlockSymbols b = _cnc.AxisBlock;
                    string execute = AxisCommand(channel, axisIndex, b.MoveExecute, "MoveExecute");
                    string position = AxisCommand(channel, axisIndex, b.MovePosition, "MovePosition");
                    string velocity = AxisCommand(channel, axisIndex, b.MoveVelocity, "MoveVelocity");
                    string acceleration = AxisCommand(channel, axisIndex, b.MoveAcceleration, "MoveAcceleration");
                    string deceleration = AxisCommand(channel, axisIndex, b.MoveDeceleration, "MoveDeceleration");
                    string stop = AxisCommand(channel, axisIndex, b.Stop, "Stop");

                    using (FollowStatus(channel))
                    {
                        CncAxisStatus axis = WaitForAxis(channel, axisIndex, TimeSpan.FromSeconds(3), token);
                        CncChannelStatus status = WaitForStatus(channel, TimeSpan.FromSeconds(3), token);
                        string refusal = MoveRefusal(channel, status, axis);
                        if (refusal != null)
                            throw new InvalidOperationException(refusal);

                        // Before the mode is changed, so that a refused move changes nothing.
                        RefuseTooLongMove(channel, Math.Abs(relative ? move.Position : move.Position - axis.ActualPositionAcs), move.Velocity);

                        // The channel in Auto, as the PLC's own homing does before it moves an axis:
                        // after a jog it is still in manual mode.
                        SelectMode(channel, CncMode.Auto, TimeSpan.FromSeconds(5), token);

                        // Fixed once, from where the axis stands now.
                        axis = WaitForAxis(channel, axisIndex, TimeSpan.FromSeconds(3), token);
                        double target = relative ? axis.ActualPositionAcs + move.Position : move.Position;

                        _plc.WriteSymbol(position, target);
                        _plc.WriteSymbol(velocity, move.Velocity);
                        _plc.WriteSymbol(acceleration, move.Acceleration);
                        _plc.WriteSymbol(deceleration, move.Deceleration);
                        token.ThrowIfCancellationRequested();

                        Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move " + what + " at " + Text(move.Velocity) + " mm/s.", string.Empty);
                        try
                        {
                            _plc.WriteSymbol(execute, true);
                            WaitAtTarget(channel, axisIndex, target, timeout, token);
                        }
                        catch (Exception)
                        {
                            // Whatever ended the wait, the axis must not go on without anyone watching.
                            try
                            {
                                _plc.WriteSymbol(stop, true);
                            }
                            catch (Exception ex)
                            {
                                Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "The stop of " + AxisName(axisIndex) + " could not be sent: " + ex.Message, ex.ToString());
                            }

                            throw;
                        }

                        Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move done: " + AxisName(axisIndex) + " at " + Text(target) + ".", string.Empty);
                        return target;
                    }
                }
                catch (OperationCanceledException)
                {
                    Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move stopped: " + what + ".", string.Empty);
                    throw;
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Move " + what + " failed: " + ex.Message, ex.ToString());
                    throw;
                }
            }, token);
        }

        /// <summary>Why the axis cannot be moved now, or null: what the PLC would answer with an alarm, and a busy channel.</summary>
        private string MoveRefusal(int channel, CncChannelStatus status, CncAxisStatus axis)
        {
            string refusal = AxisRefusal(channel, status, axis);
            if (refusal != null)
                return refusal;
            if (status.CycleRunning)
                return "CNC channel " + channel + " is running";
            if (status.Resetting)
                return "CNC channel " + channel + " is resetting";
            if (!axis.Referenced)
                return axis.Name + " has no reference: home it first";
            if (axis.Moving)
                return axis.Name + " is moving";

            string feedOverride = Path(channel, _cnc.Members.FeedOverride, "Cnc.Members.FeedOverride");
            return System.Convert.ToInt32(_plc.ReadSymbol(feedOverride), CultureInfo.InvariantCulture) <= 0
                ? "the feed override of CNC channel " + channel + " is 0 %: set it above 0 first"
                : null;
        }

        /// <summary>
        /// Waits until the axis stands at its target. The block has no "done" for the HMI: the
        /// axis's position, whether it moves, and the block's alarm say how the move went.
        /// </summary>
        private void WaitAtTarget(int channel, int axisIndex, double target, TimeSpan timeout, CancellationToken token)
        {
            DateTime started = DateTime.UtcNow;
            DateTime lastMoving = started;
            bool moved = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!_subscriptions.IsLive)
                    throw new InvalidOperationException("the PLC is not reachable any more (" + _subscriptions.NotLiveReason + ")");

                DateTime now = DateTime.UtcNow;
                CncAxisStatus axis = ReadAxis(channel, axisIndex);
                if (axis != null)
                {
                    if (axis.AlarmActive)
                        throw new InvalidOperationException("the PLC ended the move of " + axis.Name + " with an alarm (see Setting > Log); it needs the machine's RESET");

                    if (axis.Moving)
                    {
                        moved = true;
                        lastMoving = now;
                    }

                    // Half a second at rest: longer than the PLC takes to start, and to push a last position.
                    TimeSpan atRest = now - lastMoving;
                    if (atRest > TimeSpan.FromSeconds(0.5) && Math.Abs(axis.ActualPositionAcs - target) <= MoveTolerance)
                        return;
                    if (atRest > TimeSpan.FromSeconds(5))
                        throw new InvalidOperationException(moved
                            ? axis.Name + " stopped at " + Text(axis.ActualPositionAcs) + " instead of " + Text(target)
                            : "the PLC did not start the move of " + axis.Name + ": the axis's module must be in MANUAL");
                }

                if (now - started > timeout)
                    throw new TimeoutException("the move did not finish in " + Math.Round(timeout.TotalSeconds) + " s; the axis was stopped");
                Thread.Sleep(20);
            }
        }

        private static string Text(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // ==================================================================
        // PLC access
        // ==================================================================

        private string StatusSymbol(int channel)
        {
            return Path(channel, _cnc.Members.Status, "Cnc.Members.Status");
        }

        private int PlcChannel(int channel)
        {
            int plc;
            if (!_plcChannels.TryGetValue(channel, out plc))
                throw new InvalidOperationException("CNC channel " + channel + " is not mapped (Cnc.Channels in Data\\" + PlcSymbolMap.FileName + ").");
            return plc;
        }

        private string Path(int channel, string member, string mapEntry, int axis = 0, int index = 0)
        {
            string symbol = _cnc.PathOf(PlcChannel(channel), member, axis, index);
            Require(symbol, mapEntry);
            return symbol;
        }

        private static string Member(string block, string member, string mapEntry)
        {
            Require(PlcSymbolMap.Of(member), mapEntry);
            return block + "." + member.Trim();
        }

        private static void Require(string symbol, string mapEntry)
        {
            if (string.IsNullOrEmpty(symbol))
                throw new InvalidOperationException(mapEntry + " is blank in Data\\" + PlcSymbolMap.FileName + ": the PLC has no variable for it yet.");
        }

        private void RequireLive()
        {
            if (!_plc.IsConnected)
                throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");
        }

        /// <summary>The PLC acts on the rising edge, so the bit is held TRUE for 200 ms.</summary>
        private void Pulse(string symbol)
        {
            _plc.WriteSymbol(symbol, true);
            try
            {
                Thread.Sleep(PulseMs);
            }
            finally
            {
                _plc.WriteSymbol(symbol, false);
            }
        }

        /// <summary>A write on a worker thread whose failure is logged and passed to the caller.</summary>
        private Task Write(string what, Action write)
        {
            return Task.Run(() =>
            {
                try
                {
                    RequireLive();
                    write();
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", "Channel", what + " could not be written to the PLC: " + ex.Message, ex.ToString());
                    throw;
                }
            });
        }
    }
}
