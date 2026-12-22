using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Nova.Alarm;
using Teal.Library.Log;

namespace Nova.Hive
{
    /// <summary>
    /// The PLC BOOLs about each sub-sequence (symbol map section Sequences): taken out of
    /// production, and manual workaround active. Pushed by the PLC through the HMI's shared
    /// <see cref="PlcSubscriptions"/>; nothing polls.
    /// </summary>
    public sealed class PlcSequenceFlags : IDisposable
    {
        private readonly PlcSubscriptions _subscriptions;
        private readonly Dictionary<string, Action<bool>> _targets =
            new Dictionary<string, Action<bool>>(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new object();

        /// <summary>Changes are handed on in order, off the ADS thread: the HIVE side writes files.</summary>
        private Task _delivery = Task.FromResult(0);
        private bool _started;

        /// <param name="disabled">Told when a sequence is taken out of production or put back.</param>
        /// <param name="workaround">Told when a sequence's manual workaround starts or ends.</param>
        public PlcSequenceFlags(PlcSubscriptions subscriptions, IEnumerable<HiveSequence> sequences,
            Action<string, bool> disabled, Action<string, bool> workaround)
        {
            _subscriptions = subscriptions ?? throw new ArgumentNullException(nameof(subscriptions));

            foreach (HiveSequence sequence in sequences)
            {
                string id = sequence.Id;
                if (sequence.DisabledSymbol.Length > 0)
                    _targets[sequence.DisabledSymbol] = value => disabled(id, value);
                if (sequence.WorkaroundSymbol.Length > 0)
                    _targets[sequence.WorkaroundSymbol] = value => workaround(id, value);
            }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_started)
                    return;

                _started = true;
            }

            _subscriptions.ValueChanged += OnValueChanged;
            foreach (string symbol in _targets.Keys)
            {
                _subscriptions.Watch(symbol, typeof(bool));
                OnValueChanged(this, symbol);   // already pushed by the time this starts
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (!_started)
                    return;

                _started = false;
            }

            _subscriptions.ValueChanged -= OnValueChanged;
        }

        public void Dispose()
        {
            Stop();
        }

        /// <summary>Runs on the ADS thread: no ADS calls, and nothing slow.</summary>
        private void OnValueChanged(object sender, string symbol)
        {
            Action<bool> target;
            bool value;
            if (symbol == null || !_targets.TryGetValue(symbol, out target) || !_subscriptions.TryGet(symbol, out value))
                return;

            lock (_sync)
            {
                if (_started)
                    _delivery = _delivery.ContinueWith(_ => Deliver(symbol, target, value), TaskScheduler.Default);
            }
        }

        private static void Deliver(string symbol, Action<bool> target, bool value)
        {
            try
            {
                target(value);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "Sequence",
                    "Handling " + symbol + " = " + value + " failed: " + ex.Message, ex.ToString());
            }
        }
    }
}
