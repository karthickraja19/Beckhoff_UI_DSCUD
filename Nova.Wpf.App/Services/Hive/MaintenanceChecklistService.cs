using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>
    /// Local Maintenance Checker scheduling (hourly reminders starting at 09:00 local time;
    /// Daily 24h, Weekly 168h, Monthly 720h intervals), validation, persistence, and retry.
    /// </summary>
    public sealed class MaintenanceChecklistService : IMaintenanceChecklistService
    {
        public const int ReminderStartHour = 9;

        private readonly IMaintenanceChecklistStore _store;
        private readonly IMaintenanceChecklistTransport _transport;
        private readonly IParameterValueSource _parameterValues;
        private readonly Func<string> _softwareVersionProvider;
        private int _submitting;

        public MaintenanceChecklistService(
            IMaintenanceChecklistStore store,
            IMaintenanceChecklistTransport transport = null,
            IParameterValueSource parameterValues = null,
            Func<string> softwareVersionProvider = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _transport = transport;
            _parameterValues = parameterValues;
            _softwareVersionProvider = softwareVersionProvider;
        }

        public bool IsConfigured => _transport != null && _transport.IsConfigured;

        public async Task PopulateAutoValuesAsync(IEnumerable<ChecklistItemEntry> items, CancellationToken cancellationToken = default)
        {
            List<ChecklistItemEntry> list = (items ?? Enumerable.Empty<ChecklistItemEntry>()).Where(i => i != null).ToList();
            List<ChecklistItemEntry> autoItems = list
                .Where(i => i.IsAutoCollected && !string.IsNullOrWhiteSpace(i.SourceKey))
                .ToList();
            if (autoItems.Count == 0)
                return;

            IReadOnlyDictionary<string, double> readings = null;
            if (_parameterValues != null)
            {
                try
                {
                    List<string> keys = autoItems
                        .Select(i => i.SourceKey.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    readings = await _parameterValues.ReadAsync(keys).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.WriteLog(LogType.Error, "MES", "MaintenanceChecklist", "Automatic value collection failed: " + ex.Message, ex.ToString());
                }
            }

            foreach (ChecklistItemEntry item in autoItems)
            {
                string key = item.SourceKey.Trim();
                double val;
                if (string.Equals(key, "SoftwareVersion", StringComparison.OrdinalIgnoreCase))
                {
                    string version = _softwareVersionProvider != null ? _softwareVersionProvider() : string.Empty;
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        item.Value = version.Trim();
                        item.IsCompleted = true;
                        item.Notes = string.Empty;
                        continue;
                    }
                }

                if (readings != null && readings.TryGetValue(key, out val))
                {
                    item.Value = val.ToString(CultureInfo.InvariantCulture);
                    item.IsCompleted = true;
                    item.Notes = string.Empty;
                }
                else
                {
                    item.Notes = "Automatic machine read unavailable; manual fallback permitted.";
                }
            }
        }

        public IReadOnlyList<ChecklistInterval> EvaluateDueIntervals(DateTime nowUtc)
        {
            ChecklistScheduleState state = _store.Current;
            var due = new List<ChecklistInterval>();

            if (IsDue(state.LastCompletedDailyUtc, nowUtc, (int)ChecklistInterval.Daily))
                due.Add(ChecklistInterval.Daily);
            if (IsDue(state.LastCompletedWeeklyUtc, nowUtc, (int)ChecklistInterval.Weekly))
                due.Add(ChecklistInterval.Weekly);
            if (IsDue(state.LastCompletedMonthlyUtc, nowUtc, (int)ChecklistInterval.Monthly))
                due.Add(ChecklistInterval.Monthly);

            return due;
        }

        public bool ShouldSendHourlyReminder(DateTime nowLocal, DateTime nowUtc)
        {
            if (nowLocal.Hour < ReminderStartHour)
                return false;

            // A check completed here and waiting for MES is not the OSS's to complete any more.
            if (!EvaluateDueIntervals(nowUtc).Any(interval => !HasActiveSubmission(interval, nowUtc)))
                return false;

            ChecklistScheduleState state = _store.Current;
            if (!state.LastReminderHourLocal.HasValue)
                return true;

            DateTime currentHour = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, 0, 0, DateTimeKind.Local);
            DateTime lastHourLocal = state.LastReminderHourLocal.Value.Kind == DateTimeKind.Utc
                ? state.LastReminderHourLocal.Value.ToLocalTime()
                : DateTime.SpecifyKind(state.LastReminderHourLocal.Value, DateTimeKind.Local);
            return lastHourLocal < currentHour;
        }

        public ChecklistValidationResult Validate(IEnumerable<ChecklistItemEntry> items)
        {
            List<ChecklistItemEntry> list = (items ?? Enumerable.Empty<ChecklistItemEntry>()).ToList();
            if (list.Count == 0)
                return new ChecklistValidationResult { IsValid = false, Error = "Checklist contains no items." };

            foreach (ChecklistItemEntry item in list)
            {
                if (item == null)
                    continue;

                if (item.IsMandatory)
                {
                    if (!item.IsCompleted)
                    {
                        return new ChecklistValidationResult
                        {
                            IsValid = false,
                            Error = "Mandatory checklist item '" + item.Title + "' is not completed.",
                        };
                    }

                    if (string.IsNullOrWhiteSpace(item.Value))
                    {
                        return new ChecklistValidationResult
                        {
                            IsValid = false,
                            Error = "Mandatory checklist item '" + item.Title + "' requires a value.",
                        };
                    }
                }

                if ((item.MinValue.HasValue || item.MaxValue.HasValue) && !string.IsNullOrWhiteSpace(item.Value))
                {
                    double numeric;
                    if (!double.TryParse(item.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numeric))
                    {
                        return new ChecklistValidationResult
                        {
                            IsValid = false,
                            Error = "Checklist item '" + item.Title + "' must be numeric.",
                        };
                    }

                    if (item.MinValue.HasValue && numeric < item.MinValue.Value)
                    {
                        return new ChecklistValidationResult
                        {
                            IsValid = false,
                            Error = "Checklist item '" + item.Title + "' is below minimum " + item.MinValue.Value + ".",
                        };
                    }

                    if (item.MaxValue.HasValue && numeric > item.MaxValue.Value)
                    {
                        return new ChecklistValidationResult
                        {
                            IsValid = false,
                            Error = "Checklist item '" + item.Title + "' exceeds maximum " + item.MaxValue.Value + ".",
                        };
                    }
                }
            }

            return new ChecklistValidationResult { IsValid = true };
        }

        public bool HasActiveSubmission(ChecklistInterval interval, DateTime nowUtc)
        {
            DateTime utcNow = ToUtc(nowUtc);
            ChecklistScheduleState state = _store.Current;
            int hours = (int)interval;
            return (state.Submissions ?? Enumerable.Empty<ChecklistSubmissionRecord>()).Any(s =>
                s != null
                && s.Interval == interval
                && (s.Status == ChecklistSubmissionStatus.PendingUpload
                    || s.Status == ChecklistSubmissionStatus.Uploaded
                    || s.Status == ChecklistSubmissionStatus.Acknowledged)
                && ElapsedHours(ToUtc(s.SubmittedUtc), utcNow) < hours);
        }

        public async Task<ChecklistSubmitResult> SubmitChecklistAsync(
            ChecklistInterval interval,
            IEnumerable<ChecklistItemEntry> items,
            string operatorUid = null,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _submitting, 1) != 0)
            {
                return new ChecklistSubmitResult
                {
                    Succeeded = false,
                    Message = "Checklist submission is already in progress.",
                };
            }

            try
            {
                List<ChecklistItemEntry> list = (items ?? Enumerable.Empty<ChecklistItemEntry>()).ToList();
                ChecklistValidationResult validation = Validate(list);
                if (!validation.IsValid)
                {
                    return new ChecklistSubmitResult
                    {
                        Succeeded = false,
                        Message = validation.Error,
                    };
                }

                DateTime nowUtc = DateTime.UtcNow;
                if (HasActiveSubmission(interval, nowUtc))
                {
                    return new ChecklistSubmitResult
                    {
                        Succeeded = false,
                        Message = "Duplicate submission prevented: " + interval + " checklist already has an active/pending submission in this interval window.",
                    };
                }

                var record = new ChecklistSubmissionRecord
                {
                    SubmissionId = interval + "_" + nowUtc.ToString("yyyyMMddHHmmssfff"),
                    Interval = interval,
                    ScheduledForDate = DateTime.Today,
                    SubmittedUtc = nowUtc,
                    Status = ChecklistSubmissionStatus.PendingUpload,
                    OperatorUid = (operatorUid ?? string.Empty).Trim(),
                    Items = list,
                };

                string saveError;
                if (!_store.SaveSubmission(record, out saveError))
                {
                    return new ChecklistSubmitResult
                    {
                        Succeeded = false,
                        Message = saveError,
                        Record = record,
                    };
                }

                if (!IsConfigured)
                {
                    record.LastError = "Maintenance Checker MES transport is not configured (checklist MES endpoint/pCmd and schema are required).";
                    _store.SaveSubmission(record, out _);
                    return new ChecklistSubmitResult
                    {
                        Succeeded = false,
                        Blocked = true,
                        QueuedForRetry = true,
                        Message = record.LastError,
                        Record = record,
                    };
                }

                return await UploadRecordAsync(record, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Exchange(ref _submitting, 0);
            }
        }

        public async Task<int> RetryPendingAsync(CancellationToken cancellationToken = default)
        {
            if (!IsConfigured || Interlocked.Exchange(ref _submitting, 1) != 0)
                return 0;

            try
            {
                int uploadedCount = 0;
                ChecklistScheduleState state = _store.Current;
                foreach (ChecklistSubmissionRecord record in state.Submissions.Where(s =>
                             s.Status == ChecklistSubmissionStatus.PendingUpload || s.Status == ChecklistSubmissionStatus.Failed))
                {
                    ChecklistSubmitResult res = await UploadRecordAsync(record, cancellationToken).ConfigureAwait(false);
                    if (res.Succeeded)
                        uploadedCount++;
                }

                return uploadedCount;
            }
            finally
            {
                Interlocked.Exchange(ref _submitting, 0);
            }
        }

        private async Task<ChecklistSubmitResult> UploadRecordAsync(ChecklistSubmissionRecord record, CancellationToken cancellationToken)
        {
            try
            {
                var answer = await _transport.UploadChecklistAsync(record, cancellationToken).ConfigureAwait(false);
                if (answer.Accepted)
                {
                    record.Status = string.IsNullOrWhiteSpace(answer.AcknowledgementId)
                        ? ChecklistSubmissionStatus.Uploaded
                        : ChecklistSubmissionStatus.Acknowledged;
                    record.MesAcknowledgementId = answer.AcknowledgementId ?? string.Empty;
                    record.LastError = string.Empty;
                    _store.SaveSubmission(record, out _);
                    _store.MarkIntervalCompleted(record.Interval, DateTime.UtcNow, out _);

                    return new ChecklistSubmitResult
                    {
                        Succeeded = true,
                        Message = answer.Message ?? "Checklist uploaded.",
                        Record = record,
                    };
                }

                record.Status = ChecklistSubmissionStatus.Failed;
                record.RetryCount++;
                record.LastError = answer.Message ?? "MES rejected checklist submission.";
                _store.SaveSubmission(record, out _);

                return new ChecklistSubmitResult
                {
                    Succeeded = false,
                    QueuedForRetry = true,
                    Message = record.LastError,
                    Record = record,
                };
            }
            catch (Exception ex)
            {
                record.Status = ChecklistSubmissionStatus.Failed;
                record.RetryCount++;
                record.LastError = ex.Message;
                _store.SaveSubmission(record, out _);
                Logger.WriteLog(LogType.Error, "MES", "MaintenanceChecklist", "Checklist upload failed: " + ex.Message, ex.ToString());

                return new ChecklistSubmitResult
                {
                    Succeeded = false,
                    QueuedForRetry = true,
                    Message = ex.Message,
                    Record = record,
                };
            }
        }

        private static bool IsDue(DateTime? lastCompletedUtc, DateTime nowUtc, int intervalHours)
        {
            if (!lastCompletedUtc.HasValue)
                return true;

            return ElapsedHours(ToUtc(lastCompletedUtc.Value), ToUtc(nowUtc)) >= intervalHours;
        }

        private static DateTime ToUtc(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc)
                return value;
            if (value.Kind == DateTimeKind.Unspecified)
                return DateTime.SpecifyKind(value, DateTimeKind.Utc);
            return value.ToUniversalTime();
        }

        private static double ElapsedHours(DateTime startUtc, DateTime endUtc)
        {
            double hours = (endUtc - startUtc).TotalHours;
            return hours < 0 ? 0 : hours;
        }
    }
}
