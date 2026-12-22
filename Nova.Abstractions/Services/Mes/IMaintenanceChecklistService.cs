using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Abstractions.Services
{
    public enum ChecklistInterval
    {
        Daily = 24,
        Weekly = 168,
        Monthly = 720,
    }

    public enum ChecklistSubmissionStatus
    {
        Draft,
        PendingUpload,
        Uploaded,
        Acknowledged,
        Failed,
    }

    public sealed class ChecklistItemEntry
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public ChecklistInterval Interval { get; set; } = ChecklistInterval.Daily;
        public bool IsMandatory { get; set; } = true;
        public bool IsAutoCollected { get; set; }
        public string SourceKey { get; set; } = string.Empty;
        public DateTime? LastMaintenanceTime { get; set; }
        public DateTime? PlannedTime { get; set; }
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }
        public string Value { get; set; } = string.Empty;
        public bool IsCompleted { get; set; }
        public string Notes { get; set; } = string.Empty;
    }

    /// <summary>
    /// All 27 sample maintenance checklist rows defined in Audio SW DFM v5.6 page 34:
    /// Rows 1-17 Daily (24h, #F1CDB1), Rows 18-21 Weekly (168h, #F9DA78), Rows 22-27 Monthly (720h, #A5C2E3).
    /// Note: on DFM p.34's screenshot header columns 5/6 are labeled Upper/Lower, while the numeric pairs
    /// (90..2640, 140..4320, 2..96, 3..120) satisfy Lower <= Result <= Upper.
    /// </summary>
    public static class DfmMaintenanceChecklistCatalog
    {
        public const string DailyColorHex = "#F1CDB1";
        public const string WeeklyColorHex = "#F9DA78";
        public const string MonthlyColorHex = "#A5C2E3";

        public static IReadOnlyList<ChecklistItemEntry> SampleItems { get; } = new List<ChecklistItemEntry>
        {
            Item("1", ChecklistInterval.Daily, "Check main/vision software running and version correct / 检查设备主软件/视觉软件正常开启处于运行状态，且版本正确", isAuto: true, sourceKey: "SoftwareVersion"),
            Item("2", ChecklistInterval.Daily, "Check MES/HIVE network and CCD connection / 检查MES/HIVE网络/CCD是否连接正常"),
            Item("3", ChecklistInterval.Daily, "Check external conveyor running without alarm / 检查设备外部流道是否运行正常无报警"),
            Item("4", ChecklistInterval.Daily, "Check safety door, tower lamp and E-Stop / 检查设备安全门防护功能及三色灯/急停按钮是否正常有效"),
            Item("5", ChecklistInterval.Daily, "Check lifting platform pins and magnets / 检查顶升平台销钉/磁铁有无松动、脱落"),
            Item("6", ChecklistInterval.Daily, "Check wiping mechanism cloth and effect OK / 检查擦胶机构擦胶布是否安装OK，擦胶效果是否OK"),
            Item("7", ChecklistInterval.Daily, "Check valve dispensing effect OK, no stringing / 检查胶阀出胶效果是否OK，无散胶"),
            Item("8", ChecklistInterval.Daily, "Nine-point needle calibration value check / 九点校针，确认九点校针数值是否正常"),
            Item("9", ChecklistInterval.Daily, "Confirm front gantry cartridge temp in range (C) / 确认前龙门胶阀控制器胶仓温度是否在标准范围(℃)", isAuto: true, sourceKey: "front_cartridge_temperature", min: 90, max: 2640),
            Item("10", ChecklistInterval.Daily, "Confirm front gantry nozzle temp in range (C) / 确认前龙门胶阀控制器喷嘴温度是否在标准范围(℃)", isAuto: true, sourceKey: "front_nozzle_temperature", min: 140, max: 4320),
            Item("11", ChecklistInterval.Daily, "Confirm rear gantry cartridge temp in range (C) / 确认后龙门胶阀控制器胶仓温度是否在标准范围(℃)", isAuto: true, sourceKey: "rear_cartridge_temperature", min: 90, max: 2640),
            Item("12", ChecklistInterval.Daily, "Confirm rear gantry nozzle temp in range (C) / 确认后龙门胶阀控制器喷嘴温度是否在标准范围(℃)", isAuto: true, sourceKey: "rear_nozzle_temperature", min: 140, max: 4320),
            Item("13", ChecklistInterval.Daily, "Confirm front gantry adapter air pressure (bar) / 确认前龙门胶塞适配器气压是否正常(bar)", isAuto: true, sourceKey: "front_cartridge_air_pressure", min: 2, max: 96),
            Item("14", ChecklistInterval.Daily, "Confirm rear gantry adapter air pressure (bar) / 确认后龙门胶塞适配器气压是否正常(bar)", isAuto: true, sourceKey: "rear_cartridge_air_pressure", min: 2, max: 96),
            Item("15", ChecklistInterval.Daily, "Check conveyor belt wear/slip and cylinder non-rebound / 检查流道的皮带是否有磨损断裂打滑，入料推载具气缸和阻挡气缸不可回弹"),
            Item("16", ChecklistInterval.Daily, "Confirm purge frequency normal / 确认设备排胶频率是否正常"),
            Item("17", ChecklistInterval.Daily, "Clean purge box residual glue and internal 5S / 清洁自动排胶收集盒里的残胶（吹气模组）,清洁设备内部5S"),
            Item("18", ChecklistInterval.Weekly, "Check camera and light controller cables/screws / 检查相机和光源控制器的连接线是否磨损，螺丝是否紧固"),
            Item("19", ChecklistInterval.Weekly, "Backup new SW, clean old backups and desktop / 新版软件备份，旧备份软件清理，桌面多余软件清理"),
            Item("20", ChecklistInterval.Weekly, "Nozzle/needle height check above product (mm) / 喷嘴/针头高度检查(距离产品高度(mm))", min: 3, max: 120),
            Item("21", ChecklistInterval.Weekly, "Nozzle cleaning, cartridge cleaning, consumable replacement / 喷嘴清洗，胶仓清理，耗材更换"),
            Item("22", ChecklistInterval.Monthly, "Check IO and sensor cable fastening/damage / 各连接线(包括IO线/感应器线)是否连接紧固、破损检查"),
            Item("23", ChecklistInterval.Monthly, "Check air tubing, fittings and throttle valves for leaks / 各气管线路有无弯折破损，各气管接头/节流阀有无松动漏气检查"),
            Item("24", ChecklistInterval.Monthly, "Check XYZR axes and conveyor motors run smoothly / 检查XYZR轴/流道电机是否运行正常，无异响、卡顿"),
            Item("25", ChecklistInterval.Monthly, "Check bearings and timing pulleys for wear / 检查各个轴承/同步轮是否有磨损"),
            Item("26", ChecklistInterval.Monthly, "Lubricate motion bearings and lead screws / 运动轴承/丝杆打油润滑"),
            Item("27", ChecklistInterval.Monthly, "Check conveyor belt tension and replace if worn / 流道皮带松紧检查，破损更换"),
        };

        public static IReadOnlyList<ChecklistItemEntry> ForInterval(ChecklistInterval interval)
        {
            var result = new List<ChecklistItemEntry>();
            foreach (ChecklistItemEntry item in SampleItems)
            {
                if (item.Interval == interval)
                    result.Add(Clone(item));
            }

            return result;
        }

        public static IReadOnlyList<ChecklistItemEntry> AllCloned()
        {
            var result = new List<ChecklistItemEntry>(SampleItems.Count);
            foreach (ChecklistItemEntry item in SampleItems)
                result.Add(Clone(item));

            return result;
        }

        private static ChecklistItemEntry Item(
            string id,
            ChecklistInterval interval,
            string title,
            bool isAuto = false,
            string sourceKey = "",
            double? min = null,
            double? max = null)
        {
            return new ChecklistItemEntry
            {
                Id = id,
                Interval = interval,
                Title = title,
                IsMandatory = true,
                IsAutoCollected = isAuto,
                SourceKey = sourceKey,
                MinValue = min,
                MaxValue = max,
            };
        }

        private static ChecklistItemEntry Clone(ChecklistItemEntry source)
        {
            return new ChecklistItemEntry
            {
                Id = source.Id,
                Title = source.Title,
                Interval = source.Interval,
                IsMandatory = source.IsMandatory,
                IsAutoCollected = source.IsAutoCollected,
                SourceKey = source.SourceKey,
                LastMaintenanceTime = source.LastMaintenanceTime,
                PlannedTime = source.PlannedTime,
                MinValue = source.MinValue,
                MaxValue = source.MaxValue,
                Value = source.Value,
                IsCompleted = source.IsCompleted,
                Notes = source.Notes,
            };
        }
    }

    public sealed class ChecklistSubmissionRecord
    {
        public string SubmissionId { get; set; } = string.Empty;
        public ChecklistInterval Interval { get; set; } = ChecklistInterval.Daily;
        public DateTime ScheduledForDate { get; set; }
        public DateTime SubmittedUtc { get; set; }
        public ChecklistSubmissionStatus Status { get; set; } = ChecklistSubmissionStatus.PendingUpload;
        public int RetryCount { get; set; }
        public string LastError { get; set; } = string.Empty;
        public string MesAcknowledgementId { get; set; } = string.Empty;

        /// <summary>The badge swiped for this upload (DFM v5.6 p.35); kept so that a retry sends the same one. HIVE gets only the level.</summary>
        public string OperatorUid { get; set; } = string.Empty;
        public List<ChecklistItemEntry> Items { get; set; } = new List<ChecklistItemEntry>();
    }

    public sealed class ChecklistScheduleState
    {
        public DateTime? LastCompletedDailyUtc { get; set; }
        public DateTime? LastCompletedWeeklyUtc { get; set; }
        public DateTime? LastCompletedMonthlyUtc { get; set; }
        public DateTime? LastReminderHourLocal { get; set; }
        public List<ChecklistSubmissionRecord> Submissions { get; set; } = new List<ChecklistSubmissionRecord>();
    }

    public sealed class ChecklistValidationResult
    {
        public bool IsValid { get; set; }
        public string Error { get; set; } = string.Empty;
    }

    public sealed class ChecklistSubmitResult
    {
        public bool Succeeded { get; set; }
        public bool QueuedForRetry { get; set; }
        public bool Blocked { get; set; }
        public string Message { get; set; } = string.Empty;
        public ChecklistSubmissionRecord Record { get; set; }
    }

    /// <summary>
    /// External MES Maintenance Checker API boundary. Remains unconfigured until the
    /// checklist download/upload/acknowledgement MES contract is provided.
    /// </summary>
    public interface IMaintenanceChecklistTransport
    {
        bool IsConfigured { get; }
        Task<IReadOnlyList<ChecklistItemEntry>> DownloadChecklistAsync(ChecklistInterval interval, CancellationToken cancellationToken = default);
        Task<(bool Accepted, string AcknowledgementId, string Message)> UploadChecklistAsync(ChecklistSubmissionRecord record, CancellationToken cancellationToken = default);
    }

    public interface IMaintenanceChecklistStore
    {
        ChecklistScheduleState Current { get; }
        bool SaveSubmission(ChecklistSubmissionRecord record, out string error);
        bool MarkIntervalCompleted(ChecklistInterval interval, DateTime completedUtc, out string error);
        bool MarkReminderSent(DateTime reminderHourLocal, out string error);
    }

    public interface IMaintenanceChecklistService
    {
        bool IsConfigured { get; }
        IReadOnlyList<ChecklistInterval> EvaluateDueIntervals(DateTime nowUtc);
        bool HasActiveSubmission(ChecklistInterval interval, DateTime nowUtc);
        bool ShouldSendHourlyReminder(DateTime nowLocal, DateTime nowUtc);
        Task PopulateAutoValuesAsync(IEnumerable<ChecklistItemEntry> items, CancellationToken cancellationToken = default);
        ChecklistValidationResult Validate(IEnumerable<ChecklistItemEntry> items);
        Task<ChecklistSubmitResult> SubmitChecklistAsync(ChecklistInterval interval, IEnumerable<ChecklistItemEntry> items, string operatorUid = null, CancellationToken cancellationToken = default);
        Task<int> RetryPendingAsync(CancellationToken cancellationToken = default);
    }
}
