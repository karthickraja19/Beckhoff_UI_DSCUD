using System;
using System.Linq;
using System.Windows.Threading;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>
    /// The Maintenance Checker's pop-up (Audio SW DFM v5.6 p.34): from 9:00 on, once an hour,
    /// on whatever page is open, until MES has accepted the daily / weekly / monthly check.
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

                _dialog.ShowWarning(BuildMessage(now), "Maintenance Checker");
            }
            finally
            {
                _showing = false;
            }
        }

        /// <summary>
        /// Names the checks still to be filled in, and those filled in and saved on this PC
        /// that MES does not have yet (these only need Retry, not filling in again).
        /// </summary>
        private string BuildMessage(DateTime nowUtc)
        {
            var due = _checks.EvaluateDueIntervals(nowUtc);
            string notCompleted = string.Join(", ", due.Where(interval => !_checks.HasActiveSubmission(interval, nowUtc)));
            string notSent = string.Join(", ", due.Where(interval => _checks.HasActiveSubmission(interval, nowUtc)));

            string message = string.Empty;
            if (notCompleted.Length > 0)
                message = "Maintenance check not completed: " + notCompleted + ". Change HIVE to Maintenance (PD-01) and complete it on Setting > Maint. Checker.";

            if (notSent.Length > 0)
            {
                if (message.Length > 0)
                    message += Environment.NewLine + Environment.NewLine;

                message += "Maintenance check saved on this PC but not sent to MES: " + notSent + ". Change HIVE to Maintenance (PD-01) and press Retry Pending on Setting > Maint. Checker.";
            }

            return message;
        }
    }
}
