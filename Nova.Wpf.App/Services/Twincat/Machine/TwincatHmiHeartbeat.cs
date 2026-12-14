using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Nova.Alarm;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Tells the PLC the HMI is running: a counter (UDINT, symbol map: Commands.Heartbeat)
    /// written every 500 ms. The PLC takes a counter that has stopped changing as the HMI
    /// being gone.
    /// </summary>
    /// <remarks>
    /// A counter, not a bit held TRUE: an HMI that crashed or lost power cannot write FALSE.
    /// It counts on the UI thread, so a frozen screen stops it too; the write itself is made
    /// on a worker thread, so a PLC that does not answer never holds up the screen.
    /// </remarks>
    public sealed class TwincatHmiHeartbeat
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(10);

        private readonly TwincatPlcConnection _plc;
        private readonly PlcSubscriptions _subscriptions;
        private readonly string _symbol;

        private DispatcherTimer _timer;
        private Task _write = Task.CompletedTask;
        private uint _count;
        private bool _failed;
        private DateTime _nextTryUtc;

        public TwincatHmiHeartbeat(TwincatPlcConnection plc, PlcSubscriptions subscriptions, string symbol)
        {
            _plc = plc ?? throw new ArgumentNullException(nameof(plc));
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));
            _symbol = (symbol ?? string.Empty).Trim();
        }

        /// <summary>Starts beating. Call on the UI thread. Does nothing when the symbol map names no variable.</summary>
        public void Start()
        {
            if (_symbol.Length == 0 || _timer != null)
                return;

            _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = Interval };
            _timer.Tick += (sender, e) => Beat();
            _timer.Start();
        }

        /// <summary>Stops beating; the PLC notices once its own timeout runs out.</summary>
        public void Stop()
        {
            _timer?.Stop();
        }

        private void Beat()
        {
            unchecked { _count++; }

            // Not live: nothing to write to. A write still waiting: do not queue another behind it.
            // After a failed write (the PLC has no such variable yet) wait before trying again.
            if (!_subscriptions.IsLive || !_write.IsCompleted || DateTime.UtcNow < _nextTryUtc)
                return;

            uint count = _count;
            _write = Task.Run(() => Write(count));
        }

        private void Write(uint count)
        {
            try
            {
                _plc.WriteSymbol(_symbol, count);
                _failed = false;
            }
            catch (Exception ex)
            {
                _nextTryUtc = DateTime.UtcNow + RetryAfterFailure;
                if (_failed)
                    return;   // logged once, not twice a second

                _failed = true;
                Logger.WriteLog(LogType.Error, "PLC", "Heartbeat",
                    "The HMI heartbeat could not be written to " + _symbol + ": " + ex.Message, ex.ToString());
            }
        }
    }
}
