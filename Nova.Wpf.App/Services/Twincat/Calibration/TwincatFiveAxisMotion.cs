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
    /// <see cref="IFiveAxisMotion"/> through each axis's own block, FB_CncSD
    /// (<see cref="ICncChannelService.MoveAxisToAsync"/>, the same move as the CNC tab's): a pose is axes
    /// enabled, channel in Auto mode, then X, Y, Z, B and C each moved to its position with the
    /// settings' velocity, acceleration and deceleration. The PLC must report the machine in MANUAL.
    /// </summary>
    /// <remarks>
    /// The block finds the axis that is in the channel now, so a pose moves the swapped axis after an axis
    /// swap. The channel's stAbsCmd (MoveAxisAsync) does not: it always moves the channel's original drive.
    /// The targets, the pose read back and the in-position check are the axes' ACS positions, as the block's are.
    /// FiveAxisSettings.AxisX ... AxisC name the HMI axes (Cnc.AxisIndex). The block takes no jerk (AxisJerk is
    /// not used). A cancelled or failed move stops its axis; Stop also pulses the channel's cycle stop (and reset).
    /// </remarks>
    public sealed class TwincatFiveAxisMotion : IFiveAxisMotion
    {
        private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ModeTimeout = TimeSpan.FromSeconds(3);

        /// <summary>The CNC tab's in-position window, mm / deg.</summary>
        private const double DefaultTolerance = 0.05;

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

        public string UnavailableReason => _channels.IsAvailable ? string.Empty : _channels.UnavailableReason ?? "the CNC channel interface is not available";

        public FiveAxisPose ReadPose(int station, FiveAxisSettings settings)
        {
            int channel = Channel(station);
            using (_channels.FollowStatus(channel))
            {
                CncChannelStatus status = WaitForStatus(channel, settings.AxisX, settings.AxisY, settings.AxisZ, settings.AxisB, settings.AxisC);
                return new FiveAxisPose
                {
                    X = Position(status, settings.AxisX),
                    Y = Position(status, settings.AxisY),
                    Z = Position(status, settings.AxisZ),
                    B = Position(status, settings.AxisB),
                    C = Position(status, settings.AxisC),
                };
            }
        }

        /// <summary>One axis's actual position now (ACS).</summary>
        private double ReadAxis(int channel, string axisName)
        {
            using (_channels.FollowStatus(channel))
            {
                return Position(WaitForStatus(channel, axisName), axisName);
            }
        }

        /// <summary>
        /// One pose = five single-axis absolute moves, one after the other (X, Y, Z, B, C):
        ///   1. axes enabled, 2. channel in Auto mode, 3. each axis: position, velocity, acceleration, deceleration.
        /// To change the order the axes move in, change the order of the five MoveAxis lines.
        /// </summary>
        public async Task MoveAsync(int station, FiveAxisPose target, FiveAxisSettings s, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            if (!IsAvailable)
                throw new InvalidOperationException(UnavailableReason);

            // The CNC tab's rule: the axes are moved only with the machine in MANUAL.
            if (_orchestrator == null || _orchestrator.CurrentStatus != MachineStatus.Manual)
            {
                throw new InvalidOperationException("the machine is " + (_orchestrator == null ? "in an unknown state" : _orchestrator.CurrentStatus.ToString())
                    + ": the 5 axis moves need it in Manual (switch manual mode on in the Calibration section)");
            }

            int channel = Channel(station);
            TimeSpan timeout = TimeSpan.FromMilliseconds(Math.Max(1000, s.MoveTimeoutMs));

            // 1. The five axes on, each on its own (returns at once for one that is on already).
            foreach (string axisName in new[] { s.AxisX, s.AxisY, s.AxisZ, s.AxisB, s.AxisC })
                await _channels.SetAxisEnabledAsync(channel, AxisIndex(axisName), true, token).ConfigureAwait(false);

            // 2. Auto mode (returns at once when the channel is already in it).
            await _channels.SelectModeAsync(channel, CncMode.Auto, ModeTimeout, token).ConfigureAwait(false);

            // 3. The axes, one by one.
            await MoveAxis(channel, s.AxisX, target.X, s, timeout, token).ConfigureAwait(false);
            await MoveAxis(channel, s.AxisY, target.Y, s, timeout, token).ConfigureAwait(false);
            await MoveAxis(channel, s.AxisZ, target.Z, s, timeout, token).ConfigureAwait(false);
            await MoveAxis(channel, s.AxisB, target.B, s, timeout, token).ConfigureAwait(false);
            await MoveAxis(channel, s.AxisC, target.C, s, timeout, token).ConfigureAwait(false);

            Logger.WriteLog(LogType.RunningLog, "CNC", "FiveAxis", "Channel " + channel + ": moved to " + target + ".", string.Empty);
        }

        /// <summary>One axis to its absolute position through its block; throws when the PLC refuses or ends it, or the axis ends off target.</summary>
        private async Task MoveAxis(int channel, string axisName, double position, FiveAxisSettings s, TimeSpan timeout, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            int axis = AxisIndex(axisName);
            var move = new CncAxisMove
            {
                Position = position,
                Velocity = s.AxisVelocity,
                Acceleration = s.AxisAcceleration,
                Deceleration = s.AxisDeceleration,
            };

            await _channels.MoveAxisToAsync(channel, axis, false, move, timeout, token).ConfigureAwait(false);

            // The move ends within the CNC tab's window; the settings may ask for a smaller one.
            double tolerance = s.InPositionTolerance > 0 ? s.InPositionTolerance : DefaultTolerance;
            double actual = ReadAxis(channel, axisName);
            if (Math.Abs(actual - position) > tolerance)
                throw new InvalidOperationException("axis " + axisName + " of CNC channel " + channel + " is at " + actual.ToString("0.###")
                    + " after the move to " + position.ToString("0.###") + " (more than " + tolerance + " off)");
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

        /// <summary>The channel's status, once the PLC has reported the named axes in it.</summary>
        private CncChannelStatus WaitForStatus(int channel, params string[] axisNames)
        {
            DateTime deadline = DateTime.UtcNow + StatusTimeout;
            while (true)
            {
                CncChannelStatus status = _channels.ReadStatus(channel);
                string missing = status == null ? null
                    : axisNames.FirstOrDefault(name => !status.Axes.Any(a => a.Index == AxisIndex(name) && a.HasBlock));
                if (status != null && missing == null)
                    return status;

                if (DateTime.UtcNow > deadline && missing != null)
                    throw new TimeoutException("the PLC reports no axis " + missing + " in CNC channel " + channel
                        + ": it was released for a swap and not called back, or the CNC is not running");
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("no status from CNC channel " + channel + ": the PLC is not reachable, not in Run, or "
                        + "Cnc.Members.Status is not the channel's ST_PLC_To_UI (see the error log)");
                Thread.Sleep(20);
            }
        }

        /// <summary>
        /// The axis's number in its channel (Cnc.AxisIndex). The axis may be named as the HMI names it (X1, B, C ...)
        /// or as the CNC does in G-code (Cnc.GCodeAxis: X, Y, Z, B, C). Settings saved before the rename say A and R.
        /// </summary>
        private int AxisIndex(string axisName)
        {
            string name = Nova.Abstractions.Data.Models.CncChannelRecipe.CurrentName(axisName ?? string.Empty);
            int index;

            if (_cnc.AxisIndex != null && _cnc.AxisIndex.TryGetValue(name, out index) && index >= 1)
                return index;

            if (_cnc.GCodeAxis != null && _cnc.AxisIndex != null)
            {
                foreach (var gcode in _cnc.GCodeAxis)
                {
                    if (string.Equals(gcode.Value, name, StringComparison.OrdinalIgnoreCase)
                        && _cnc.AxisIndex.TryGetValue(gcode.Key, out index) && index >= 1)
                        return index;
                }
            }

            throw new InvalidOperationException("The CNC axis '" + axisName + "' has no number (neither a name in Cnc.AxisIndex nor a G-code name in Cnc.GCodeAxis, Data\\" + PlcSymbolMap.FileName + ").");
        }

        /// <summary>The axis's actual position (ACS), as the Move's targets are.</summary>
        private double Position(CncChannelStatus status, string axisName)
        {
            int index = AxisIndex(axisName);
            if (index > status.Axes.Count)
                throw new InvalidOperationException("The CNC axis '" + axisName + "' (number " + index + ") is not in the channel's status.");
            return status.Axes[index - 1].ActualPositionAcs;
        }
    }
}
