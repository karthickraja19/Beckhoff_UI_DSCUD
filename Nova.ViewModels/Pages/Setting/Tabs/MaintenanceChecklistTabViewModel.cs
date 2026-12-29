using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>One editable row on the Maintenance Checker tab.</summary>
    public partial class ChecklistItemRow : ObservableObject
    {
        private readonly Action _changed;

        private bool _suppressSync;

        public ChecklistItemRow(ChecklistItemEntry entry, Action changed)
        {
            _changed = changed;
            Id = entry.Id ?? string.Empty;
            Title = entry.Title ?? string.Empty;
            Interval = entry.Interval;
            IsMandatory = entry.IsMandatory;
            IsAutoCollected = entry.IsAutoCollected;
            SourceKey = entry.SourceKey ?? string.Empty;
            LastMaintenanceTime = entry.LastMaintenanceTime;
            PlannedTime = entry.PlannedTime;
            MinValue = entry.MinValue;
            MaxValue = entry.MaxValue;
            _value = entry.Value ?? string.Empty;
            _isCompleted = entry.IsCompleted;
            _notes = entry.Notes ?? string.Empty;
        }

        public string Id { get; }
        public string Title { get; }
        public ChecklistInterval Interval { get; }
        public int IntervalHours => (int)Interval;
        public bool IsMandatory { get; }
        public bool IsAutoCollected { get; }
        public string SourceKey { get; }
        public DateTime? LastMaintenanceTime { get; }
        public DateTime? PlannedTime { get; }
        public double? MinValue { get; }
        public double? MaxValue { get; }

        public bool UsesOkSelection => !IsAutoCollected && !MinValue.HasValue && !MaxValue.HasValue;

        public string ModeText => IsAutoCollected ? "Auto (Fallback)" : UsesOkSelection ? "OK Check" : "Manual";

        public string LastMaintenanceText => LastMaintenanceTime.HasValue
            ? LastMaintenanceTime.Value.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

        public string PlannedTimeText => PlannedTime.HasValue
            ? PlannedTime.Value.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

        public string LowerLimitText => MinValue.HasValue
            ? MinValue.Value.ToString("0.###", CultureInfo.InvariantCulture)
            : string.Empty;

        public string UpperLimitText => MaxValue.HasValue
            ? MaxValue.Value.ToString("0.###", CultureInfo.InvariantCulture)
            : string.Empty;

        public bool IsOkSelected
        {
            get => UsesOkSelection && string.Equals((Value ?? string.Empty).Trim(), "OK", StringComparison.OrdinalIgnoreCase) && IsCompleted;
            set
            {
                if (!UsesOkSelection)
                    return;

                _suppressSync = true;
                try
                {
                    if (value)
                    {
                        Value = "OK";
                        IsCompleted = true;
                    }
                    else
                    {
                        Value = string.Empty;
                        IsCompleted = false;
                    }
                }
                finally
                {
                    _suppressSync = false;
                }

                OnPropertyChanged(nameof(IsOkSelected));
                _changed?.Invoke();
            }
        }

        public string ExpectedRangeText
        {
            get
            {
                if (MinValue.HasValue && MaxValue.HasValue)
                    return MinValue.Value.ToString("0.###", CultureInfo.InvariantCulture) + " .. " + MaxValue.Value.ToString("0.###", CultureInfo.InvariantCulture);
                if (MinValue.HasValue)
                    return ">= " + MinValue.Value.ToString("0.###", CultureInfo.InvariantCulture);
                if (MaxValue.HasValue)
                    return "<= " + MaxValue.Value.ToString("0.###", CultureInfo.InvariantCulture);
                return "-";
            }
        }

        [ObservableProperty]
        private bool _isSelected;

        [ObservableProperty]
        private string _value = string.Empty;

        [ObservableProperty]
        private bool _isCompleted;

        [ObservableProperty]
        private string _notes = string.Empty;

        public ChecklistItemEntry ToEntry()
        {
            return new ChecklistItemEntry
            {
                Id = Id,
                Title = Title,
                Interval = Interval,
                IsMandatory = IsMandatory,
                IsAutoCollected = IsAutoCollected,
                SourceKey = SourceKey,
                LastMaintenanceTime = LastMaintenanceTime,
                PlannedTime = PlannedTime,
                MinValue = MinValue,
                MaxValue = MaxValue,
                Value = (Value ?? string.Empty).Trim(),
                IsCompleted = IsCompleted,
                Notes = (Notes ?? string.Empty).Trim(),
            };
        }

        protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (_suppressSync)
                return;

            if (e.PropertyName == nameof(Value) && !UsesOkSelection)
            {
                bool hasVal = !string.IsNullOrWhiteSpace(Value);
                if (IsCompleted != hasVal)
                {
                    _suppressSync = true;
                    try
                    {
                        IsCompleted = hasVal;
                    }
                    finally
                    {
                        _suppressSync = false;
                    }
                }
            }

            if (e.PropertyName == nameof(Value) || e.PropertyName == nameof(IsCompleted) || e.PropertyName == nameof(Notes) || e.PropertyName == nameof(IsSelected))
            {
                OnPropertyChanged(nameof(IsOkSelected));
                _changed?.Invoke();
            }
        }
    }

    /// <summary>One submission history row shown on the Maintenance Checker tab.</summary>
    public sealed class ChecklistSubmissionRow
    {
        public ChecklistSubmissionRow(ChecklistSubmissionRecord record)
        {
            SubmissionId = record.SubmissionId ?? string.Empty;
            Interval = record.Interval.ToString();
            SubmittedText = record.SubmittedUtc == default(DateTime)
                ? string.Empty
                : record.SubmittedUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
            Status = record.Status.ToString();
            MesAcknowledgementId = string.IsNullOrWhiteSpace(record.MesAcknowledgementId) ? "-" : record.MesAcknowledgementId;
            RetryCount = record.RetryCount;
            LastError = record.LastError ?? string.Empty;
        }

        public string SubmissionId { get; }
        public string Interval { get; }
        public string SubmittedText { get; }
        public string Status { get; }
        public string MesAcknowledgementId { get; }
        public int RetryCount { get; }
        public string LastError { get; }
    }

    /// <summary>
    /// Separate Setting tab for the Maintenance Checker workflow (Activity D):
    /// Daily (24h), Weekly (168h), and Monthly (720h) checklists, hourly 9 AM reminders,
    /// automatic parameter collection with manual fallback, validation, local persistence,
    /// upload status, acknowledgement tracking, and offline retry queue.
    /// </summary>
    public partial class MaintenanceChecklistTabViewModel : SettingsTabBase, IDisposable
    {
        private readonly IMaintenanceChecklistService _service;
        private readonly IMaintenanceChecklistStore _store;
        private readonly IMaintenanceChecklistTransport _transport;
        private readonly IDialogService _dialog;
        private readonly IAppSession _session;
        private readonly IAccessLog _log;
        private readonly IHiveControl _hive;
        private readonly IBadgePrompt _badges;
        private Timer _hourlyTimer;

        public MaintenanceChecklistTabViewModel(
            IMaintenanceChecklistService service,
            IMaintenanceChecklistStore store,
            IDialogService dialog = null,
            IAppSession session = null,
            IAccessLog log = null,
            IMaintenanceChecklistTransport transport = null,
            IHiveControl hive = null,
            IBadgePrompt badges = null)
        {
            _service = service;
            _store = store;
            _transport = transport;
            _dialog = dialog;
            _session = session;
            _log = log;
            _hive = hive;
            _badges = badges;

            DownloadCommand = new AsyncRelayCommand(DownloadAsync, () => CanEdit && IsAvailable && InMaintenanceDowntime && !IsBusy);
            RefreshAutoCommand = new AsyncRelayCommand(RefreshAutoAsync, () => CanEdit && IsAvailable && !IsBusy && !IsRetainedSubmitted && Items.Count > 0);
            LoadDfmSampleCommand = new RelayCommand(LoadDfmSample, () => CanEdit && IsAvailable && !IsBusy && !IsRetainedSubmitted);
            SubmitCommand = new AsyncRelayCommand(SubmitAsync, () => CanSubmit);
            RetryPendingCommand = new AsyncRelayCommand(RetryPendingAsync, () => CanEdit && IsAvailable && InMaintenanceDowntime && !IsBusy && PendingRetryCount > 0);
            DismissReminderCommand = new RelayCommand(DismissReminder, () => IsReminderDue);
            AddDraftItemCommand = new RelayCommand(AddDraftItem, () => CanEdit && IsAvailable && !IsBusy && !IsRetainedSubmitted);
            RemoveSelectedCommand = new RelayCommand(RemoveSelected, () => CanEdit && IsAvailable && !IsBusy && !IsRetainedSubmitted && Items.Any(i => i.IsSelected));

            if (_hive != null)
                _hive.Changed += OnHiveChanged;

            StartHourlyTimer();
            RefreshState();
        }

        public override string Title => "Maint. Checker";

        public bool IsAvailable => _service != null && _store != null;

        public bool IsMesConfigured => _service != null && _service.IsConfigured;

        /// <summary>DFM v5.6 pp.33-34: Download/Upload activate only when HIVE is in PD-01 Maintenance.</summary>
        public bool InMaintenanceDowntime
        {
            get
            {
                if (_hive == null || !_hive.IsAvailable)
                    return true;

                return string.Equals(_hive.CurrentDowntimeCode, "PD-01", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool ShowMesActions => CanEdit && InMaintenanceDowntime;

        [ObservableProperty]
        private bool _isRetainedSubmitted;

        public bool IsItemsEditable => !IsRetainedSubmitted;

        public IReadOnlyList<ChecklistInterval> Intervals { get; } = new[]
        {
            ChecklistInterval.Daily,
            ChecklistInterval.Weekly,
            ChecklistInterval.Monthly,
        };

        public ObservableCollection<ChecklistItemRow> Items { get; } = new ObservableCollection<ChecklistItemRow>();
        public ObservableCollection<ChecklistSubmissionRow> Submissions { get; } = new ObservableCollection<ChecklistSubmissionRow>();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedIntervalSummary))]
        private ChecklistInterval _selectedInterval = ChecklistInterval.Daily;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(RefreshAutoCommand), nameof(SubmitCommand), nameof(RetryPendingCommand), nameof(AddDraftItemCommand), nameof(RemoveSelectedCommand))]
        private bool _isBusy;

        [ObservableProperty]
        private string _validationMessage = string.Empty;

        [ObservableProperty]
        private string _statusMessage = string.Empty;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(DismissReminderCommand))]
        private bool _isReminderDue;

        [ObservableProperty]
        private string _reminderText = string.Empty;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RetryPendingCommand))]
        private int _pendingRetryCount;

        [ObservableProperty]
        private string _dueSummary = string.Empty;

        [ObservableProperty]
        private string _newItemTitle = string.Empty;

        [ObservableProperty]
        private string _newItemSourceKey = string.Empty;

        [ObservableProperty]
        private bool _newItemAutoCollected;

        public string MesTransportNote => !IsAvailable
            ? "Maintenance Checker service is not available on this machine."
            : !InMaintenanceDowntime
                ? "Download Check List and Upload Check List are enabled while HIVE is in Maintenance (PD-01)."
                : IsMesConfigured
                    ? "Connected to Maintenance Checker MES API (PD-01 active)."
                    : "MES checklist transport not configured (checklist endpoint/pCmd and schema required). Completed checklists persist locally for retry.";

        public string SelectedIntervalSummary
        {
            get
            {
                int hours = (int)SelectedInterval;
                bool isDue = _service != null && _service.EvaluateDueIntervals(DateTime.UtcNow).Contains(SelectedInterval);
                return SelectedInterval + " (" + hours + "h) - " + (isDue ? "Due now" : "Completed within interval");
            }
        }

        public bool CanSubmit => CanEdit && IsAvailable && InMaintenanceDowntime && !IsBusy && !IsRetainedSubmitted && Items.Count > 0
            && _service != null
            && !_service.HasActiveSubmission(SelectedInterval, DateTime.UtcNow)
            && _service.Validate(Items.Select(r => r.ToEntry())).IsValid;

        public IAsyncRelayCommand DownloadCommand { get; }
        public IAsyncRelayCommand RefreshAutoCommand { get; }
        public IRelayCommand LoadDfmSampleCommand { get; }
        public IAsyncRelayCommand SubmitCommand { get; }
        public IAsyncRelayCommand RetryPendingCommand { get; }
        public IRelayCommand DismissReminderCommand { get; }
        public IRelayCommand AddDraftItemCommand { get; }
        public IRelayCommand RemoveSelectedCommand { get; }

        public override void OnShown()
        {
            RefreshState();
        }

        protected override void OnLevelChanged()
        {
            OnPropertyChanged(nameof(ShowMesActions));
            RaiseCommands();
        }

        public void Dispose()
        {
            if (_hive != null)
                _hive.Changed -= OnHiveChanged;

            Timer t = _hourlyTimer;
            _hourlyTimer = null;
            if (t != null)
                t.Dispose();
        }

        private void OnHiveChanged(object sender, EventArgs e)
        {
            OnUi(() =>
            {
                OnPropertyChanged(nameof(InMaintenanceDowntime));
                OnPropertyChanged(nameof(ShowMesActions));
                OnPropertyChanged(nameof(MesTransportNote));
                RaiseCommands();
            });
        }

        partial void OnSelectedIntervalChanged(ChecklistInterval value)
        {
            Items.Clear();
            RefreshState();
        }

        public void RefreshState()
        {
            if (!IsAvailable)
                return;

            DateTime nowLocal = DateTime.Now;
            DateTime nowUtc = DateTime.UtcNow;

            IReadOnlyList<ChecklistInterval> due = _service.EvaluateDueIntervals(nowUtc);
            DueSummary = due.Count == 0
                ? "All checklist intervals (Daily 24h, Weekly 168h, Monthly 720h) are up to date."
                : "Due intervals: " + string.Join(", ", due.Select(d => d + " (" + (int)d + "h)"));

            bool remind = _service.ShouldSendHourlyReminder(nowLocal, nowUtc);
            IsReminderDue = remind;
            ReminderText = remind
                ? "Hourly Maintenance Checker reminder (from 09:00): " + DueSummary
                : string.Empty;

            ChecklistScheduleState state = _store.Current;
            List<ChecklistSubmissionRecord> allSubs = state.Submissions ?? new List<ChecklistSubmissionRecord>();
            Submissions.Clear();
            foreach (ChecklistSubmissionRecord rec in allSubs.OrderByDescending(s => s.SubmittedUtc))
                Submissions.Add(new ChecklistSubmissionRow(rec));

            PendingRetryCount = allSubs.Count(s =>
                s.Status == ChecklistSubmissionStatus.PendingUpload || s.Status == ChecklistSubmissionStatus.Failed);

            ChecklistSubmissionRecord retained = FindActiveRetainedSubmission(allSubs, SelectedInterval, nowUtc);
            if (retained != null)
            {
                IsRetainedSubmitted = true;
                if (Items.Count == 0 && retained.Items != null)
                {
                    foreach (ChecklistItemEntry item in retained.Items)
                        Items.Add(new ChecklistItemRow(item, OnItemChanged));
                }
            }
            else
            {
                if (IsRetainedSubmitted)
                {
                    // Interval window expired (24h/168h/720h): clear retained items per DFM p.34.
                    IsRetainedSubmitted = false;
                    Items.Clear();
                }
            }

            OnPropertyChanged(nameof(InMaintenanceDowntime));
            OnPropertyChanged(nameof(ShowMesActions));
            OnPropertyChanged(nameof(IsItemsEditable));
            UpdateValidation();
            OnPropertyChanged(nameof(SelectedIntervalSummary));
            OnPropertyChanged(nameof(MesTransportNote));
            RaiseCommands();
        }

        private static ChecklistSubmissionRecord FindActiveRetainedSubmission(
            IReadOnlyList<ChecklistSubmissionRecord> submissions,
            ChecklistInterval interval,
            DateTime nowUtc)
        {
            int hours = (int)interval;
            return submissions
                .Where(s => s != null
                    && s.Interval == interval
                    && (s.Status == ChecklistSubmissionStatus.PendingUpload
                        || s.Status == ChecklistSubmissionStatus.Uploaded
                        || s.Status == ChecklistSubmissionStatus.Acknowledged))
                .OrderByDescending(s => s.SubmittedUtc)
                .FirstOrDefault(s =>
                {
                    DateTime submitted = s.SubmittedUtc.Kind == DateTimeKind.Utc
                        ? s.SubmittedUtc
                        : s.SubmittedUtc.ToUniversalTime();
                    double elapsed = (nowUtc - submitted).TotalHours;
                    return elapsed >= 0 && elapsed < hours;
                });
        }

        private void UpdateValidation()
        {
            if (_service == null || Items.Count == 0)
            {
                ValidationMessage = "No checklist items loaded. Download from MES once configured, or add items to prepare locally.";
                return;
            }

            if (_service.HasActiveSubmission(SelectedInterval, DateTime.UtcNow))
            {
                ValidationMessage = SelectedInterval + " checklist already has a pending or completed submission for the current interval window.";
                return;
            }

            ChecklistValidationResult result = _service.Validate(Items.Select(r => r.ToEntry()));
            ValidationMessage = result.IsValid ? "All mandatory checklist items and bounds are valid." : result.Error;
        }

        private void OnItemChanged()
        {
            UpdateValidation();
            RaiseCommands();
        }

        private void RaiseCommands()
        {
            OnPropertyChanged(nameof(CanSubmit));
            DownloadCommand.NotifyCanExecuteChanged();
            RefreshAutoCommand.NotifyCanExecuteChanged();
            LoadDfmSampleCommand.NotifyCanExecuteChanged();
            SubmitCommand.NotifyCanExecuteChanged();
            RetryPendingCommand.NotifyCanExecuteChanged();
            DismissReminderCommand.NotifyCanExecuteChanged();
            AddDraftItemCommand.NotifyCanExecuteChanged();
            RemoveSelectedCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// DFM p.34's "Maintenance time of last time" and "Planned time to Maintenance": what MES
        /// gave, otherwise when this check was last completed here and one cycle after that.
        /// </summary>
        private ChecklistItemEntry WithSchedule(ChecklistItemEntry entry)
        {
            if (!entry.LastMaintenanceTime.HasValue)
            {
                ChecklistScheduleState state = _store.Current;
                DateTime? last = entry.Interval == ChecklistInterval.Daily ? state.LastCompletedDailyUtc
                    : entry.Interval == ChecklistInterval.Weekly ? state.LastCompletedWeeklyUtc
                    : state.LastCompletedMonthlyUtc;
                entry.LastMaintenanceTime = last?.ToLocalTime();
            }

            if (!entry.PlannedTime.HasValue && entry.LastMaintenanceTime.HasValue)
                entry.PlannedTime = entry.LastMaintenanceTime.Value.AddHours((int)entry.Interval);

            return entry;
        }

        private void LoadDfmSample()
        {
            if (!CanEdit || !IsAvailable || IsRetainedSubmitted)
                return;

            Items.Clear();
            foreach (ChecklistItemEntry sample in DfmMaintenanceChecklistCatalog.ForInterval(SelectedInterval))
                Items.Add(new ChecklistItemRow(WithSchedule(sample), OnItemChanged));

            StatusMessage = "Loaded DFM v5.6 p.34 sample checklist for " + SelectedInterval + " (" + Items.Count + " items).";
            OnItemChanged();
        }

        private async Task DownloadAsync()
        {
            if (!CanEdit || !IsAvailable)
                return;

            if (_transport == null || !_transport.IsConfigured)
            {
                StatusMessage = "Cannot download checklist: external MES checklist transport/contract (endpoint/pCmd and schema) is not configured.";
                return;
            }

            IsBusy = true;
            try
            {
                IReadOnlyList<ChecklistItemEntry> downloaded = await _transport.DownloadChecklistAsync(SelectedInterval);
                Items.Clear();
                foreach (ChecklistItemEntry entry in downloaded ?? new ChecklistItemEntry[0])
                    Items.Add(new ChecklistItemRow(WithSchedule(entry), OnItemChanged));

                if (Items.Count > 0)
                    await RefreshAutoCoreAsync();

                StatusMessage = "Downloaded " + Items.Count + " checklist item(s) for " + SelectedInterval + ".";
                RefreshState();
            }
            catch (Exception ex)
            {
                StatusMessage = "Checklist download failed: " + ex.Message;
                _dialog?.ShowError(StatusMessage, Title);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RefreshAutoAsync()
        {
            if (!IsAvailable || Items.Count == 0)
                return;

            IsBusy = true;
            try
            {
                await RefreshAutoCoreAsync();
                StatusMessage = "Refreshed automatic checklist values (manual fallback remains editable where read failed).";
                RefreshState();
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RefreshAutoCoreAsync()
        {
            List<ChecklistItemEntry> entries = Items.Select(r => r.ToEntry()).ToList();
            await _service.PopulateAutoValuesAsync(entries);
            for (int i = 0; i < Items.Count && i < entries.Count; i++)
            {
                Items[i].Value = entries[i].Value ?? string.Empty;
                Items[i].IsCompleted = entries[i].IsCompleted;
                Items[i].Notes = entries[i].Notes ?? string.Empty;
            }
        }

        private async Task SubmitAsync()
        {
            if (!CanSubmit)
                return;

            // DFM v5.6 p.35: Upload Check List requires card swipe to capture UID before sending.
            string operatorUid = string.Empty;
            if (_badges != null)
            {
                AccessCheckResult badge = _badges.RequestBadge("PD-01 Maintenance", Nova.Abstractions.Data.AccessLevel.Level2);
                if (badge == null || !badge.Granted)
                {
                    StatusMessage = "Upload cancelled: Level 2/3 badge authentication is required.";
                    return;
                }

                operatorUid = badge.CardUid;
            }

            IsBusy = true;
            try
            {
                List<ChecklistItemEntry> entries = Items.Select(r => r.ToEntry()).ToList();
                ChecklistSubmitResult res = await _service.SubmitChecklistAsync(SelectedInterval, entries, operatorUid);
                StatusMessage = res.Message;

                if (res.Succeeded)
                    Record("submitted " + SelectedInterval + " maintenance checklist (" + entries.Count + " items)");
                else if (res.QueuedForRetry)
                    Record("queued " + SelectedInterval + " maintenance checklist locally (" + res.Message + ")");

                RefreshState();
            }
            catch (Exception ex)
            {
                StatusMessage = "Checklist submission failed: " + ex.Message;
                _dialog?.ShowError(StatusMessage, Title);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RetryPendingAsync()
        {
            if (!IsAvailable)
                return;

            IsBusy = true;
            try
            {
                int sent = await _service.RetryPendingAsync();
                StatusMessage = IsMesConfigured
                    ? "Retried pending checklists: " + sent + " uploaded."
                    : "Retry skipped: MES checklist transport is not configured.";
                RefreshState();
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void DismissReminder()
        {
            if (_store == null)
                return;

            string error;
            if (_store.MarkReminderSent(DateTime.Now, out error))
                RefreshState();
            else
                StatusMessage = error;
        }

        private void AddDraftItem()
        {
            string title = string.IsNullOrWhiteSpace(NewItemTitle) ? "Checklist Item " + (Items.Count + 1) : NewItemTitle.Trim();
            var entry = new ChecklistItemEntry
            {
                Id = (Items.Count + 1).ToString(CultureInfo.InvariantCulture),
                Title = title,
                Interval = SelectedInterval,
                IsMandatory = true,
                IsAutoCollected = NewItemAutoCollected,
                SourceKey = (NewItemSourceKey ?? string.Empty).Trim(),
            };
            Items.Add(new ChecklistItemRow(entry, OnItemChanged));
            NewItemTitle = string.Empty;
            NewItemSourceKey = string.Empty;
            NewItemAutoCollected = false;
            OnItemChanged();
        }

        private void RemoveSelected()
        {
            List<ChecklistItemRow> selected = Items.Where(i => i.IsSelected).ToList();
            foreach (ChecklistItemRow row in selected)
                Items.Remove(row);
            OnItemChanged();
        }

        private void Record(string action)
        {
            if (_log != null && _session != null)
                _log.Action(_session.UserName, (int)_session.Level, action);
        }

        private void StartHourlyTimer()
        {
            DateTime now = DateTime.Now;
            DateTime nextHour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1).AddSeconds(1);
            _hourlyTimer = new Timer(_ => OnUi(RefreshState), null, nextHour - now, TimeSpan.FromHours(1));
        }
    }
}
