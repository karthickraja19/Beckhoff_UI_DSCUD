using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>
    /// Recipe Management System (Audio SW DFM v5.6 pp.46-49, RMS Implementation SOP
    /// 2026-06-23): on START the machine's global files are put back to the golden recipe.
    /// </summary>
    /// <remarks>
    /// The last installed file is kept as <c>recipe-{version}.zip</c> in the recipe folder.
    /// <list type="number">
    /// <item>RMS's active file has another hash: it is downloaded, verified and installed, and
    /// the files it replaces are kept in the backup folder (SOP p.3)</item>
    /// <item>same hash: nothing is downloaded, the local zip is installed again, so a value
    /// changed by hand is reverted (SOP p.4)</item>
    /// <item>RMS's answer is abnormal, the file cannot be downloaded or is damaged, or its
    /// version is above the local firmware version: a warning, and the local zip is installed
    /// again (SOP pp.5-7)</item>
    /// <item>RMS cannot be reached: nothing is done and START is held (SOP p.8), unless
    /// <see cref="RmsSettings.RunWithoutRms"/> lets it run with the local zip (DFM p.49)</item>
    /// </list>
    /// </remarks>
    public sealed class RmsSyncService : IRmsSyncService
    {
        private readonly IRmsSettingsStore _settings;
        private readonly IRmsStateStore _stateStore;
        private readonly RmsPackageApplier _applier;
        private readonly IRmsTransport _transport;
        private readonly IRmsLog _log;
        private readonly Func<bool> _defaultReloadCallback;
        private readonly Action _onRolledBack;

        /// <summary>One sync at a time: START and the RMS tab's button can both ask for one.</summary>
        private readonly SemaphoreSlim _oneAtATime = new SemaphoreSlim(1, 1);

        public RmsSyncService(
            IRmsSettingsStore settings,
            IRmsStateStore stateStore,
            RmsPackageApplier applier,
            IRmsTransport transport,
            IRmsLog log,
            Func<bool> defaultReloadCallback = null,
            Action onRolledBack = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
            _applier = applier ?? throw new ArgumentNullException(nameof(applier));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _defaultReloadCallback = defaultReloadCallback;
            _onRolledBack = onRolledBack;
        }

        public bool IsConfigured => _transport.IsConfigured;

        public bool IsEnabled => _settings.Current.Enabled;

        public RmsSyncState CurrentState { get; private set; } = RmsSyncState.Idle;

        public RmsLocalState LocalState => _stateStore.Current;

        public event EventHandler RecipeInstalled;

        public async Task<RmsSyncResult> CheckAndSyncAsync(
            bool isAutoRun,
            string currentDowntimeCode,
            Func<bool> reloadCallback = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!IsEnabled)
                return Block("RMS recipe download is switched off.");

            if (string.Equals(currentDowntimeCode, "PD-17", StringComparison.OrdinalIgnoreCase))
            {
                CurrentState = RmsSyncState.Idle;
                _log.Write("Skipped: Tuning/Debug Material Run (PD-17)");
                return new RmsSyncResult
                {
                    Skipped = true,
                    State = RmsSyncState.Idle,
                    Message = "RMS is not used during Tuning/Debug Material Run (PD-17).",
                };
            }

            if (isAutoRun)
                return Block("RMS cannot replace the recipe while the machine is running or paused.");

            if (!IsConfigured)
            {
                RmsSyncResult blocked = Block("RMS is switched on but has no address (Setting > RMS).");
                blocked.Warning = blocked.Message;
                return blocked;
            }

            await _oneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Off the caller's thread: unzipping, and writing the recipes to the PLC, take time.
                RmsSyncResult result = await Task.Run(() => SyncAsync(_settings.Current, reloadCallback, cancellationToken), cancellationToken).ConfigureAwait(false);
                _log.Write((result.Succeeded ? "Result: " : "Error: ") + result.Message);
                _log.Write(result.CanProceedToProduction ? "Ready to start production" : "START is held");
                return result;
            }
            catch (OperationCanceledException)
            {
                CurrentState = RmsSyncState.Idle;
                throw;
            }
            catch (Exception ex)
            {
                _log.Write("Error: " + ex.Message);
                string failed = "The RMS recipe could not be installed: " + ex.Message;
                return Failed(failed, failed);
            }
            finally
            {
                _oneAtATime.Release();
            }
        }

        private async Task<RmsSyncResult> SyncAsync(RmsSettings settings, Func<bool> reload, CancellationToken cancellationToken)
        {
            CurrentState = RmsSyncState.Checking;

            RmsMetadata active;
            try
            {
                active = await _transport.FetchMetadataAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (RmsReplyException ex)
            {
                return UseLocal(settings, reload, "RMS URL returned an error: " + ex.Message
                    + ". Nothing was downloaded. Check the Station ID and RMS.");
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _log.Write("RMS cannot be reached: " + ex.GetBaseException().Message);
                if (settings.RunWithoutRms)
                    return UseLocal(settings, reload, null);

                const string Offline = "RMS address is abnormal and cannot be reached. Nothing was done. START is held until the MES network is back.";
                RmsSyncResult held = Failed(Offline, Offline);
                held.CanProceedToProduction = false;
                return held;
            }

            string required = string.IsNullOrWhiteSpace(active.MinClientVersion) ? active.Version : active.MinClientVersion;
            bool mustCheck = !string.IsNullOrWhiteSpace(settings.LocalFirmwareVersion) || !string.IsNullOrWhiteSpace(active.MinClientVersion);
            if (mustCheck && IsNewer(required, settings.LocalFirmwareVersion))
            {
                return UseLocal(settings, reload, "Version incompatible. RMS needs version " + required + ", the local firmware version is "
                    + (string.IsNullOrWhiteSpace(settings.LocalFirmwareVersion) ? "not set" : settings.LocalFirmwareVersion)
                    + ". Nothing was downloaded. Update the software together with the global file.");
            }

            string zip = ZipOf(settings, active.Version);
            string ignored;
            if (File.Exists(zip) && RmsPackageApplier.VerifyFileHash(zip, active.Hash, active.HashAlgorithm, out ignored))
            {
                _log.Write("The local file has RMS's hash " + active.Hash + ": no download, " + zip + " is installed");
                return Install(zip, active, reload, null, "up to date, version " + active.Version + " installed from the local file");
            }

            string download = zip + ".download";
            try
            {
                CurrentState = RmsSyncState.Downloading;
                Directory.CreateDirectory(settings.RecipeFolder);

                try
                {
                    await _transport.DownloadArchiveAsync(active, download, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    return UseLocal(settings, reload, "RMS URL returned an error: the file " + active.Version + " could not be downloaded ("
                        + ex.GetBaseException().Message + "). Nothing was installed from it.");
                }

                string mismatch;
                if (!RmsPackageApplier.VerifyFileHash(download, active.Hash, active.HashAlgorithm, out mismatch))
                {
                    TryDelete(download);
                    return UseLocal(settings, reload, "Hash value mismatch. The RMS file " + active.Version
                        + " was damaged in the download and has been deleted. Production goes on with the previous global file.");
                }

                // It gets its name only once it has been loaded, so a file that cannot be
                // loaded never replaces the one that can.
                RmsSyncResult result = Install(download, active, reload, settings.BackupFolder, "updated to version " + active.Version);
                if (result.Succeeded)
                {
                    File.Copy(download, zip, overwrite: true);
                    DeleteOlder(settings.RecipeFolder, zip);
                }
                else
                {
                    result.Warning = "The RMS file " + active.Version + " could not be loaded, so the machine keeps its existing recipe. " + result.Message;
                }

                return result;
            }
            finally
            {
                TryDelete(download);
            }
        }

        /// <summary>Installs the local zip again, after <paramref name="warning"/> kept RMS's from being used.</summary>
        private RmsSyncResult UseLocal(RmsSettings settings, Func<bool> reload, string warning)
        {
            if (warning != null)
                _log.Write(warning);

            RmsLocalState local = _stateStore.Current;
            string zip = ZipOf(settings, local.CurrentVersion);

            if (string.IsNullOrWhiteSpace(local.CurrentHash) || !File.Exists(zip))
            {
                const string None = "there is no local RMS file, so the machine's own files are used";
                return Failed(None, warning);
            }

            // The machine's copy is not trusted either: one changed by hand is not the golden recipe.
            string changed;
            if (!RmsPackageApplier.VerifyFileHash(zip, local.CurrentHash, null, out changed))
            {
                string altered = zip + " is not the file RMS gave this machine, and is not used";
                return Failed(altered, warning ?? altered + ".");
            }

            var existing = new RmsMetadata { Version = local.CurrentVersion, Hash = local.CurrentHash };
            RmsSyncResult result = Install(zip, existing, reload, null, "version " + local.CurrentVersion + " installed from the local file");
            result.Warning = warning ?? (result.Succeeded ? string.Empty : result.Message);
            return result;
        }

        public Task<RmsSyncResult> ApplyLocalArchiveAsync(
            string archivePath,
            RmsMetadata metadata,
            Func<bool> reloadCallback = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Install(archivePath, metadata, reloadCallback, _settings.Current.BackupFolder, null));
        }

        /// <param name="backupFolder">Where the replaced files are kept; null = not kept.</param>
        /// <param name="done">What to say when it worked; null keeps the applier's own words.</param>
        private RmsSyncResult Install(string zip, RmsMetadata metadata, Func<bool> reloadCallback, string backupFolder, string done)
        {
            CurrentState = RmsSyncState.Applying;
            RmsSyncResult result = _applier.Apply(zip, metadata, reloadCallback ?? _defaultReloadCallback, backupFolder, _settings.Current.BackupFolder);
            CurrentState = result.State;

            RmsLocalState state = _stateStore.Current;
            state.LastStatus = result.State;
            if (result.Succeeded)
            {
                _log.Write("Installed: " + string.Join(", ", result.ChangedFiles));
                if (backupFolder != null)
                    _log.Write("The replaced files are kept in " + backupFolder);
                if (result.RemovedFiles.Count > 0)
                    _log.Write("Removed, as RMS gave the same recipe in the other format: " + string.Join(", ", result.RemovedFiles)
                        + " (copy in " + _settings.Current.BackupFolder + ")");
                if (done != null)
                    result.Message = done;

                state.CurrentVersion = metadata.Version ?? string.Empty;
                state.CurrentHash = metadata.Hash ?? string.Empty;
                state.LastSyncedUtc = DateTime.UtcNow;
                state.LastError = string.Empty;
            }
            else
            {
                if (result.RolledBack && _onRolledBack != null)
                {
                    try
                    {
                        _onRolledBack();
                    }
                    catch (Exception ex)
                    {
                        Logger.WriteLog(LogType.Error, "RMS", "Rollback", "Post-rollback reload failed: " + ex.Message, ex.ToString());
                    }
                }

                state.LastError = result.Message;
                Logger.WriteLog(LogType.Error, "RMS", "Sync", result.Message, string.Empty);
            }

            SaveState(state);
            if (result.Succeeded)
                RaiseRecipeInstalled();

            return result;
        }

        /// <summary>The recipe is installed whatever a page makes of it.</summary>
        private void RaiseRecipeInstalled()
        {
            try
            {
                RecipeInstalled?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RMS", "Pages", "A page could not be told of the new recipe: " + ex.Message, ex.ToString());
            }
        }

        private RmsSyncResult Block(string message)
        {
            CurrentState = RmsSyncState.Blocked;
            return new RmsSyncResult { Blocked = true, State = RmsSyncState.Blocked, Message = message };
        }

        private RmsSyncResult Failed(string message, string warning)
        {
            CurrentState = RmsSyncState.Failed;
            RmsLocalState local = _stateStore.Current;
            local.LastStatus = RmsSyncState.Failed;
            local.LastError = warning ?? message;
            SaveState(local);
            Logger.WriteLog(LogType.Error, "RMS", "Sync", local.LastError, string.Empty);

            return new RmsSyncResult
            {
                State = RmsSyncState.Failed,
                Message = message,
                Warning = warning ?? string.Empty,
            };
        }

        private void SaveState(RmsLocalState state)
        {
            string error;
            if (!_stateStore.Save(state, out error))
                Logger.WriteLog(LogType.Error, "RMS", "State", error, string.Empty);
        }

        /// <summary>recipe-1.0.1.zip (SOP p.3).</summary>
        private static string ZipOf(RmsSettings settings, string version)
        {
            string name = string.Concat((version ?? string.Empty).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(settings.RecipeFolder, "recipe-" + name + ".zip");
        }

        /// <summary>One local file is kept; an older version set active again is downloaded again.</summary>
        private static void DeleteOlder(string folder, string keep)
        {
            foreach (string zip in Directory.GetFiles(folder, "recipe-*.zip"))
            {
                if (!string.Equals(Path.GetFileName(zip), Path.GetFileName(keep), StringComparison.OrdinalIgnoreCase))
                    TryDelete(zip);
            }
        }

        /// <summary>True as well when the two cannot be compared.</summary>
        private static bool IsNewer(string required, string local)
        {
            Version needed = VersionIn(required);
            Version have = VersionIn(local);
            return needed == null || have == null || needed > have;
        }

        /// <summary>The number in "1.0.1" or "AAA_1.0.1.1_251216_POR".</summary>
        private static Version VersionIn(string text)
        {
            Match match = Regex.Match(text ?? string.Empty, @"\d+(\.\d+){1,3}");
            if (!match.Success)
                return null;

            // "1.2" and "1.2.0.0" are the same version; System.Version says they are not.
            string number = match.Value;
            for (int parts = number.Split('.').Length; parts < 4; parts++)
                number += ".0";

            Version version;
            return Version.TryParse(number, out version) ? version : null;
        }

        private static void TryDelete(string file)
        {
            try
            {
                if (File.Exists(file))
                    File.Delete(file);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "RMS", "File", "Could not delete " + file + ": " + ex.Message, string.Empty);
            }
        }
    }
}
