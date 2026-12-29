using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Hive;
using Teal.Library.Contracts.Models;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services
{
    /// <summary>
    /// Keeps the nozzle health up to date with MES (S3.3 2.2: "Each hour or first run after
    /// the initialization") and stops the machine when a nozzle has none left.
    /// </summary>
    /// <remarks>
    /// MES is asked (<see cref="PlannedDowntimeProcedures.CheckNozzlesAsync"/>):
    /// <list type="bullet">
    /// <item>a minute after the HMI was started and then every hour, while HIVE is not down and
    /// not off for manual operation - an HMI started while HIVE is Running sees no switch to it,
    /// and by then the PLC has said which gantries are taken out,</item>
    /// <item>for every nozzle at the first switch to Running after the HMI was started,</item>
    /// <item>at every other switch to Running for a nozzle that was changed or did not pass, or
    /// whose last answer is an hour old - this is the check before the first unit.</item>
    /// </list>
    /// A nozzle MES fails, or one with no health left, puts the machine into Nozzle Change
    /// (PD-12) through <see cref="HiveService.ReportFault"/>, which also asks the PLC to finish
    /// the unit and stop feeding. The operator then chooses PD-12 again to do the change. With
    /// no MES configured the check is skipped; an MES that does not answer is asked again at the
    /// next check.
    /// </remarks>
    public sealed class NozzleHealthGuard : IDisposable
    {
        private readonly HiveService _hive;
        private readonly PlannedDowntimeProcedures _procedures;
        private readonly TimeSpan _every;
        private Timer _timer;
        private int _checking;
        private int _firstRunDone;

        /// <param name="every">How often MES is asked; null is the spec's hour.</param>
        public NozzleHealthGuard(HiveService hive, PlannedDowntimeProcedures procedures, TimeSpan? every = null)
        {
            _hive = hive ?? throw new ArgumentNullException(nameof(hive));
            _procedures = procedures ?? throw new ArgumentNullException(nameof(procedures));
            _every = every ?? TimeSpan.FromHours(1);
        }

        public void Start()
        {
            if (_timer != null)
                return;

            _hive.StateChanged += OnStateChanged;
            TimeSpan first = TimeSpan.FromMinutes(1);
            _timer = new Timer(OnTimer, null, first < _every ? first : _every, _every);
        }

        public void Dispose()
        {
            _hive.StateChanged -= OnStateChanged;

            Timer timer = _timer;
            _timer = null;
            if (timer != null)
                timer.Dispose();
        }

        private void OnTimer(object state)
        {
            // Down or in manual nothing is dispensed; the switch to Running catches up.
            if (_hive.CurrentState == HiveStateMachine.Downtime || _hive.IsSuspended)
                return;

            Task.Run(() => CheckAsync(TimeSpan.Zero));
        }

        private void OnStateChanged(object sender, int state)
        {
            if (state != HiveStateMachine.Running)
                return;

            bool first = Interlocked.Exchange(ref _firstRunDone, 1) == 0;

            // Never on the thread that changed the state: MES can take seconds.
            Task.Run(() => CheckAsync(first ? TimeSpan.Zero : _every));
        }

        /// <summary>One check of the nozzles whose last answer is this old; true when production may go on.</summary>
        public async Task<bool> CheckAsync(TimeSpan maximumAge)
        {
            if (Interlocked.Exchange(ref _checking, 1) == 1)
                return true;

            try
            {
                string refused = await _procedures.CheckNozzlesAsync(maximumAge).ConfigureAwait(false);
                if (refused == null)
                    return true;

                HiveError error = PlannedDowntimeReason.All.First(r => r.Code == "PD-12").ToError(refused);
                error.ProcedurePending = true;
                _hive.ReportFault(error);
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Hive", "PD-12", "The nozzle health check failed: " + ex.Message, ex.ToString());
                return true;
            }
            finally
            {
                Interlocked.Exchange(ref _checking, 0);
            }
        }
    }
}
