using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;
using Nova.Alarm;
using Nova.Wpf.App.Services.Twincat.Mapping;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// One axis of a CNC channel, behind <see cref="IAxis"/> so the Setting page's CNC tab can
    /// jog it and teach from its position. Its status is read from the PLC's CNC channel
    /// interface (ST_ChannelData), its commands go to the axis's own block (FB_CncSD) through
    /// <see cref="ICncChannelService"/>; every variable name comes from the symbol map, section Cnc.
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
        private readonly int _plcChannel;
        private readonly int _axisIndex;
        private readonly string _position;
        private readonly string _enabled;
        private readonly string _homed;
        private readonly string _moving;
        private readonly string _error;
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
            _plcChannel = plcChannel;
            _axisIndex = axisIndex;
            ComponentId = IdOf(hmiChannel, axisName);

            _position = Member(cnc.Members.AxisActualPosition, typeof(float));
            _enabled = Member(cnc.Members.AxisEnabled, typeof(bool));
            _homed = Member(cnc.Members.AxisHomed, typeof(bool));
            _moving = Member(cnc.Members.AxisMoving, typeof(bool));
            _error = Member(cnc.Members.AxisError, typeof(bool));
        }

        /// <summary>The id a channel's axis names as its "Servo" in Data\CncRecipe.json.</summary>
        public static string IdOf(int hmiChannel, string axisName)
        {
            return "CNC" + hmiChannel + "_" + axisName;
        }

        private string Member(string member, Type type)
        {
            string symbol = _cnc.PathOf(_plcChannel, member, _axisIndex);
            if (symbol.Length > 0)
                _watched.Add(new KeyValuePair<string, Type>(symbol, type));

            return symbol;
        }

        private string Channel(string member)
        {
            return _cnc.PathOf(_plcChannel, member);
        }

        public string ComponentId { get; }

        public IReadOnlyList<string> WatchedSymbols => _watched.Select(w => w.Key).ToList();

        public bool IsHomed => _homed.Length > 0 && _subscriptions.Get(_homed, false);

        public bool SupportsPositioning => false;

        public IDisposable FollowStatus()
        {
            return _subscriptions.Follow(_watched);
        }

        public AxisStatusSnapshot ReadStatus()
        {
            float position;
            return new AxisStatusSnapshot
            {
                ComponentId = ComponentId,
                ActualPosition = _position.Length > 0 && _subscriptions.TryGet(_position, out position) ? position : 0d,
                IsEnabled = _enabled.Length > 0 && _subscriptions.Get(_enabled, false),
                IsInError = _error.Length > 0 && _subscriptions.Get(_error, false),
                IsHomed = IsHomed,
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
