using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nova.Abstractions.Machine.Enums;
using Nova.Abstractions.Machine.Interfaces;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Audio
{
    /// <summary>
    /// The RMS tab (RMS Implementation SOP 2026-06-23; DFM v5.6 pp.46-49): the Level 3 switch
    /// for the recipe download, where RMS and its files are, what is installed, and the
    /// install log. The download itself runs on START; Sync Now runs the same thing.
    /// </summary>
    public partial class RmsTabViewModel : SettingsTabBase, IDisposable
    {
        private readonly IRmsSyncService _rms;
        private readonly IRmsSettingsStore _settings;
        private readonly IRmsLog _installLog;
        private readonly IHiveControl _hive;
        private readonly IMachineOrchestrator _orchestrator;
        private readonly ILogFolderService _folders;
        private readonly IDialogService _dialog;
        private readonly IAppSession _session;
        private readonly IAccessLog _log;
        private bool _loading;

        public RmsTabViewModel(
            IRmsSyncService rms, IRmsSettingsStore settings, IRmsLog installLog, string terminalName,
            IHiveControl hive = null, IMachineOrchestrator orchestrator = null, ILogFolderService folders = null,
            IDialogService dialog = null, IAppSession session = null, IAccessLog log = null)
        {
            _rms = rms;
            _settings = settings;
            _installLog = installLog;
            _hive = hive;
            _orchestrator = orchestrator;
            _folders = folders;
            _dialog = dialog;
            _session = session;
            _log = log;
            TerminalName = string.IsNullOrWhiteSpace(terminalName) ? "not set (App.config TerminalName)" : terminalName.Trim();

            SaveCommand = new RelayCommand(Save, () => IsAvailable && CanEditCritical && IsDirty);
            RevertCommand = new RelayCommand(Load, () => IsDirty);
            SyncCommand = new AsyncRelayCommand(SyncAsync, () => IsAvailable && CanEditCritical && !IsDirty);
            OpenLogCommand = new RelayCommand(OpenLog, () => IsAvailable && _folders != null);

            if (_installLog != null)
                _installLog.Written += OnLogWritten;

            Load();
        }

        public override string Title => "RMS";

        public bool IsAvailable => _rms != null && _settings != null && _installLog != null;

        /// <summary>The SOP puts the switch under Level 3; everyone else can look.</summary>
        public bool IsReadOnly => !CanEditCritical;

        /// <summary>What RMS knows this machine by; the SOP's StationID.</summary>
        public string TerminalName { get; }

        [ObservableProperty]
        private bool _isEnabled;

        [ObservableProperty]
        private string _serverUrl = string.Empty;

        [ObservableProperty]
        private string _localFirmwareVersion = string.Empty;

        [ObservableProperty]
        private string _recipeFolder = string.Empty;

        [ObservableProperty]
        private string _backupFolder = string.Empty;

        [ObservableProperty]
        private bool _runWithoutRms;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevertCommand), nameof(SyncCommand))]
        private bool _isDirty;

        [ObservableProperty]
        private string _installedVersion = "-";

        [ObservableProperty]
        private string _installedHash = "-";

        [ObservableProperty]
        private string _lastSync = "-";

        [ObservableProperty]
        private string _status = string.Empty;

        [ObservableProperty]
        private string _logText = string.Empty;

        public IRelayCommand SaveCommand { get; }
        public IRelayCommand RevertCommand { get; }
        public IAsyncRelayCommand SyncCommand { get; }
        public IRelayCommand OpenLogCommand { get; }

        partial void OnIsEnabledChanged(bool value) => Edited();
        partial void OnServerUrlChanged(string value) => Edited();
        partial void OnLocalFirmwareVersionChanged(string value) => Edited();
        partial void OnRecipeFolderChanged(string value) => Edited();
        partial void OnBackupFolderChanged(string value) => Edited();
        partial void OnRunWithoutRmsChanged(bool value) => Edited();

        public override void OnShown()
        {
            Load();
        }

        public override void OnHidden()
        {
            Load();
        }

        protected override void OnLevelChanged()
        {
            OnPropertyChanged(nameof(IsReadOnly));
            if (!CanEditCritical && IsDirty)
                Load();

            SaveCommand.NotifyCanExecuteChanged();
            SyncCommand.NotifyCanExecuteChanged();
        }

        public void Dispose()
        {
            if (_installLog != null)
                _installLog.Written -= OnLogWritten;
        }

        private void Edited()
        {
            if (!_loading)
                IsDirty = true;
        }

        private void Load()
        {
            if (!IsAvailable)
                return;

            RmsSettings saved = _settings.Current;
            _loading = true;
            try
            {
                IsEnabled = saved.Enabled;
                ServerUrl = saved.ServerUrl;
                LocalFirmwareVersion = saved.LocalFirmwareVersion;
                RecipeFolder = saved.RecipeFolder;
                BackupFolder = saved.BackupFolder;
                RunWithoutRms = saved.RunWithoutRms;
            }
            finally
            {
                _loading = false;
            }

            IsDirty = false;
            ShowInstalled();
            ShowLog();
        }

        private void ShowInstalled()
        {
            RmsLocalState state = _rms.LocalState;
            InstalledVersion = string.IsNullOrWhiteSpace(state.CurrentVersion) ? "-" : state.CurrentVersion;
            InstalledHash = string.IsNullOrWhiteSpace(state.CurrentHash) ? "-" : state.CurrentHash;
            LastSync = state.LastSyncedUtc.HasValue ? state.LastSyncedUtc.Value.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss") : "-";
            Status = !_rms.IsEnabled ? "RMS recipe download is switched off."
                : !string.IsNullOrWhiteSpace(state.LastError) ? state.LastError
                : state.LastSyncedUtc.HasValue ? "The global files are those of the installed version."
                : "Waiting for the next START.";
        }

        private void ShowLog()
        {
            // Newest on top: what just happened needs no scrolling.
            LogText = string.Join(Environment.NewLine, _installLog.Recent.Reverse());
        }

        private void OnLogWritten(object sender, EventArgs e)
        {
            OnUi(ShowLog);
        }

        private void Save()
        {
            var edited = new RmsSettings
            {
                Enabled = IsEnabled,
                ServerUrl = (ServerUrl ?? string.Empty).Trim(),
                LocalFirmwareVersion = (LocalFirmwareVersion ?? string.Empty).Trim(),
                RecipeFolder = (RecipeFolder ?? string.Empty).Trim(),
                BackupFolder = (BackupFolder ?? string.Empty).Trim(),
                RunWithoutRms = RunWithoutRms,
            };

            string error = Check(edited);
            if (error == null)
                _settings.Save(edited, out error);

            if (error != null)
            {
                _dialog?.ShowWarning(error, Title);
                return;
            }

            if (_log != null && _session != null)
            {
                _log.Action(_session.UserName, (int)_session.Level,
                    "saved the RMS settings (recipe download " + (edited.Enabled ? "on" : "off") + ", " + edited.ServerUrl + ")");
            }

            Load();
        }

        private static string Check(RmsSettings settings)
        {
            Uri url;
            bool urlOk = Uri.TryCreate(settings.ServerUrl, UriKind.Absolute, out url) && (url.Scheme == "http" || url.Scheme == "https");
            if (!urlOk && (settings.Enabled || settings.ServerUrl.Length > 0))
                return "The RMS address must be a full address, for example http://10.171.82.141.";

            Version version;
            if (settings.LocalFirmwareVersion.Length > 0 && !Version.TryParse(settings.LocalFirmwareVersion, out version))
                return "The local firmware version must be a number such as 1.0.0, or blank.";

            if (!IsFolder(settings.RecipeFolder) || !IsFolder(settings.BackupFolder))
                return "The recipe and backup folders must be full paths, for example D:\\recipe.";

            return null;
        }

        private static bool IsFolder(string path)
        {
            return path.Length > 0 && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathRooted(path);
        }

        private async Task SyncAsync()
        {
            // Paused counts as running: there may be a unit inside, and its recipe must not change.
            bool running = _orchestrator != null
                && (_orchestrator.IsAutoRunning || _orchestrator.CurrentStatus == MachineStatus.Pause);

            Status = "Synchronizing with RMS...";
            RmsSyncResult result = await _rms.CheckAndSyncAsync(running, _hive != null ? _hive.CurrentDowntimeCode : null);
            ShowInstalled();
            if (!result.Succeeded)
                Status = string.IsNullOrWhiteSpace(result.Warning) ? result.Message : result.Warning;

            if (!string.IsNullOrWhiteSpace(result.Warning))
                _dialog?.ShowWarning(result.Warning, Title);
        }

        private void OpenLog()
        {
            if (!_folders.OpenFolder(_installLog.Folder))
                _dialog?.ShowInfo("There is no RMS log yet: " + _installLog.Folder, Title);
        }
    }
}
