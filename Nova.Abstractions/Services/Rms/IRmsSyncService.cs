using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    public enum RmsSyncState
    {
        Idle,
        Checking,
        Downloading,
        Staging,
        Applying,
        Reloading,
        RolledBack,
        Succeeded,
        Failed,
        Blocked,
    }

    public enum RmsParameterScope
    {
        MachineLocal = 0,
        MachineGlobal = 1,
        VisionLocal = 2,
        VisionGlobal = 3,
    }

    public sealed class RmsParameterRule
    {
        public RmsParameterRule(string parameter, string domain, RmsParameterScope scope, string definition)
        {
            Parameter = parameter;
            Domain = domain;
            Scope = scope;
            Definition = definition;
        }

        public string Parameter { get; }
        public string Domain { get; }
        public RmsParameterScope Scope { get; }
        public bool IsRmsManaged => Scope == RmsParameterScope.MachineGlobal || Scope == RmsParameterScope.VisionGlobal;
        public string Definition { get; }
    }

    /// <summary>
    /// Audio SW DFM v5.6 pp.47-48 RMS Parameter List split by Vision/Machine and Global/Local.
    /// Rule: "All non specified parameters are to be considered as local by default".
    /// </summary>
    public static class DfmRmsParameterCatalog
    {
        public static IReadOnlyList<RmsParameterRule> Rules { get; } = new List<RmsParameterRule>
        {
            new RmsParameterRule("SCUD3.1 G-code Structure", "Machine", RmsParameterScope.MachineGlobal, "The G-code structure and sequence of SCUD3.1"),
            new RmsParameterRule("IPC Logic and Structure", "Machine", RmsParameterScope.MachineGlobal, "The IPC and general SW structure"),
            new RmsParameterRule("Station Coordinate System", "Machine", RmsParameterScope.MachineGlobal, "The origin of every axis and the unit vector"),
            new RmsParameterRule("Axes and Gantry Speeds", "Machine", RmsParameterScope.MachineGlobal, "The speed of every gantry and axis between similar station QPLs"),
            new RmsParameterRule("Glue Path", "Machine", RmsParameterScope.MachineGlobal, "The dispense coordinates of every glue path"),
            new RmsParameterRule("GRACE Logic", "Machine", RmsParameterScope.MachineGlobal, "The glue criteria, logic, and execution path for GRACE"),
            new RmsParameterRule("Environmental Sensing xSLs", "Machine", RmsParameterScope.MachineLocal, "Environment measurement devices within USL/LSL"),
            new RmsParameterRule("Positioning Datum", "Vision", RmsParameterScope.VisionGlobal, "The datum strategy used for dispense positioning"),
            new RmsParameterRule("AOI Criteria", "Vision", RmsParameterScope.VisionGlobal, "The AOI criteria and spec used for specific dispense application"),
            new RmsParameterRule("Exposure Time", "Vision", RmsParameterScope.VisionLocal, "Camera exposure modified as part of machine bringup"),
            new RmsParameterRule("Vision Positioning", "Vision", RmsParameterScope.VisionLocal, "Vision positioning dependent on setup"),
        };
    }

    public sealed class RmsMetadata
    {
        public string Version { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
        public string HashAlgorithm { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;

        /// <summary>The oldest firmware version the global file works with (DFM p.49, case 3.1); blank = <see cref="Version"/> itself is compared, as the RMS SOP does.</summary>
        public string MinClientVersion { get; set; } = string.Empty;
        public long ArchiveSizeBytes { get; set; }
        public string StationType { get; set; } = string.Empty;
        public string CompatibilityTag { get; set; } = string.Empty;
        public IReadOnlyList<string> ManagedRelativePaths { get; set; } = new List<string>();
    }

    public sealed class RmsLocalState
    {
        public string CurrentVersion { get; set; } = string.Empty;
        public string CurrentHash { get; set; } = string.Empty;
        public DateTime? LastSyncedUtc { get; set; }
        public RmsSyncState LastStatus { get; set; } = RmsSyncState.Idle;
        public string LastError { get; set; } = string.Empty;
        public string BackupDirectory { get; set; } = string.Empty;
    }

    public sealed class RmsSyncResult
    {
        public bool Succeeded { get; set; }
        public bool Skipped { get; set; }
        public bool Blocked { get; set; }
        public bool RolledBack { get; set; }
        public bool CanProceedToProduction { get; set; } = true;
        public RmsSyncState State { get; set; }
        public string Message { get; set; } = string.Empty;

        /// <summary>What the operator is to be warned of (DFM p.49, cases 2.1, 3.1 and 3.2); blank = nothing. Production goes on either way.</summary>
        public string Warning { get; set; } = string.Empty;
        public IReadOnlyList<string> ChangedFiles { get; set; } = new List<string>();

        /// <summary>
        /// Files taken away because the same recipe was installed in the other format: the
        /// recipe pages read {Gantry}.xlsx before {Gantry}.csv, so an old one left beside the
        /// new one would be used instead of it. Copies are in the backup folder.
        /// </summary>
        public IReadOnlyList<string> RemovedFiles { get; set; } = new List<string>();
    }

    /// <summary>What the Setting page's RMS tab sets (RMS Implementation SOP 2026-06-23).</summary>
    public sealed class RmsSettings
    {
        /// <summary>SOP p.2: "enable RMS Recipe download function". Off = START does nothing with RMS.</summary>
        public bool Enabled { get; set; }

        /// <summary>The MES host that answers GetRmsActive, or its full address.</summary>
        public string ServerUrl { get; set; } = string.Empty;

        /// <summary>SOP p.6 (RMSversion): a global file newer than this is not installed. Blank = not checked.</summary>
        public string LocalFirmwareVersion { get; set; } = string.Empty;

        /// <summary>Where recipe-{version}.zip is kept.</summary>
        public string RecipeFolder { get; set; } = @"D:\recipe";

        /// <summary>Where the replaced global files go, as recipe-backup-{time}.</summary>
        public string BackupFolder { get; set; } = @"D:\Backup";

        /// <summary>
        /// What START does when RMS cannot be reached. False (SOP p.8): nothing, until the
        /// connection is back. True (DFM v5.6 p.49): it runs with the local global file.
        /// </summary>
        public bool RunWithoutRms { get; set; }

        public RmsSettings Clone()
        {
            return (RmsSettings)MemberwiseClone();
        }
    }

    public interface IRmsSettingsStore
    {
        /// <summary>A copy of the settings in force.</summary>
        RmsSettings Current { get; }

        bool Save(RmsSettings settings, out string error);
    }

    /// <summary>The RMS install log (SOP p.3), one line per step.</summary>
    public interface IRmsLog
    {
        string Folder { get; }

        /// <summary>The latest lines, oldest first.</summary>
        IReadOnlyList<string> Recent { get; }

        void Write(string text);

        /// <summary>Raised, on any thread, after a line was written.</summary>
        event EventHandler Written;
    }

    /// <summary>RMS was reached but did not give a usable answer (SOP p.5).</summary>
    public sealed class RmsReplyException : Exception
    {
        public RmsReplyException(string message) : base(message)
        {
        }
    }

    public interface IRmsStateStore
    {
        RmsLocalState Current { get; }
        bool Save(RmsLocalState state, out string error);
    }

    /// <summary>
    /// The RMS server (DFM v5.6 p.49): what the active global file is - version, hash, URL -
    /// and its zip. An answer that cannot be used is a <see cref="RmsReplyException"/>; any
    /// other exception from <see cref="FetchMetadataAsync"/> means it could not be reached.
    /// </summary>
    public interface IRmsTransport
    {
        bool IsConfigured { get; }
        Task<RmsMetadata> FetchMetadataAsync(CancellationToken cancellationToken = default);
        Task DownloadArchiveAsync(RmsMetadata metadata, string destinationZipPath, CancellationToken cancellationToken = default);
    }

    public interface IRmsSyncService
    {
        bool IsConfigured { get; }

        /// <summary>Switched on, on the Setting page's RMS tab.</summary>
        bool IsEnabled { get; }
        RmsSyncState CurrentState { get; }
        RmsLocalState LocalState { get; }

        /// <summary>
        /// Raised, on any thread, after a global file was installed and loaded: the files on
        /// disk are new, so a page that shows one must read it again. Saving what it showed
        /// before would put the old recipe back.
        /// </summary>
        event EventHandler RecipeInstalled;

        Task<RmsSyncResult> CheckAndSyncAsync(
            bool isAutoRun,
            string currentDowntimeCode,
            Func<bool> reloadCallback = null,
            CancellationToken cancellationToken = default);

        Task<RmsSyncResult> ApplyLocalArchiveAsync(
            string archivePath,
            RmsMetadata metadata,
            Func<bool> reloadCallback = null,
            CancellationToken cancellationToken = default);
    }
}
