using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.HmiDisplay;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// One axis of a CNC channel, behind <see cref="IAxis"/> so the Setting page's CNC tab can
    /// jog it and teach from its position. Its status and its commands are those of the axis's own
    /// block (FB_CncSD), which follows an axis swap between the channels; the commands go through
    /// <see cref="ICncChannelService"/>. Every variable name comes from the symbol map, section Cnc.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jog: the speed, then the forward or backward bit, TRUE until let go; the PLC selects the
    /// channel's manual mode itself. A lost HMI cannot write FALSE: only the E-stop or the soft
    /// limit stops it.
    /// </para>
    /// <para>
    /// Positioning and homing are not offered here (<see cref="SupportsPositioning"/> is false):
    /// the single-axis moves and the reference commands are on the Setting page's CNC tab.
    /// </para>
    /// </remarks>
    public sealed class TwincatCncAxisAdapter : IAxis, ITwincatStatusSource, ILiveStatus
    {
        private readonly TwincatPlcConnection _plc;
        private readonly PlcSubscriptions _subscriptions;
        private readonly CncSymbols _cnc;
        private readonly ICncChannelService _channels;
        private readonly int _hmiChannel;
        private readonly int _axisIndex;
        private readonly string _display;
        private readonly List<KeyValuePair<string, Type>> _watched = new List<KeyValuePair<string, Type>>();

        public TwincatCncAxisAdapter(
            TwincatPlcConnection plc, PlcSubscriptions subscriptions, CncSymbols cnc, ICncChannelService channels,
            int hmiChannel, int plcChannel, string axisName, int axisIndex)
        {
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            _cnc = cnc ?? throw new ArgumentNullException(nameof(cnc));
            _channels = channels ?? throw new ArgumentNullException(nameof(channels));
            _hmiChannel = hmiChannel;
            _axisIndex = axisIndex;
            ComponentId = IdOf(hmiChannel, axisName);

            _display = cnc.AxisBlockPath(cnc.AxisBlock.Status, plcChannel, axisIndex);
            if (_display.Length > 0)
                _watched.Add(new KeyValuePair<string, Type>(_display, typeof(CNC_SD_HMI_DISPLAY)));

            // "Control loop on" is not in the block. It is reported in the channel the drive belongs to by
            // configuration, at the same place: a swap never changes an axis's place in the channel.
            foreach (int channel in cnc.Channels.Values.Where(c => c != null && c.PlcChannel >= 1).Select(c => c.PlcChannel).Distinct())
            {
                string enabled = cnc.PathOf(channel, cnc.Members.AxisEnabled, axisIndex);
                if (enabled.Length > 0)
                    _watched.Add(new KeyValuePair<string, Type>(enabled, typeof(bool)));
            }
        }

        /// <summary>The id a channel's axis names as its "Servo" in Data\CncRecipe.json.</summary>
        public static string IdOf(int hmiChannel, string axisName)
        {
            return "CNC" + hmiChannel + "_" + axisName;
        }

        /// <summary>The block's status; false while it has not arrived or the axis is in no channel (released).</summary>
        private bool TryReadDisplay(out CNC_SD_HMI_DISPLAY display)
        {
            return _subscriptions.TryGet(_display, out display) && display.bAXIS_EXISTS && display.nHLI_AXIS_IDX >= 0;
        }

        public string ComponentId { get; }

        public IReadOnlyList<string> WatchedSymbols => _watched.Select(w => w.Key).ToList();

        public bool IsHomed
        {
            get
            {
                CNC_SD_HMI_DISPLAY display;
                return TryReadDisplay(out display) && display.bAXIS_REFERENCED;
            }
        }

        public bool SupportsPositioning => false;

        public IDisposable FollowStatus()
        {
            try
            {
                return _subscriptions.Follow(_watched);
            }
            catch (Exception ex)
            {
                // The screens go on without this axis; the log says why.
                _channels.LogScreenFault(ComponentId + " could not be followed", ex);
                throw;
            }
        }

        public AxisStatusSnapshot ReadStatus()
        {
            try
            {
                return ReadDisplay();
            }
            catch (Exception ex)
            {
                _channels.LogScreenFault(ComponentId + " could not be read", ex);
                throw;
            }
        }

        private AxisStatusSnapshot ReadDisplay()
        {
            CNC_SD_HMI_DISPLAY display;
            if (!TryReadDisplay(out display))
                return new AxisStatusSnapshot { ComponentId = ComponentId, HasPosition = false };

            int driveChannel = display.nHLI_AXIS_IDX / ST_PLC_To_UI.AxisCount + 1;
            int place = display.nHLI_AXIS_IDX % ST_PLC_To_UI.AxisCount + 1;
            return new AxisStatusSnapshot
            {
                ComponentId = ComponentId,
                ActualPosition = display.lAXIS_CUR_POS,
                IsEnabled = _subscriptions.Get(_cnc.PathOf(driveChannel, _cnc.Members.AxisEnabled, place), false),
                IsInError = display.bAXIS_ERROR,
                IsHomed = display.bAXIS_REFERENCED,
            };
        }

        /// <summary>This axis only; true once the PLC reports its drive enabled.</summary>
        public Task<bool> EnableAsync()
        {
            return Run("Enable", () => _channels.SetAxisEnabledAsync(_hmiChannel, _axisIndex, true).GetAwaiter().GetResult());
        }

        public Task<bool> DisableAsync()
        {
            return Run("Disable", () => _channels.SetAxisEnabledAsync(_hmiChannel, _axisIndex, false).GetAwaiter().GetResult());
        }

        /// <summary>The channel's reset, then the axis's own.</summary>
        public Task ResetAsync()
        {
            return Run("Reset", () =>
            {
                _channels.ResetAsync(_hmiChannel).GetAwaiter().GetResult();
                _channels.ClearAxisErrorAsync(_hmiChannel, _axisIndex).GetAwaiter().GetResult();
            });
        }

        /// <summary>A full stop: the jog bits off, the axis blocks' moves ended, then Cycle Stop and Reset.</summary>
        public async Task StopAsync()
        {
            await JogStopAsync().ConfigureAwait(false);
            await _channels.StopAxesAsync(_hmiChannel).ConfigureAwait(false);
            await _channels.CycleStopAsync(_hmiChannel).ConfigureAwait(false);
            await _channels.ResetAsync(_hmiChannel).ConfigureAwait(false);
        }

        public Task<bool> MoveAbsAsync(double position, double speed)
        {
            return NotOffered("A positioning move");
        }

        public Task<bool> MoveRelAsync(double distance, double speed)
        {
            return NotOffered("A relative move");
        }

        public Task<bool> HomeAsync(double velocity)
        {
            return NotOffered("Homing a single axis");
        }

        private Task<bool> NotOffered(string what)
        {
            Logger.WriteLog(LogType.Error, "CNC", ComponentId,
                what + " is not offered for a CNC axis here: use Setting > CNC.", string.Empty);
            return Task.FromResult(false);
        }

        /// <param name="speed">mm/s (deg/s for a rotary axis); the PLC takes mm/min.</param>
        public Task JogStartAsync(bool forward, double speed)
        {
            if (_axisIndex < 1)
                return Task.FromException(new InvalidOperationException(ComponentId + " has no axis number (Cnc.AxisIndex in " + PlcSymbolMap.FileName + ")"));

            return _channels.JogStartAsync(_hmiChannel, new CncJogRequest
            {
                AxisIndex = _axisIndex,
                Forward = forward,
                Type = CncJogType.UserSpeed,
                SpeedMmPerMin = Math.Max(1d, speed * 60d),
            });
        }

        /// <summary>Jog bits off: the PLC stops the axis.</summary>
        public Task JogStopAsync()
        {
            // Not swallowed: a jog that could not be released must be said on screen.
            return _channels.JogStopAsync(_hmiChannel);
        }

        /// <summary>A write whose failure is logged and reported as false.</summary>
        private Task<bool> Run(string what, Action write)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (!_plc.IsConnected)
                        throw new InvalidOperationException("the PLC at " + _plc.Address + " is not reachable or not in Run");

                    write();
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "CNC", ComponentId, what + " could not be written to the PLC: " + ex.Message, ex.ToString());
                    return false;
                }
            });
        }
    }

    /// <summary>The CNC axes the symbol map describes: every axis of every mapped channel.</summary>
    public sealed class TwincatCncAxisProvider : ICncAxisProvider
    {
        public TwincatCncAxisProvider(TwincatPlcConnection plc, PlcSubscriptions subscriptions, CncSymbols cnc, ICncChannelService channels, IEnumerable<string> axisNames)
        {
            var axes = new List<IAxis>();
            if (cnc != null && cnc.IsMapped)
            {
                foreach (var channel in cnc.Channels ?? new Dictionary<string, CncChannelSymbols>())
                {
                    int hmiChannel;
                    if (channel.Value == null || channel.Value.PlcChannel < 1 || !int.TryParse(channel.Key, out hmiChannel))
                        continue;

                    foreach (string name in axisNames)
                    {
                        int index;
                        if (cnc.AxisIndex != null && cnc.AxisIndex.TryGetValue(name, out index) && index >= 1 && index <= cnc.AxesPerChannel)
                            axes.Add(new TwincatCncAxisAdapter(plc, subscriptions, cnc, channels, hmiChannel, channel.Value.PlcChannel, name, index));
                    }
                }
            }

            Axes = axes;
        }

        public IReadOnlyList<IAxis> Axes { get; }
    }
}
