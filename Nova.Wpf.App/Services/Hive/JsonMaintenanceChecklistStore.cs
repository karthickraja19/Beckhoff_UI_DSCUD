using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Nova.Abstractions.Services;

namespace Nova.Core.Services
{
    /// <summary>
    /// Atomic JSON persistence for the Maintenance Checker schedule and submission retry queue
    /// in <c>Data\Settings\MaintenanceChecklistState.json</c>.
    /// </summary>
    public sealed class JsonMaintenanceChecklistStore : IMaintenanceChecklistStore
    {
        private const string FileName = "MaintenanceChecklistState.json";

        private readonly string _path;
        private readonly object _gate = new object();
        private ChecklistScheduleState _state;

        public JsonMaintenanceChecklistStore(string dataDirectory)
        {
            _path = Path.Combine(dataDirectory ?? string.Empty, "Settings", FileName);
            _state = Read();
        }

        public ChecklistScheduleState Current
        {
            get
            {
                lock (_gate)
                {
                    return Clone(_state);
                }
            }
        }

        public bool SaveSubmission(ChecklistSubmissionRecord record, out string error)
        {
            error = null;
            if (record == null || string.IsNullOrWhiteSpace(record.SubmissionId))
            {
                error = "Checklist submission requires a valid SubmissionId.";
                return false;
            }

            lock (_gate)
            {
                ChecklistScheduleState next = Clone(_state);
                int index = next.Submissions.FindIndex(s =>
                    string.Equals(s.SubmissionId, record.SubmissionId, StringComparison.OrdinalIgnoreCase));

                ChecklistSubmissionRecord copy = CloneRecord(record);
                if (index >= 0)
                    next.Submissions[index] = copy;
                else
                    next.Submissions.Add(copy);

                if (!Write(next, out error))
                    return false;

                _state = next;
                return true;
            }
        }

        public bool MarkIntervalCompleted(ChecklistInterval interval, DateTime completedUtc, out string error)
        {
            lock (_gate)
            {
                ChecklistScheduleState next = Clone(_state);
                switch (interval)
                {
                    case ChecklistInterval.Daily:
                        next.LastCompletedDailyUtc = completedUtc;
                        break;
                    case ChecklistInterval.Weekly:
                        next.LastCompletedWeeklyUtc = completedUtc;
                        break;
                    case ChecklistInterval.Monthly:
                        next.LastCompletedMonthlyUtc = completedUtc;
                        break;
                }

                if (!Write(next, out error))
                    return false;

                _state = next;
                return true;
            }
        }

        public bool MarkReminderSent(DateTime reminderHourLocal, out string error)
        {
            lock (_gate)
            {
                ChecklistScheduleState next = Clone(_state);
                next.LastReminderHourLocal = new DateTime(
                    reminderHourLocal.Year,
                    reminderHourLocal.Month,
                    reminderHourLocal.Day,
                    reminderHourLocal.Hour,
                    0,
                    0,
                    DateTimeKind.Local);

                if (!Write(next, out error))
                    return false;

                _state = next;
                return true;
            }
        }

        private ChecklistScheduleState Read()
        {
            try
            {
                if (File.Exists(_path))
                {
                    var loaded = JsonConvert.DeserializeObject<ChecklistScheduleState>(File.ReadAllText(_path, Encoding.UTF8));
                    if (loaded != null)
                    {
                        loaded.Submissions = loaded.Submissions ?? new List<ChecklistSubmissionRecord>();
                        return loaded;
                    }
                }
            }
            catch (Exception)
            {
                // Fall back to empty state if corrupt or unreadable.
            }

            return new ChecklistScheduleState();
        }

        private bool Write(ChecklistScheduleState state, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                string temporary = _path + ".tmp";
                File.WriteAllText(temporary, JsonConvert.SerializeObject(state, Formatting.Indented), Encoding.UTF8);
                if (File.Exists(_path))
                    File.Replace(temporary, _path, null);
                else
                    File.Move(temporary, _path);
                return true;
            }
            catch (Exception ex)
            {
                error = "The maintenance checklist state could not be saved: " + ex.Message;
                return false;
            }
        }

        private static ChecklistScheduleState Clone(ChecklistScheduleState source)
        {
            return new ChecklistScheduleState
            {
                LastCompletedDailyUtc = source.LastCompletedDailyUtc,
                LastCompletedWeeklyUtc = source.LastCompletedWeeklyUtc,
                LastCompletedMonthlyUtc = source.LastCompletedMonthlyUtc,
                LastReminderHourLocal = source.LastReminderHourLocal,
                Submissions = (source.Submissions ?? new List<ChecklistSubmissionRecord>()).Select(CloneRecord).ToList(),
            };
        }

        private static ChecklistSubmissionRecord CloneRecord(ChecklistSubmissionRecord source)
        {
            return new ChecklistSubmissionRecord
            {
                SubmissionId = source.SubmissionId ?? string.Empty,
                Interval = source.Interval,
                ScheduledForDate = source.ScheduledForDate,
                SubmittedUtc = source.SubmittedUtc,
                Status = source.Status,
                RetryCount = source.RetryCount,
                LastError = source.LastError ?? string.Empty,
                MesAcknowledgementId = source.MesAcknowledgementId ?? string.Empty,
                OperatorUid = source.OperatorUid ?? string.Empty,
                Items = (source.Items ?? new List<ChecklistItemEntry>()).Select(i => new ChecklistItemEntry
                {
                    Id = i.Id ?? string.Empty,
                    Title = i.Title ?? string.Empty,
                    Interval = i.Interval,
                    IsMandatory = i.IsMandatory,
                    IsAutoCollected = i.IsAutoCollected,
                    SourceKey = i.SourceKey ?? string.Empty,
                    LastMaintenanceTime = i.LastMaintenanceTime,
                    PlannedTime = i.PlannedTime,
                    MinValue = i.MinValue,
                    MaxValue = i.MaxValue,
                    Value = i.Value ?? string.Empty,
                    IsCompleted = i.IsCompleted,
                    Notes = i.Notes ?? string.Empty,
                }).ToList(),
            };
        }
    }
}
