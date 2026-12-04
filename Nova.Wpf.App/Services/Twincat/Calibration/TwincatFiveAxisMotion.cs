using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Master.Sequences.FiveAxis;
using Nova.Abstractions.Services;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// <see cref="IFiveAxisMotion"/> over the PLC's CNC channel interface, through
    /// <see cref="ICncChannelService"/> (the same service as the Setting page's CNC tab): a pose is
    /// one G-code block written to the channel's MDI string and started with the channel's cycle
    /// start, so X, Y, Z, A and C move together.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One move: the channel's status is followed (ST_PLC_To_UI, one ADS notification) for the
    /// whole move. The feed override is written (FiveAxisSettings.FeedOverridePercent - the PLC
    /// sends nFeedOverride to the channel every scan and nothing else sets it), MDI mode selected
    /// and waited for, the block written into <c>sMDIProgram</c> and <c>bCycleStart</c> pulsed. It
    /// is finished when the channel has reported running and then not running, and every axis is
    /// within <see cref="FiveAxisSettings.InPositionTolerance"/> of its target (its machine
    /// position, <c>rActPosACS</c>, so the program must not use a work offset). An error state on
    /// the channel ends the move with an error.
    /// </para>
    /// <para>
    /// The block uses the CNC program's own axis names (FiveAxisSettings.GCodeX ... GCodeC). Stop
    /// pulses the channel's cycle stop and reset.
    /// </para>
    /// </remarks>
    public sealed class TwincatFiveAxisMotion : IFiveAxisMotion
    {
        private static readonly TimeSpan ModeTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan InPositionTimeout = TimeSpan.FromSeconds(5);

        private readonly ICncChannelService _channels;
        private readonly CncSymbols _cnc;

        public TwincatFiveAxisMotion(ICncChannelService channels, CncSymbols cnc)
        {
            _channels = channels ?? throw new ArgumentNullException(nameof(channels));
            _cnc = cnc ?? new CncSymbols();
        }

        public bool IsAvailable => UnavailableReason.Length == 0;

        public string UnavailableReason
        {
            get
            {
                if (!_channels.IsAvailable)
                    return _channels.UnavailableReason;

                CncMemberSymbols m = _cnc.Members ?? new CncMemberSymbols();
                var needed = new[]
                {
                    new KeyValuePair<string, string>("MdiModeRequest", m.MdiModeRequest),
                    new KeyValuePair<string, string>("MdiProgram", m.MdiProgram),
                    new KeyValuePair<string, string>("CycleStart", m.CycleStart),
                    new KeyValuePair<string, string>("CycleStop", m.CycleStop),
                    new KeyValuePair<string, string>("Reset", m.Reset),
                    new KeyValuePair<string, string>("FeedOverride", m.FeedOverride),
                };
                foreach (KeyValuePair<string, string> member in needed)
                {
                    if (!PlcSymbolMap.Has(member.Value))
                        return "Cnc.Members." + member.Key + " is blank in Data\\" + PlcSymbolMap.FileName + ": the PLC has no variable for it yet.";
                }
                return string.Empty;
            }
        }

        public FiveAxisPose ReadPose(int station, FiveAxisSettings settings)
        {
            int channel = Channel(station);
            using (_channels.FollowStatus(channel))
            {
                CncChannelStatus status = WaitForStatus(channel, CancellationToken.None);
                return new FiveAxisPose
                {
                    X = Position(status, settings.AxisX),
                    Y = Position(status, settings.AxisY),
                    Z = Position(status, settings.AxisZ),
                    A = Position(status, settings.AxisA),
                    C = Position(status, settings.AxisC),
                };
            }
        }

        public Task MoveAsync(int station, FiveAxisPose target, FiveAxisSettings settings, CancellationToken token)
        {
            if (!IsAvailable)
                return Task.FromException(new InvalidOperationException(UnavailableReason));

            return Task.Run(() => Move(station, target, settings, token), token);
        }

        public Task StopAsync(int station, bool reset)
        {
            return Task.Run(() =>
            {
                try
                {
                    int channel = Channel(station);
                    _channels.CycleStopAsync(channel).GetAwaiter().GetResult();
                    if (reset)
                        _channels.ResetAsync(channel).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", "FiveAxis", "The CNC channel could not be stopped: " + ex.Message, ex.ToString());
                }
            });
        }

        // ==================================================================
        // One move
        // ==================================================================

        private void Move(int station, FiveAxisPose target, FiveAxisSettings s, CancellationToken token)
        {
            int channel = Channel(station);

            using (_channels.FollowStatus(channel))
            {
                CncChannelStatus status = WaitForStatus(channel, token);
                if (status.CycleRunning)
                    throw new InvalidOperationException("a CNC program is already running in channel " + channel);
                if (status.ErrorState)
                    throw new InvalidOperationException("the CNC channel " + channel + " is in error: reset it first");

                // At 0 % the channel takes the block and never moves.
                _channels.SetFeedOverrideAsync(channel, s.FeedOverridePercent).GetAwaiter().GetResult();

                string block = Block(target, s);
                if (s.IsAuto)
                {
                    System.IO.File.WriteAllText(s.AutoProgramFile, block + "\r\nM30\r\n");

                    // Cleared and set again so the CNC loads the new text.
                    _channels.WriteProgramPathAsync(channel, string.Empty).GetAwaiter().GetResult();
                    Thread.Sleep(100);
                    _channels.WriteProgramPathAsync(channel, s.AutoProgramFile).GetAwaiter().GetResult();
                    _channels.SelectModeAsync(channel, CncMode.Auto, ModeTimeout, token).GetAwaiter().GetResult();
                }
                else
                {
                    _channels.SelectModeAsync(channel, CncMode.Mdi, ModeTimeout, token).GetAwaiter().GetResult();
                    _channels.WriteMdiProgramAsync(channel, block).GetAwaiter().GetResult();
                }

                Logger.WriteLog(LogType.Info, "CNC", "FiveAxis", "Channel " + channel + " (" + (s.IsAuto ? "Auto" : "MDI") + ", override "
                    + s.FeedOverridePercent + " %): " + block, string.Empty);

                _channels.CycleStartAsync(channel).GetAwaiter().GetResult();

                // The program is under way when the channel says it is running, and finished when it says it is not.
                DateTime startDeadline = DateTime.UtcNow + StartTimeout;
                bool started = false;
                DateTime moveDeadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Max(1000, s.MoveTimeoutMs));

                while (true)
                {
                    Check(token, station);

                    status = _channels.ReadStatus(channel);
                    if (status == null)
                        throw new InvalidOperationException("the status of CNC channel " + channel + " was lost during the move: the PLC is not live");

                    if (status.ErrorState)
                    {
                        StopNow(channel);
                        throw new InvalidOperationException("the CNC channel " + channel + " went to error during the move to " + target);
                    }

                    if (status.CycleRunning)
                        started = true;
                    else if (started)
                        break;
                    else if (DateTime.UtcNow > startDeadline)
                        break;   // a block that was over before the first look; the position check decides

                    if (DateTime.UtcNow > moveDeadline)
                    {
                        StopNow(channel);
                        throw new TimeoutException("the move to " + target + " took longer than " + s.MoveTimeoutMs + " ms");
                    }

                    Thread.Sleep(10);
                }

                if (s.InPositionTolerance > 0)
                    WaitInPosition(channel, target, s, token, station);
            }
        }

        private void WaitInPosition(int channel, FiveAxisPose target, FiveAxisSettings s, CancellationToken token, int station)
        {
            var axes = new[]
            {
                new KeyValuePair<string, double>(s.AxisX, target.X),
                new KeyValuePair<string, double>(s.AxisY, target.Y),
                new KeyValuePair<string, double>(s.AxisZ, target.Z),
                new KeyValuePair<string, double>(s.AxisA, target.A),
                new KeyValuePair<string, double>(s.AxisC, target.C),
            };

            DateTime deadline = DateTime.UtcNow + InPositionTimeout;
            string worst;
            do
            {
                Check(token, station);

                worst = string.Empty;
                CncChannelStatus status = _channels.ReadStatus(channel);
                if (status == null)
                {
                    worst = "no status from the channel";
                }
                else
                {
                    foreach (KeyValuePair<string, double> axis in axes)
                    {
                        double actual = Position(status, axis.Key);
                        if (Math.Abs(actual - axis.Value) > s.InPositionTolerance)
                        {
                            worst = axis.Key + " is at " + actual.ToString("0.###", CultureInfo.InvariantCulture)
                                + " but should be at " + axis.Value.ToString("0.###", CultureInfo.InvariantCulture);
                            break;
                        }
                    }
                }

                if (worst.Length == 0)
                    return;

                Thread.Sleep(20);
            }
            while (DateTime.UtcNow < deadline);

            throw new InvalidOperationException("the move to " + target + " did not finish: " + worst
                + " (tolerance " + s.InPositionTolerance.ToString(CultureInfo.InvariantCulture) + "). Check the CNC program's axis names and that no work offset is active.");
        }

        /// <summary>G90 G01 X1=.. Y1=.. Z1=.. B1=.. C1=.. F..: the CNC program's own axis names, absolute, one block.</summary>
        internal static string Block(FiveAxisPose pose, FiveAxisSettings s)
        {
            return "G90 G01"
                + " " + s.GCodeX + "=" + Number(pose.X)
                + " " + s.GCodeY + "=" + Number(pose.Y)
                + " " + s.GCodeZ + "=" + Number(pose.Z)
                + " " + s.GCodeA + "=" + Number(pose.A)
                + " " + s.GCodeC + "=" + Number(pose.C)
                + " F" + Number(s.FeedMmPerMin);
        }

        private static string Number(double value)
        {
            return value.ToString("0.#####", CultureInfo.InvariantCulture);
        }

        // ==================================================================
        // Helpers
        // ==================================================================

        /// <summary>The HMI channel of a station (Cnc.Channels is keyed by station).</summary>
        private int Channel(int station)
        {
            if (!_channels.Channels.Contains(station))
                throw new InvalidOperationException("Station " + station + " has no CNC channel (Cnc.Channels in Data\\" + PlcSymbolMap.FileName + ").");
            return station;
        }

        private CncChannelStatus WaitForStatus(int channel, CancellationToken token)
        {
            DateTime deadline = DateTime.UtcNow + StatusTimeout;
            while (true)
            {
                CncChannelStatus status = _channels.ReadStatus(channel);
                if (status != null)
                    return status;

                token.ThrowIfCancellationRequested();
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("no status from CNC channel " + channel + ": the PLC is not reachable, not in Run, or "
                        + "Cnc.Members.Status is not the channel's ST_PLC_To_UI (see the error log)");
                Thread.Sleep(20);
            }
        }

        private double Position(CncChannelStatus status, string axisName)
        {
            int index;
            if (_cnc.AxisIndex == null || !_cnc.AxisIndex.TryGetValue(axisName ?? string.Empty, out index) || index < 1 || index > status.Axes.Count)
                throw new InvalidOperationException("The CNC axis '" + axisName + "' has no number (Cnc.AxisIndex in Data\\" + PlcSymbolMap.FileName + ").");

            return status.Axes[index - 1].ActualPositionAcs;
        }

        private void StopNow(int channel)
        {
            try
            {
                _channels.CycleStopAsync(channel).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "CNC", "FiveAxis", "The CNC cycle stop could not be written: " + ex.Message, ex.ToString());
            }
        }

        private void Check(CancellationToken token, int station)
        {
            if (!token.IsCancellationRequested)
                return;

            StopAsync(station, reset: true).Wait(TimeSpan.FromSeconds(2));
            token.ThrowIfCancellationRequested();
        }
    }
}
