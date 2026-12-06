using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Master.Sequences;
using Master.Sequences.Models;
using Nova.Abstractions.Machine.Enums;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// <see cref="IFiveAxisMotion"/> through the Setting page's CNC tab Move
    /// (<see cref="ICncChannelService.MoveInAutoAsync"/>): a pose is one block to all five axes
    /// (X, Y, Z, A, C together), written to the move program file and run by the station's CNC
    /// channel in Auto mode. Same rules as the CNC tab: the PLC must report the machine in MANUAL,
    /// and the channel refuses while a program runs, it is in error or the feed override is 0.
    /// </summary>
    /// <remarks>
    /// The targets are program coordinates (G90), so the pose read before the run and the
    /// in-position check both use the axes' PCS positions. The G-code names are the map's
    /// Cnc.GCodeAxis; FiveAxisSettings.AxisX ... AxisC name the HMI axes (Cnc.AxisIndex).
    /// Stop pulses the channel's cycle stop (and reset).
    /// </remarks>
    public sealed class TwincatFiveAxisMotion : IFiveAxisMotion
    {
        private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);

        private readonly ICncChannelService _channels;
        private readonly CncSymbols _cnc;
        private readonly IMachineOrchestrator _orchestrator;

        public TwincatFiveAxisMotion(ICncChannelService channels, CncSymbols cnc, IMachineOrchestrator orchestrator)
        {
            _channels = channels ?? throw new ArgumentNullException(nameof(channels));
            _cnc = cnc ?? new CncSymbols();
            _orchestrator = orchestrator;
        }

        public bool IsAvailable => UnavailableReason.Length == 0;

        public string UnavailableReason => _channels.MoveUnavailableReason ?? string.Empty;

        public FiveAxisPose ReadPose(int station, FiveAxisSettings settings)
        {
            int channel = Channel(station);
            using (_channels.FollowStatus(channel))
            {
                CncChannelStatus status = WaitForStatus(channel);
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

        public async Task MoveAsync(int station, FiveAxisPose target, FiveAxisSettings s, CancellationToken token)
        {
            if (!IsAvailable)
                throw new InvalidOperationException(UnavailableReason);

            // The CNC tab's rule: a Move is sent only with the machine in MANUAL.
            if (_orchestrator == null || _orchestrator.CurrentStatus != MachineStatus.Manual)
            {
                throw new InvalidOperationException("the machine is " + (_orchestrator == null ? "in an unknown state" : _orchestrator.CurrentStatus.ToString())
                    + ": the 5 axis moves need it in Manual (switch manual mode on in the Calibration section)");
            }

            int channel = Channel(station);
            var move = new CncAutoMove { FeedMmPerMin = s.FeedMmPerMin };
            if (s.InPositionTolerance > 0)
                move.Tolerance = s.InPositionTolerance;
            move.Targets[AxisIndex(s.AxisX)] = target.X;
            move.Targets[AxisIndex(s.AxisY)] = target.Y;
            move.Targets[AxisIndex(s.AxisZ)] = target.Z;
            move.Targets[AxisIndex(s.AxisA)] = target.A;
            move.Targets[AxisIndex(s.AxisC)] = target.C;

            string block = await _channels.MoveInAutoAsync(channel, move,
                TimeSpan.FromMilliseconds(Math.Max(1000, s.MoveTimeoutMs)), token).ConfigureAwait(false);
            Logger.WriteLog(LogType.RunningLog, "CNC", "FiveAxis", "Channel " + channel + ": " + block, string.Empty);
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
        // Helpers
        // ==================================================================

        /// <summary>The HMI channel of a station (Cnc.Channels is keyed by station).</summary>
        private int Channel(int station)
        {
            if (!_channels.Channels.Contains(station))
                throw new InvalidOperationException("Station " + station + " has no CNC channel (Cnc.Channels in Data\\" + PlcSymbolMap.FileName + ").");
            return station;
        }

        private CncChannelStatus WaitForStatus(int channel)
        {
            DateTime deadline = DateTime.UtcNow + StatusTimeout;
            while (true)
            {
                CncChannelStatus status = _channels.ReadStatus(channel);
                if (status != null)
                    return status;

                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("no status from CNC channel " + channel + ": the PLC is not reachable, not in Run, or "
                        + "Cnc.Members.Status is not the channel's ST_PLC_To_UI (see the error log)");
                Thread.Sleep(20);
            }
        }

        /// <summary>The axis's number in its channel (Cnc.AxisIndex).</summary>
        private int AxisIndex(string axisName)
        {
            int index;
            if (_cnc.AxisIndex == null || !_cnc.AxisIndex.TryGetValue(axisName ?? string.Empty, out index) || index < 1)
                throw new InvalidOperationException("The CNC axis '" + axisName + "' has no number (Cnc.AxisIndex in Data\\" + PlcSymbolMap.FileName + ").");
            return index;
        }

        /// <summary>The axis's actual position in program coordinates, as the Move's targets are.</summary>
        private double Position(CncChannelStatus status, string axisName)
        {
            int index = AxisIndex(axisName);
            if (index > status.Axes.Count)
                throw new InvalidOperationException("The CNC axis '" + axisName + "' (number " + index + ") is not in the channel's status.");
            return status.Axes[index - 1].ActualPositionPcs;
        }
    }
}
