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
    /// (<see cref="ST_PLC_To_UI"/>) while a screen or a move needs it. Every variable name comes
    /// from the symbol map, section Cnc.
    /// </summary>
    /// <remarks>
    /// The PLC takes the mode requests, reset, cycle start / stop, the M-code acknowledges and the
    /// reference commands on a rising edge (FB_WriteCNCData's R_TRIGs), so each is held TRUE for
    /// 200 ms. The one exception is bAutoMode: it stays TRUE until the PLC reports Auto, and the
    /// HMI writes it FALSE whenever both are TRUE, whoever set it (by decision, 2026-12-13). The jog keys
    /// are TRUE while held and FALSE when let go, and FB_WriteCNCData acts on both edges; a
    /// press selects jog mode and waits for Ready first.
    /// </remarks>
    public sealed class TwincatCncChannelService : ICncChannelService
    {
        private const int PulseMs = 200;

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

            foreach (var channel in _cnc.Channels ?? new Dictionary<string, CncChannelSymbols>())
            {
                int number;
                if (channel.Value != null && channel.Value.PlcChannel >= 1 && int.TryParse(channel.Key, out number))
                {
                    _plcChannels[number] = channel.Value.PlcChannel;
                    string status = _cnc.PathOf(channel.Value.PlcChannel, _cnc.Members.Status);
                    if (status.Length > 0)
                        _channelOfStatus[status] = number;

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
            return _subscriptions.Follow(new[] { new KeyValuePair<string, Type>(symbol, typeof(ST_PLC_To_UI)) });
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

        private void OnValueChanged(object sender, string symbol)
        {
            int channel;
            if (symbol != null && _channelOfStatus.TryGetValue(symbol, out channel))
                StatusChanged?.Invoke(this, channel);

            // Request TRUE and Auto reported: the request has been taken, so it goes FALSE again.
            // This is the ADS thread; Write does the PLC call on a worker thread.
            KeyValuePair<string, string> auto;
            if (symbol != null && _autoRequests.TryGetValue(symbol, out auto)
                && _subscriptions.Get<bool>(auto.Key) && _subscriptions.Get<bool>(auto.Value))
            {
                _ = Write("Auto mode request", () => _plc.WriteSymbol(auto.Key, false));
            }
        }

        private CncChannelStatus Convert(int channel, ST_PLC_To_UI raw)
        {
            var mcodes = new Dictionary<int, bool>();
            for (int i = 0; i < ST_PLC_To_UI.MCodeCount; i++)
                mcodes[ST_PLC_To_UI.MCodeFirst + i] = raw.MCodeOn != null && i < raw.MCodeOn.Length && raw.MCodeOn[i];

            var ve = new Dictionary<int, double>();
            for (int i = 0; i < ST_PLC_To_UI.VeCount; i++)
                ve[ST_PLC_To_UI.VeFirst + i] = raw.stVEVar != null && i < raw.stVEVar.Length ? raw.stVEVar[i] : 0d;

            var names = AxisNames.ToDictionary(a => a.Key, a => a.Value);
            var axes = new List<CncAxisStatus>(ST_PLC_To_UI.AxisCount);
            for (int i = 0; i < ST_PLC_To_UI.AxisCount; i++)
            {
                ST_AxisStatusData a = raw.stAxisCmdStatus != null && i < raw.stAxisCmdStatus.Length ? raw.stAxisCmdStatus[i] : default(ST_AxisStatusData);
                string name;
                axes.Add(new CncAxisStatus
                {
                    Index = i + 1,
                    Name = names.TryGetValue(i + 1, out name) ? name : "Axis " + (i + 1),
                    CommandVelocity = a.rCmdVelo,
                    ActualVelocity = a.rActVelo,
                    CommandPositionPcs = a.rCmdPosPCS,
                    ActualPositionPcs = a.rActPosPCS,
                    TargetPositionPcs = a.rTargetPosPCS,
                    DistanceToGoPcs = a.rDisToGoPosPCS,
                    CommandPositionAcs = a.rCmdPosACS,
                    ActualPositionAcs = a.rActPosACS,
                    TargetPositionAcs = a.rTargetPosACS,
                    State = a.nState,
                    HomingDone = a.bHomingDone,
                    FollowingError = a.rPosLag,
                    InPositionWindow = a.bInPosWindow,
                    InPosition = a.bInPos,
                    Moving = a.bMoving,
                    Enabled = a.bEnabled,
                    Error = a.bError,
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
                if (DateTime.UtcNow > deadline)
                {
                    string symbol = StatusSymbol(channel);
                    throw new TimeoutException(_subscriptions.IsMissing(symbol)
                        ? symbol + " could not be subscribed (see the error log: missing in the PLC or a different size than ST_PLC_To_UI)"
                        : "no status from CNC channel " + channel + " (" + (_subscriptions.NotLiveReason ?? "no value yet") + ")");
                }

                Thread.Sleep(20);
            }
        }

        // ==================================================================
        // Axis enable
        // ==================================================================

        public Task<bool> ReadAxesEnabledAsync()
        {
            return Task.Run(() =>
            {
                string symbol = PlcSymbolMap.Of(_cnc.AxisEnable);
                Require(symbol, "Cnc.AxisEnable");
                RequireLive();
                return System.Convert.ToBoolean(_plc.ReadSymbol(symbol));
            });
        }

        public Task SetAxesEnabledAsync(bool enabled)
        {
            return Write("Axis enable", () =>
            {
                string symbol = PlcSymbolMap.Of(_cnc.AxisEnable);
                Require(symbol, "Cnc.AxisEnable");
                _plc.WriteSymbol(symbol, enabled);
            });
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
                            + (status != null && status.CycleRunning ? " (a program is running)" : string.Empty));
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
                RequireLive();
                CncMemberSymbols m = _cnc.Members;
                string plus = Path(channel, m.JogPlus, "Cnc.Members.JogPlus");
                string minus = Path(channel, m.JogMinus, "Cnc.Members.JogMinus");
                string axis = Path(channel, m.JogAxisIndex, "Cnc.Members.JogAxisIndex");
                string type = Path(channel, m.JogType, "Cnc.Members.JogType");
                string speed = Path(channel, m.JogSpeed, "Cnc.Members.JogSpeed");
                string inching = Path(channel, m.JogInchingValue, "Cnc.Members.JogInchingValue");

                if (request.AxisIndex < 1 || request.AxisIndex > ST_PLC_To_UI.AxisCount)
                    throw new ArgumentOutOfRangeException(nameof(request), "Axis number " + request.AxisIndex + " is not 1 to " + ST_PLC_To_UI.AxisCount + ".");

                try
                {
                    // The whole start under the channel's jog lock: a stop never lands between the
                    // mode, the settings and the key. A stop asked for meanwhile waits, and the key
                    // is not set (the count has moved), so the wait is harmless.
                    using (FollowStatus(channel))
                    lock (JogLock(channel))
                    {
                        if (Released(channel, stopsAtStart))
                            return;

                        CncChannelStatus status = WaitForStatus(channel, TimeSpan.FromSeconds(3), CancellationToken.None);
                        if (status.CycleRunning && !status.JogModeActive)
                            throw new InvalidOperationException("a CNC program is running in channel " + channel);
                        if (status.ErrorState)
                            throw new InvalidOperationException("CNC channel " + channel + " is in error: reset it first");

                        // Jog mode first: the PLC takes the keys only in jog mode and Ready.
                        SelectMode(channel, CncMode.Jog, TimeSpan.FromSeconds(3), CancellationToken.None);

                        _plc.WriteSymbol(plus, false);
                        _plc.WriteSymbol(minus, false);
                        _plc.WriteSymbol(axis, (ushort)request.AxisIndex);
                        _plc.WriteSymbol(type, (ushort)request.Type);
                        _plc.WriteSymbol(speed, (ushort)Math.Max(0, Math.Min(ushort.MaxValue, Math.Round(request.SpeedMmPerMin))));
                        _plc.WriteSymbol(inching, request.InchingValue);

                        // FB_WriteCNCData acts on the key's rising edge in a scan where the channel is in jog mode and Ready.
                        WaitReady(channel, CncMode.Jog, TimeSpan.FromSeconds(2), CancellationToken.None);
                        if (Released(channel, stopsAtStart))
                            return;

                        _plc.WriteSymbol(request.Forward ? plus : minus, true);
                    }
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Jog could not be started: " + ex.Message, ex.ToString());
                    throw;
                }
            });
        }

        /// <summary>True (and logged) when a stop was asked for since the start began: the key is not set.</summary>
        private bool Released(int channel, int stopsAtStart)
        {
            if (JogStops(channel) == stopsAtStart)
                return false;

            Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Jog key not set: the jog was released before it started.", string.Empty);
            return true;
        }

        /// <summary>Waits for bReadyState with <paramref name="mode"/> active.</summary>
        private void WaitReady(int channel, CncMode mode, TimeSpan timeout, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                CncChannelStatus status = ReadStatus(channel);
                if (status != null && status.Ready && IsActive(status, mode))
                    return;
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("CNC channel " + channel + " is not ready in " + ModeText(mode) + " mode");
                Thread.Sleep(20);
            }
        }

        public Task JogStopAsync(int channel)
        {
            // Counted at once, before the stop runs: a start still on its way will not set its key.
            lock (_jogLocks)
            {
                int count;
                _jogStops.TryGetValue(channel, out count);
                _jogStops[channel] = count + 1;
            }

            return Task.Run(() =>
            {
                lock (JogLock(channel))
                {
                    StopJog(channel);
                }
            });
        }

        /// <summary>Both keys FALSE: the PLC releases the jog on their falling edge.</summary>
        private void StopJog(int channel)
        {
            RequireLive();
            CncMemberSymbols m = _cnc.Members;
            var errors = new List<string>();

            // Each key on its own: a failed write must not skip the other.
            Try(errors, () => _plc.WriteSymbol(Path(channel, m.JogPlus, "Cnc.Members.JogPlus"), false));
            Try(errors, () => _plc.WriteSymbol(Path(channel, m.JogMinus, "Cnc.Members.JogMinus"), false));

            if (errors.Count > 0)
            {
                string message = "The jog of CNC channel " + channel + " could not be released: " + string.Join("; ", errors);
                Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, message, string.Empty);
                throw new InvalidOperationException(message);
            }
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
        // Single-axis moves and reference
        // ==================================================================

        public Task<CncCommandStatus> MoveAxisAsync(int channel, int axisIndex, bool relative, CncAxisMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken))
        {
            if (move == null)
                throw new ArgumentNullException(nameof(move));

            return Task.Run(() =>
            {
                RequireLive();
                if (axisIndex < 1 || axisIndex > ST_PLC_To_UI.AxisCount)
                    throw new ArgumentOutOfRangeException(nameof(axisIndex), "Axis number " + axisIndex + " is not 1 to " + ST_PLC_To_UI.AxisCount + ".");

                CncAxisCommandSymbols c = _cnc.AxisCommand;
                string block = Path(channel, relative ? _cnc.Members.AxisRelCommand : _cnc.Members.AxisAbsCommand,
                    relative ? "Cnc.Members.AxisRelCommand" : "Cnc.Members.AxisAbsCommand", axisIndex);
                string execute = Member(block, c.Execute, "Cnc.AxisCommand.Execute");

                using (FollowStatus(channel))
                {
                    WaitForStatus(channel, TimeSpan.FromSeconds(3), token);

                    // Execute low first, and the answer of the last command gone, so its Done is not taken for this one.
                    _plc.WriteSymbol(execute, false);
                    WaitCommand(channel, axisIndex, relative, s => !s.Done && !s.Aborted && !s.Error, TimeSpan.FromSeconds(1), token);

                    _plc.WriteSymbol(Member(block, c.Position, "Cnc.AxisCommand.Position"), move.Position);
                    _plc.WriteSymbol(Member(block, c.Velocity, "Cnc.AxisCommand.Velocity"), move.Velocity);
                    _plc.WriteSymbol(Member(block, c.Acceleration, "Cnc.AxisCommand.Acceleration"), move.Acceleration);
                    _plc.WriteSymbol(Member(block, c.Deceleration, "Cnc.AxisCommand.Deceleration"), move.Deceleration);
                    _plc.WriteSymbol(Member(block, c.Jerk, "Cnc.AxisCommand.Jerk"), move.Jerk);
                    _plc.WriteSymbol(execute, true);

                    try
                    {
                        CncCommandStatus result = WaitCommand(channel, axisIndex, relative, s => s.Done || s.Aborted || s.Error, timeout, token);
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
        private CncCommandStatus WaitCommand(int channel, int axisIndex, bool relative, Func<CncCommandStatus, bool> until, TimeSpan timeout, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                CncChannelStatus status = ReadStatus(channel);
                if (status != null && axisIndex <= status.Axes.Count)
                {
                    CncAxisStatus axis = status.Axes[axisIndex - 1];
                    CncCommandStatus command = relative ? axis.Relative : axis.Absolute;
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
        // Move in Auto mode (the CNC tab's Move)
        // ==================================================================

        public string MoveUnavailableReason
        {
            get
            {
                string reason = UnavailableReason;
                if (reason.Length > 0)
                    return reason;
                if (!PlcSymbolMap.Has(_cnc.MoveProgramFile))
                    return "Cnc.MoveProgramFile is blank in Data\\" + PlcSymbolMap.FileName + ": there is no program file to run a Move from.";
                if (!PlcSymbolMap.Has(_cnc.Members.ProgramPath))
                    return "Cnc.Members.ProgramPath is blank in Data\\" + PlcSymbolMap.FileName + ".";
                if (!PlcSymbolMap.Has(_cnc.Members.AutoModeRequest))
                    return "Cnc.Members.AutoModeRequest is blank in Data\\" + PlcSymbolMap.FileName + ".";
                if (!PlcSymbolMap.Has(_cnc.Members.CycleStart) || !PlcSymbolMap.Has(_cnc.Members.CycleStop))
                    return "Cnc.Members.CycleStart / CycleStop is blank in Data\\" + PlcSymbolMap.FileName + ".";
                if (_cnc.GCodeAxis == null || _cnc.GCodeAxis.Count == 0)
                    return "Cnc.GCodeAxis is empty in Data\\" + PlcSymbolMap.FileName + ": no axis has a G-code name.";
                return string.Empty;
            }
        }

        public bool CanMoveInAuto(int axisIndex)
        {
            return GCodeName(axisIndex).Length > 0;
        }

        /// <summary>The axis's name in a G-code block, or empty when it has none.</summary>
        private string GCodeName(int axisIndex)
        {
            string hmiName = AxisNames.Where(a => a.Key == axisIndex).Select(a => a.Value).FirstOrDefault();
            string name;
            return hmiName != null && _cnc.GCodeAxis != null && _cnc.GCodeAxis.TryGetValue(hmiName, out name) && PlcSymbolMap.Has(name)
                ? name.Trim()
                : string.Empty;
        }

        private string MoveBlock(CncAutoMove move)
        {
            var words = new List<string> { "G90", "G01" };
            foreach (KeyValuePair<int, double> target in move.Targets.OrderBy(t => t.Key))
            {
                string name = GCodeName(target.Key);
                if (name.Length == 0)
                {
                    string hmiName = AxisNames.Where(a => a.Key == target.Key).Select(a => a.Value).FirstOrDefault() ?? ("axis " + target.Key);
                    throw new InvalidOperationException(hmiName + " has no G-code name (Cnc.GCodeAxis in Data\\" + PlcSymbolMap.FileName + ").");
                }

                words.Add(_cnc.MoveAxisWord
                    .Replace("{axis}", name)
                    .Replace("{value}", target.Value.ToString("0.#####", CultureInfo.InvariantCulture)));
            }

            words.Add("F" + move.FeedMmPerMin.ToString("0.###", CultureInfo.InvariantCulture));
            return string.Join(" ", words);
        }

        private string MoveFile(int channel)
        {
            string file = Environment.ExpandEnvironmentVariables(_cnc.MoveProgramFile.Trim().Replace("{channel}", PlcChannel(channel).ToString()));
            if (!System.IO.Path.IsPathRooted(file))
                throw new InvalidOperationException("Cnc.MoveProgramFile must be a full path: " + file);
            return file;
        }

        public Task<string> MoveInAutoAsync(int channel, CncAutoMove move, TimeSpan timeout, CancellationToken token = default(CancellationToken))
        {
            if (move == null || move.Targets == null || move.Targets.Count == 0)
                throw new ArgumentException("A move needs at least one axis target.", nameof(move));
            if (!(move.FeedMmPerMin > 0) || double.IsInfinity(move.FeedMmPerMin))
                throw new ArgumentOutOfRangeException(nameof(move), "The feed must be above 0 mm/min.");
            if (move.Targets.Values.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
                throw new ArgumentOutOfRangeException(nameof(move), "A target is not a number.");

            return Task.Run(() =>
            {
                string block = null;
                try
                {
                    RequireLive();
                    string reason = MoveUnavailableReason;
                    if (reason.Length > 0)
                        throw new InvalidOperationException(reason);

                    block = MoveBlock(move);
                    string file = MoveFile(channel);
                    string programPath = Path(channel, _cnc.Members.ProgramPath, "Cnc.Members.ProgramPath");
                    string cycleStart = Path(channel, _cnc.Members.CycleStart, "Cnc.Members.CycleStart");
                    string feedOverride = PlcSymbolMap.Has(_cnc.Members.FeedOverride)
                        ? Path(channel, _cnc.Members.FeedOverride, "Cnc.Members.FeedOverride")
                        : string.Empty;

                    using (FollowStatus(channel))
                    {
                        CncChannelStatus status = WaitForStatus(channel, TimeSpan.FromSeconds(3), token);
                        if (status.CycleRunning)
                            throw new InvalidOperationException("a CNC program is running in channel " + channel);
                        if (status.ErrorState)
                            throw new InvalidOperationException("CNC channel " + channel + " is in error: Clear Error first");

                        // At 0 % the CNC starts the program and nothing moves; the PLC never sets it.
                        if (feedOverride.Length > 0 && System.Convert.ToInt32(_plc.ReadSymbol(feedOverride), CultureInfo.InvariantCulture) <= 0)
                            throw new InvalidOperationException("the feed override of CNC channel " + channel + " is 0 %: set it above 0 first");

                        // The jog keys must be off: the PLC acts on a latched key again when jog mode comes back.
                        _plc.WriteSymbol(Path(channel, _cnc.Members.JogPlus, "Cnc.Members.JogPlus"), false);
                        _plc.WriteSymbol(Path(channel, _cnc.Members.JogMinus, "Cnc.Members.JogMinus"), false);

                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
                        System.IO.File.WriteAllText(file, block + "\r\nM30\r\n", System.Text.Encoding.ASCII);

                        // FB_WriteCNCData copies sProgramPath into the channel every scan; cleared
                        // first so the same name as the last Move is still taken.
                        _plc.WriteSymbol(programPath, string.Empty);
                        Thread.Sleep(100);
                        _plc.WriteSymbol(programPath, file);

                        SelectMode(channel, CncMode.Auto, TimeSpan.FromSeconds(5), token);
                        WaitReady(channel, CncMode.Auto, TimeSpan.FromSeconds(3), token);

                        Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move: " + block + " (" + file + ")", string.Empty);
                        Pulse(cycleStart);
                        WaitMoveDone(channel, move, file, timeout, token);
                    }

                    Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move done: " + block, string.Empty);
                    return block;
                }
                catch (OperationCanceledException)
                {
                    Logger.WriteLog(LogType.RunningLog, "CNC", "Channel" + channel, "Move stopped: " + (block ?? "not started"), string.Empty);
                    throw;
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Move failed: " + ex.Message + (block == null ? string.Empty : " (" + block + ")"), ex.ToString());
                    throw;
                }
            }, token);
        }

        /// <summary>
        /// The program has run: bCycleRunning went TRUE and back FALSE (or, for a move too short
        /// to be seen running, the axes are at their targets), then every axis is within
        /// <see cref="CncAutoMove.Tolerance"/> of its target. Error, timeout or cancel pulse Cycle Stop.
        /// </summary>
        private void WaitMoveDone(int channel, CncAutoMove move, string file, TimeSpan timeout, CancellationToken token)
        {
            DateTime started = DateTime.UtcNow;
            DateTime deadline = started + timeout;
            bool seenRunning = false;
            while (true)
            {
                if (token.IsCancellationRequested)
                {
                    StopMove(channel);
                    token.ThrowIfCancellationRequested();
                }

                CncChannelStatus status = ReadStatus(channel);
                if (status != null)
                {
                    if (status.ErrorState)
                    {
                        StopMove(channel);
                        throw new InvalidOperationException("CNC channel " + channel + " went to error during the Move");
                    }

                    if (status.CycleRunning)
                    {
                        seenRunning = true;
                    }
                    else if (seenRunning)
                    {
                        break;
                    }
                    else if (DateTime.UtcNow - started > TimeSpan.FromSeconds(2))
                    {
                        if (AtTargets(status, move))
                            break;
                        StopMove(channel);
                        throw new InvalidOperationException("the CNC did not start " + file
                            + " (can the CNC read that path? running program: '" + status.RunningProgram + "')");
                    }
                }

                if (DateTime.UtcNow > deadline)
                {
                    StopMove(channel);
                    throw new TimeoutException("the Move did not finish in " + Math.Round(timeout.TotalSeconds) + " s; Cycle Stop sent");
                }

                Thread.Sleep(20);
            }

            // The last position notification can come a moment after the cycle ends.
            DateTime settle = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (true)
            {
                CncChannelStatus status = ReadStatus(channel);
                if (status != null && AtTargets(status, move))
                    return;
                if (DateTime.UtcNow > settle)
                {
                    throw new InvalidOperationException("the program ended but " + string.Join(", ", Missed(status, move))
                        + " is not at its target");
                }

                token.ThrowIfCancellationRequested();
                Thread.Sleep(20);
            }
        }

        private static bool AtTargets(CncChannelStatus status, CncAutoMove move)
        {
            return !Missed(status, move).Any();
        }

        private static IEnumerable<string> Missed(CncChannelStatus status, CncAutoMove move)
        {
            foreach (KeyValuePair<int, double> target in move.Targets)
            {
                CncAxisStatus axis = status != null && target.Key >= 1 && target.Key <= status.Axes.Count ? status.Axes[target.Key - 1] : null;
                if (axis == null)
                    yield return "axis " + target.Key + " (no status)";
                else if (Math.Abs(axis.ActualPositionPcs - target.Value) > Tolerance(move))
                    yield return axis.Name + " (" + axis.ActualPositionPcs.ToString("0.###", CultureInfo.InvariantCulture) + ")";
            }
        }

        private static double Tolerance(CncAutoMove move)
        {
            return move.Tolerance > 0 ? move.Tolerance : 0.05;
        }

        /// <summary>Cycle Stop pulsed; a failure is logged, not thrown, so the reason the move stopped is what the caller sees.</summary>
        private void StopMove(int channel)
        {
            try
            {
                Pulse(Path(channel, _cnc.Members.CycleStop, "Cnc.Members.CycleStop"));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "CNC", "Channel" + channel, "Cycle Stop could not be sent: " + ex.Message, ex.ToString());
            }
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
