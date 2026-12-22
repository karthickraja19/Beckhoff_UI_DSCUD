using System;
using System.Linq;
using System.Windows.Threading;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>
    /// The Maintenance Checker's pop-up (Audio SW DFM v5.6 p.34): from 9:00 on, once an hour,
    /// on whatever page is open, until the daily / weekly / monthly check has been completed.
    /// </summary>
    public sealed class MaintenanceReminder : IDisposable
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

        private readonly IMaintenanceChecklistService _checks;
        private readonly IMaintenanceChecklistStore _store;
        private readonly IDialogService _dialog;
        private DispatcherTimer _timer;
        private bool _showing;

        public MaintenanceReminder(IMaintenanceChecklistService checks, IMaintenanceChecklistStore store, IDialogService dialog)
        {
            _checks = checks ?? throw new ArgumentNullException(nameof(checks));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _dialog = dialog ?? throw new ArgumentNullException(nameof(dialog));
        }

        /// <summary>Call on the UI thread: the pop-up is shown on it.</summary>
        public void Start()
        {
            if (_timer != null)
                return;

            _timer = new DispatcherTimer { Interval = CheckInterval };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        public void Dispose()
        {
            if (_timer == null)
                return;

            _timer.Stop();
            _timer.Tick -= OnTick;
            _timer = null;
        }

        private void OnTick(object sender, EventArgs e)
        {
            // The timer goes on ticking while the pop-up is open: never a second one over it.
            if (_showing)
                return;

            DateTime now = DateTime.UtcNow;
            if (!_checks.ShouldSendHourlyReminder(now.ToLocalTime(), now))
                return;

            _showing = true;
            try
            {
                // Before it is shown, so an hour counts once however long the pop-up stays open.
                string error;
                if (!_store.MarkReminderSent(now.ToLocalTime(), out error))
                    Logger.WriteLog(LogType.Error, "MES", "MaintenanceChecklist", error, string.Empty);

                string due = string.Join(", ", _checks.EvaluateDueIntervals(now)
                    .Where(interval => !_checks.HasActiveSubmission(interval, now)));
                _dialog.ShowWarning(
                    "Maintenance check not completed: " + due + ". Change HIVE to Maintenance (PD-01) and complete it on Setting > Maint. Checker.",
                    "Maintenance Checker");
            }
            finally
            {
                _showing = false;
            }
        }
    }
}
