using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Core.Services
{
    /// <summary>
    /// Safely validates, stages, backs up, applies, and rolls back RMS parameter archives
    /// without overwriting machine-local configuration or runtime state.
    /// </summary>
    public sealed class RmsPackageApplier
    {
        // DFM v5.6 pp.47-48: machine-local, vision-local (exposure/positioning), sensing,
        // calibration bringup, and local identity/state files are strictly protected.
        private static readonly string[] ProtectedRelativePaths =
        {
            "Settings\\Maintenance.json",
            "Settings\\NgStatistics.json",
            "Settings\\StationProfile.json",
            "Settings\\HashKeys.json",
            "Settings\\RmsState.json",
            "Settings\\RmsSettings.json",
            "Settings\\MaintenanceChecklistState.json",
            "Settings\\HiveControl.json",
            "Settings\\VisionSettings.json",
            "Settings\\Vision_Settings.xml",
            "Settings\\Sensors.json",
            "Settings\\SerialSettings.json",
            "Settings\\SerialComm_Settings.xml",
            "Settings\\TcpSettings.json",
            "Settings\\TCPIP_Settings.xml",
            "VisionSettings.json",
            "SerialSettings.json",
            "AccessControl.json",
            "AccessDatabase.json",
            "Users.csv",
            "CardsConfiguration.json",
            "PlcSymbols.json",
        };

        private static readonly string[] ProtectedRelativePrefixes =
        {
            "Calibration\\",
        };

        // DFM v5.6 pp.47-48: only explicitly classified Machine Global (recipe, speeds,
        // glue path, coordinate/G-code structure, GRACE/operation settings) & Vision Global
        // (AOI criteria, positioning datum) files are RMS-managed; unspecified = Local by default.
        private static readonly string[] ApprovedGlobalRelativePaths =
        {
            "AxisParameters.json",
            "Settings\\AxisParameters.json",
            "Settings\\Axis_Parameters.xml",
            "AeLimits_CPK.json",
            "AeLimits_GRR.json",
            "AeLimits_Production.json",
            "Settings\\AeLimits_CPK.json",
            "Settings\\AeLimits_GRR.json",
            "Settings\\AeLimits_Production.json",
            "Settings\\AE_LIMITS_CPK.xml",
            "Settings\\AE_LIMITS_GRR.xml",
            "Settings\\AE_LIMITS_PRODUCTION.xml",
            "UCLoadingGantry.csv",
            "UCUnloadingGantry.csv",
            "WeighingModule.csv",
            "UCLoadingGantry.xlsx",
            "UCUnloadingGantry.xlsx",
            "WeighingModule.xlsx",
            "Gantry.json",
            "GantryStructure.json",
            "GantryStructure.xml",
            "Gantry_BTHGantry.json",
            "Gantry_InspectionModule.json",
            "Gantry_PressingModule.json",
            "BTHGantryReceipe_Param.csv",
            "InspectionModuleReceipe_Param.csv",
            "PressingModuleReceipe_Param.csv",
            "PressingModule_Gantry.json",
            // The CNC positions: one file per channel, and one per inspection view. The older single
            // CncRecipe.csv is not read any more once these exist, so it is not taken from RMS.
            "CncChannel1Recipe.csv",
            "CncChannel2Recipe.csv",
            "CncPreInspectionRecipe.csv",
            "CncPostInspectionRecipe.csv",
            "RoboReceipe_Param.csv",
            "RobotRecipe.json",
            "Motor_Param.csv",
            "LightControl_Param.csv",
            "LightRecipe.json",
            "Pdca.json",
            "SFC.json",
            "Settings\\SFC_PDCA.xml",
            "Settings\\PdataFields.json",
        };

        private static readonly string[] ApprovedGlobalRelativePrefixes =
        {
            "Global\\",
        };

        public static bool IsProtectedOrLocalPath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return true;

            string normalized = NormalizeRelativePath(relativePath);
            if (ProtectedRelativePaths.Any(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase))
                || ProtectedRelativePrefixes.Any(prefix => normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            // DFM v5.6 p.48 Rule 1.1: "All non specified parameters are to be considered as local by default".
            return !IsExplicitlyGlobalPath(normalized);
        }

        public static bool IsExplicitlyGlobalPath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return false;

            string normalized = NormalizeRelativePath(relativePath);
            return ApprovedGlobalRelativePaths.Any(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase))
                || ApprovedGlobalRelativePrefixes.Any(prefix => normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        private static string NormalizeRelativePath(string relativePath)
        {
            return (relativePath ?? string.Empty)
                .Trim()
                .Replace('/', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);
        }

        private readonly string _dataDirectory;

        public RmsPackageApplier(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory))
                throw new ArgumentException("Data directory cannot be empty.", nameof(dataDirectory));

            _dataDirectory = Path.GetFullPath(dataDirectory);
        }

        /// <summary>The folder a CM's global file may hold everything in (SOP p.3).</summary>
        private const string GlobalFolder = "01_GlobalParameters";

        /// <param name="keepBackupIn">
        /// Keeps the replaced files there, as recipe-backup-{time} (SOP p.3); null keeps them
        /// only until the new ones have been loaded.
        /// </param>
        /// <param name="keepRemovedIn">
        /// Where a recipe file taken away by <see cref="OtherFormatOf"/> is always kept, also
        /// when <paramref name="keepBackupIn"/> is null.
        /// </param>
        public RmsSyncResult Apply(string archivePath, RmsMetadata metadata, Func<bool> reloadCallback, string keepBackupIn = null, string keepRemovedIn = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
                return Fail(RmsSyncState.Failed, "RMS archive file was not found.");

            if (metadata == null)
                return Fail(RmsSyncState.Failed, "RMS metadata is required to apply an archive.");

            if (metadata.ArchiveSizeBytes > 0)
            {
                long actualSize = new FileInfo(archivePath).Length;
                if (actualSize != metadata.ArchiveSizeBytes)
                    return Fail(RmsSyncState.Failed, "RMS archive size mismatch.");
            }

            if (!string.IsNullOrWhiteSpace(metadata.Hash))
            {
                string hashError;
                if (!VerifyFileHash(archivePath, metadata.Hash, metadata.HashAlgorithm, out hashError))
                    return Fail(RmsSyncState.Failed, hashError);
            }

            string runId = DateTime.UtcNow.ToString("yyyyMMdd_HHmmssfff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string stagingRoot = Path.Combine(Path.GetTempPath(), "TealRmsStage_" + runId);
            string backupRoot = keepBackupIn != null
                ? Path.Combine(keepBackupIn, "recipe-backup-" + DateTime.Now.ToString("yyyyMMddHHmmss"))
                : Path.Combine(_dataDirectory, "RmsBackup_" + runId);

            try
            {
                Directory.CreateDirectory(stagingRoot);
                ExtractSafely(archivePath, stagingRoot);

                // The files may be in a 01_GlobalParameters folder, or in a zip of that name.
                string contentRoot = stagingRoot;
                string globalFolder = Path.Combine(stagingRoot, GlobalFolder);
                if (File.Exists(globalFolder + ".zip"))
                {
                    Directory.CreateDirectory(globalFolder);
                    ExtractSafely(globalFolder + ".zip", globalFolder);

                    // It may itself start with the folder.
                    if (Directory.Exists(Path.Combine(globalFolder, GlobalFolder)))
                        globalFolder = Path.Combine(globalFolder, GlobalFolder);
                }

                if (Directory.Exists(globalFolder))
                    contentRoot = globalFolder;

                List<string> managedPaths = ValidateManagedScope(contentRoot, metadata.ManagedRelativePaths);
                if (managedPaths.Count == 0)
                    return Fail(RmsSyncState.Failed, "No approved managed files were identified in the RMS package.");

                return ReplaceWithRollback(contentRoot, backupRoot, managedPaths, reloadCallback, keepBackupIn != null, keepRemovedIn);
            }
            catch (Exception ex)
            {
                return Fail(RmsSyncState.Failed, "RMS package staging failed: " + ex.Message);
            }
            finally
            {
                TryDeleteDirectory(stagingRoot);
            }
        }

        internal static bool VerifyFileHash(string path, string expectedHash, string algorithm, out string error)
        {
            error = null;
            string algo = (algorithm ?? string.Empty).Trim().ToUpperInvariant();

            // RMS gives only the hash itself (Ver, Hash, URL). DFM p.49 verifies SHA1, 40 digits.
            if (algo.Length == 0)
                algo = expectedHash.Trim().Length == 64 ? "SHA256" : "SHA1";

            HashAlgorithm hasher;
            if (algo == "SHA256" || algo == "SHA-256")
                hasher = SHA256.Create();
            else if (algo == "SHA1" || algo == "SHA-1")
                hasher = SHA1.Create();
            else
            {
                error = "Unsupported or unspecified RMS hash algorithm: '" + algorithm + "'.";
                return false;
            }

            using (hasher)
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] bytes = hasher.ComputeHash(stream);
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes)
                    sb.Append(b.ToString("x2"));

                string actual = sb.ToString();
                if (!string.Equals(actual, expectedHash.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    error = "RMS archive hash verification failed.";
                    return false;
                }
            }

            return true;
        }

        private static void ExtractSafely(string archivePath, string stagingRoot)
        {
            string rootWithSep = EnsureTrailingSeparator(Path.GetFullPath(stagingRoot));
            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith("/", StringComparison.Ordinal))
                        continue;

                    string normalized = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    if (Path.IsPathRooted(normalized))
                        throw new InvalidOperationException("Unsafe rooted path in RMS archive: " + entry.FullName);

                    string destination = Path.GetFullPath(Path.Combine(stagingRoot, normalized));
                    if (!destination.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Path traversal detected in RMS archive: " + entry.FullName);

                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    entry.ExtractToFile(destination, overwrite: true);
                }
            }
        }

        private List<string> ValidateManagedScope(string stagingRoot, IReadOnlyList<string> allowedRelativePaths)
        {
            // RMS lists no files, only the zip: its global files are the scope. Anything else in
            // it is the machine's own by p.48 ("all non specified parameters are ... local by
            // default") and is left alone.
            if (allowedRelativePaths == null || allowedRelativePaths.Count == 0)
            {
                List<string> inZip = Directory.GetFiles(stagingRoot, "*", SearchOption.AllDirectories)
                    .Select(f => f.Substring(EnsureTrailingSeparator(Path.GetFullPath(stagingRoot)).Length))
                    .ToList();
                allowedRelativePaths = inZip.Where(f => !IsProtectedOrLocalPath(f)).ToList();

                List<string> ignored = inZip.Where(IsProtectedOrLocalPath).ToList();
                if (ignored.Count > 0)
                {
                    Logger.WriteLog(LogType.Info, "RMS", "Scope",
                        "Not taken from the RMS file, as they are local to the machine: " + string.Join(", ", ignored), string.Empty);
                }
            }

            string dataRootWithSep = EnsureTrailingSeparator(_dataDirectory);
            string stageRootWithSep = EnsureTrailingSeparator(Path.GetFullPath(stagingRoot));
            var approved = new List<string>();

            foreach (string raw in allowedRelativePaths)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                string relative = NormalizeRelativePath(raw);
                if (Path.IsPathRooted(relative))
                    throw new InvalidOperationException("Managed path cannot be rooted: " + raw);

                if (ProtectedRelativePaths.Any(p => string.Equals(p, relative, StringComparison.OrdinalIgnoreCase))
                    || ProtectedRelativePrefixes.Any(prefix => relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("Managed scope cannot overwrite machine-local file: " + relative);
                }

                if (!IsExplicitlyGlobalPath(relative))
                {
                    throw new InvalidOperationException("Unspecified file defaults to machine-local scope per DFM p.48 and cannot be overwritten by RMS: " + relative);
                }

                string target = Path.GetFullPath(Path.Combine(_dataDirectory, relative));
                if (!target.StartsWith(dataRootWithSep, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Managed path escapes data directory: " + raw);

                string staged = Path.GetFullPath(Path.Combine(stagingRoot, relative));
                if (!staged.StartsWith(stageRootWithSep, StringComparison.OrdinalIgnoreCase) || !File.Exists(staged))
                    throw new FileNotFoundException("Expected RMS file missing from staged archive: " + relative, staged);

                approved.Add(relative);
            }

            return approved.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private RmsSyncResult ReplaceWithRollback(string stagingRoot, string backupRoot, List<string> managedPaths, Func<bool> reloadCallback, bool keepBackup, string keepRemovedIn)
        {
            var backedUp = new List<string>();
            var newlyCreated = new List<string>();
            var removed = new List<string>();

            try
            {
                Directory.CreateDirectory(backupRoot);

                foreach (string relative in managedPaths)
                {
                    string target = Path.Combine(_dataDirectory, relative);
                    string staged = Path.Combine(stagingRoot, relative);
                    string backup = Path.Combine(backupRoot, relative);

                    if (File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Copy(target, backup, overwrite: true);
                        backedUp.Add(relative);
                    }
                    else
                    {
                        newlyCreated.Add(relative);
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(staged, target, overwrite: true);
                }

                foreach (string relative in managedPaths)
                {
                    // RMS gave both: both are installed, and neither is an old one.
                    string other = OtherFormatOf(relative);
                    if (other == null || managedPaths.Contains(other, StringComparer.OrdinalIgnoreCase))
                        continue;

                    string old = Path.Combine(_dataDirectory, other);
                    if (!File.Exists(old))
                        continue;

                    string backup = Path.Combine(backupRoot, other);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(old, backup, overwrite: true);
                    if (!keepBackup && !string.IsNullOrWhiteSpace(keepRemovedIn))
                    {
                        string kept = Path.Combine(keepRemovedIn, "recipe-backup-" + DateTime.Now.ToString("yyyyMMddHHmmss"), other);
                        Directory.CreateDirectory(Path.GetDirectoryName(kept));
                        File.Copy(old, kept, overwrite: true);
                    }

                    // Listed before it goes, so a failure from here on puts it back.
                    backedUp.Add(other);
                    File.Delete(old);
                    removed.Add(other);
                }

                if (reloadCallback != null && !reloadCallback())
                    throw new InvalidOperationException("Configuration reload returned false after applying RMS package.");

                if (!keepBackup)
                    TryDeleteDirectory(backupRoot);

                return new RmsSyncResult
                {
                    Succeeded = true,
                    State = RmsSyncState.Succeeded,
                    Message = "RMS package applied and reloaded (" + managedPaths.Count + " file(s)).",
                    ChangedFiles = managedPaths,
                    RemovedFiles = removed,
                };
            }
            catch (Exception ex)
            {
                List<string> rollbackErrors = Rollback(backupRoot, backedUp, newlyCreated);
                if (rollbackErrors.Count == 0)
                {
                    TryDeleteDirectory(backupRoot);
                    return new RmsSyncResult
                    {
                        Succeeded = false,
                        RolledBack = true,
                        State = RmsSyncState.RolledBack,
                        Message = "RMS apply/reload failed and was rolled back: " + ex.Message,
                        ChangedFiles = new List<string>(),
                    };
                }

                string combined = "RMS apply/reload failed (" + ex.Message + ") AND rollback failed ("
                    + string.Join("; ", rollbackErrors) + "); backup preserved at " + backupRoot + ".";
                Logger.WriteLog(LogType.Error, "RMS", "Rollback", combined, string.Empty);

                return new RmsSyncResult
                {
                    Succeeded = false,
                    RolledBack = false,
                    State = RmsSyncState.Failed,
                    Message = combined,
                    ChangedFiles = new List<string>(),
                };
            }
        }

        /// <summary>
        /// UCLoadingGantry.xlsx for UCLoadingGantry.csv and the other way round, or null when
        /// the recipe has one format only. A gantry's recipe is read from the .xlsx first
        /// (GantryRecipeFile.Find), so the one RMS did not give must not stay beside the new one.
        /// </summary>
        private static string OtherFormatOf(string relativePath)
        {
            string extension = Path.GetExtension(relativePath);
            string other = string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase) ? ".xlsx"
                : string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase) ? ".csv"
                : null;
            if (other == null)
                return null;

            string path = Path.ChangeExtension(NormalizeRelativePath(relativePath), other);
            return ApprovedGlobalRelativePaths.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) ? path : null;
        }

        private List<string> Rollback(string backupRoot, List<string> backedUp, List<string> newlyCreated)
        {
            var errors = new List<string>();

            foreach (string relative in newlyCreated)
            {
                string target = Path.Combine(_dataDirectory, relative);
                try
                {
                    if (File.Exists(target))
                        File.Delete(target);
                }
                catch (Exception ex)
                {
                    string msg = "Failed deleting new file '" + relative + "': " + ex.Message;
                    errors.Add(msg);
                    Logger.WriteLog(LogType.Error, "RMS", "Rollback", msg, ex.ToString());
                }
            }

            foreach (string relative in backedUp)
            {
                string target = Path.Combine(_dataDirectory, relative);
                string backup = Path.Combine(backupRoot, relative);
                try
                {
                    if (File.Exists(backup))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.Copy(backup, target, overwrite: true);
                    }
                    else
                    {
                        string missing = "Missing backup file for '" + relative + "' at " + backup;
                        errors.Add(missing);
                        Logger.WriteLog(LogType.Error, "RMS", "Rollback", missing, string.Empty);
                    }
                }
                catch (Exception ex)
                {
                    string msg = "Failed restoring backup file '" + relative + "': " + ex.Message;
                    errors.Add(msg);
                    Logger.WriteLog(LogType.Error, "RMS", "Rollback", msg, ex.ToString());
                }
            }

            return errors;
        }

        private static string EnsureTrailingSeparator(string path)
        {
            return path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? path
                : path + Path.DirectorySeparatorChar;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch (Exception)
            {
                // Ignore temp cleanup errors.
            }
        }

        private static RmsSyncResult Fail(RmsSyncState state, string message)
        {
            return new RmsSyncResult
            {
                Succeeded = false,
                State = state,
                Message = message,
            };
        }
    }
}
