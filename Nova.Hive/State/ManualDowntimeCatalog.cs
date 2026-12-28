using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace Nova.Hive
{
    public sealed class ManualDowntimeReasonEntry
    {
        public string Category { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string ErrorCode { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public string DefaultDetail { get; set; } = string.Empty;
        public string Severity { get; set; } = "error";
        public bool NeedsDetails { get; set; }
    }

    public sealed class DfmErrorSubType
    {
        public DfmErrorSubType(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }
        public string DisplayText => Name + " (" + Code + ")";
    }

    public sealed class DfmErrorType
    {
        public DfmErrorType(string prefix, string errorMessage, IReadOnlyList<DfmErrorSubType> subTypes)
        {
            Prefix = prefix;
            ErrorMessage = errorMessage;
            SubTypes = subTypes;
        }

        public string Prefix { get; }
        public string ErrorMessage { get; }
        public IReadOnlyList<DfmErrorSubType> SubTypes { get; }
        public string DisplayText => ErrorMessage + " (" + Prefix + ")";
    }

    public sealed class DfmComponent
    {
        public DfmComponent(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }
        public string DisplayText => Name + " (" + Code + ")";
    }

    public sealed class DfmSubComponent
    {
        public DfmSubComponent(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }
        public string DisplayText => Name + " (" + Code + ")";
    }

    public interface IManualDowntimeReasonProvider
    {
        bool HasHierarchy { get; }
        bool SupportsSixStepWizard { get; }
        IReadOnlyList<DfmErrorType> GetErrorTypes();
        IReadOnlyList<DfmComponent> GetComponents();
        IReadOnlyList<DfmSubComponent> GetSubComponents();
        IReadOnlyList<string> GetCategories();
        IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category);
        HiveError BuildSixStepError(
            DfmErrorType errorType,
            DfmErrorSubType subType,
            DfmComponent component,
            DfmSubComponent subComponent,
            int index,
            RepairAction repairAction = null);
        HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details);
    }

    /// <summary>
    /// Authoritative manual downtime code tables and generator from Audio SW DFM v5.6
    /// pages 37, 39-42, and 62:
    /// Step 1 Error Type -> Step 2 Error Sub-type -> Step 3 Component ->
    /// Step 4 Sub-component -> Step 5 Error Index (01-99) -> Step 6 Optional Repair Action.
    /// </summary>
    public sealed class DfmManualDowntimeProvider : IManualDowntimeReasonProvider
    {
        public static IReadOnlyList<DfmErrorType> DefaultErrorTypes { get; } = new List<DfmErrorType>
        {
            new DfmErrorType("M", "Motion Error", new[]
            {
                new DfmErrorSubType("M01", "Motor/Robot Overload"),
                new DfmErrorSubType("M02", "Not in Position"),
                new DfmErrorSubType("M03", "Timeout"),
                new DfmErrorSubType("M04", "Negative Position"),
                new DfmErrorSubType("M05", "Positive Position"),
                new DfmErrorSubType("M06", "Motor Enable Error"),
                new DfmErrorSubType("M07", "Communication Error"),
                new DfmErrorSubType("M08", "Max attempts reached"),
                new DfmErrorSubType("M99", "Other"),
            }),
            new DfmErrorType("C", "Cylinder Error", new[]
            {
                new DfmErrorSubType("C01", "Negative Position"),
                new DfmErrorSubType("C02", "Positive Position"),
                new DfmErrorSubType("C03", "Communication Error"),
                new DfmErrorSubType("C04", "Air Pressure/Air Flow Error"),
                new DfmErrorSubType("C99", "Other"),
            }),
            new DfmErrorType("U", "Vacuum Error", new[]
            {
                new DfmErrorSubType("U01", "Vacuum Alarm"),
                new DfmErrorSubType("U99", "Other"),
            }),
            new DfmErrorType("S", "Sensor Error", new[]
            {
                new DfmErrorSubType("S01", "Load Cell Force Abnormal"),
                new DfmErrorSubType("S02", "Sensor detected/not detected"),
                new DfmErrorSubType("S03", "Temperature alarm"),
                new DfmErrorSubType("S04", "Communication Error"),
                new DfmErrorSubType("S99", "Other"),
            }),
            new DfmErrorType("L", "Laser Error", new[]
            {
                new DfmErrorSubType("L01", "Laser not enabled"),
                new DfmErrorSubType("L02", "Abnormal data"),
                new DfmErrorSubType("L03", "Communication Error"),
                new DfmErrorSubType("L99", "Other"),
            }),
            new DfmErrorType("W", "Screwing Error", new[]
            {
                new DfmErrorSubType("W01", "Torque Alarm"),
                new DfmErrorSubType("W02", "Cycle Alarm"),
                new DfmErrorSubType("W03", "Communication Error"),
                new DfmErrorSubType("W99", "Other"),
            }),
            new DfmErrorType("P", "Consecutive Error", new[]
            {
                new DfmErrorSubType("P99", ">= 3 consecutive unit failures"),
            }),
            new DfmErrorType("N", "Software Error", new[]
            {
                new DfmErrorSubType("N01", "Value out of range"),
                new DfmErrorSubType("N02", "Data save failure"),
                new DfmErrorSubType("N03", "Communication Error"),
                new DfmErrorSubType("N99", "Other"),
            }),
            new DfmErrorType("V", "Vision Error", new[]
            {
                new DfmErrorSubType("V01", "Unable to find pattern"),
                new DfmErrorSubType("V02", "Alignment error"),
                new DfmErrorSubType("V03", "Communication Error"),
                new DfmErrorSubType("V99", "Other"),
            }),
            new DfmErrorType("T", "Scanning Error", new[]
            {
                new DfmErrorSubType("T01", "Barcode Scan Error"),
                new DfmErrorSubType("T02", "Type Error"),
                new DfmErrorSubType("T03", "Improper SN length"),
                new DfmErrorSubType("T04", "Material Match Error"),
                new DfmErrorSubType("T05", "Process Error"),
                new DfmErrorSubType("T06", "Communication Error"),
                new DfmErrorSubType("T99", "Other"),
            }),
            new DfmErrorType("F", "Safety Error", new[]
            {
                new DfmErrorSubType("F01", "E-Stop Button Pressed"),
                new DfmErrorSubType("F02", "Light curtain/door alarm"),
                new DfmErrorSubType("F99", "Other"),
            }),
            new DfmErrorType("X", "Traceability Error", new[]
            {
                new DfmErrorSubType("X01", "Failed to receive information from MES"),
                new DfmErrorSubType("X02", "MES upload unsuccessful"),
                new DfmErrorSubType("X03", "HIVE upload unsuccessful"),
                new DfmErrorSubType("X99", "Other"),
            }),
            new DfmErrorType("G", "Glue Error", new[]
            {
                new DfmErrorSubType("G01", "Auto Glue Weight Error"),
                new DfmErrorSubType("G02", "Glue Path file failed to load"),
                new DfmErrorSubType("G03", "Controller Air Pressure OOS"),
                new DfmErrorSubType("G04", "Valve/Controller Temperature OOS"),
                new DfmErrorSubType("G05", "Controller Unresponsive"),
                new DfmErrorSubType("G06", "Parameter Error"),
                new DfmErrorSubType("G99", "Other"),
            }),
            new DfmErrorType("O", "Others", new[]
            {
                new DfmErrorSubType("O99", "Other"),
            }),
        };

        public static IReadOnlyList<DfmComponent> DefaultComponents { get; } = new List<DfmComponent>
        {
            new DfmComponent("CV", "Conveyor"),
            new DfmComponent("DS", "Dispense"),
            new DfmComponent("EE", "Electric"),
            new DfmComponent("EF", "End Effector"),
            new DfmComponent("ES", "Emergency Buttons"),
            new DfmComponent("GA", "Gantry"),
            new DfmComponent("IP", "IPC/Computer"),
            new DfmComponent("LC", "Load Cell"),
            new DfmComponent("LO", "Loader"),
            new DfmComponent("PL", "PLC"),
            new DfmComponent("PN", "Pneumatics"),
            new DfmComponent("PS", "Press"),
            new DfmComponent("RB", "Robot"),
            new DfmComponent("SC", "Safety Interlock/door/barrier"),
            new DfmComponent("SS", "Sensor/Signal"),
            new DfmComponent("UL", "Unloader"),
            new DfmComponent("VG", "Vacuum generator"),
            new DfmComponent("VS", "CCD or other vision system"),
            new DfmComponent("OO", "Other"),
        };

        // Page 41 footnotes: A1-A4 (Axis), H1-H3 (Holder/Nest), M1-M3 (Motor).
        public static IReadOnlyList<DfmSubComponent> DefaultSubComponents { get; } = new List<DfmSubComponent>
        {
            new DfmSubComponent("BL", "Belts"),
            new DfmSubComponent("A1", "X Axis"),
            new DfmSubComponent("A2", "Y Axis"),
            new DfmSubComponent("A3", "Z Axis"),
            new DfmSubComponent("A4", "Theta Axis"),
            new DfmSubComponent("BO", "Bolt"),
            new DfmSubComponent("BR", "Bracket"),
            new DfmSubComponent("CA", "Cables"),
            new DfmSubComponent("CE", "Connector (electrical)"),
            new DfmSubComponent("CL", "Clamp"),
            new DfmSubComponent("CO", "Coupler"),
            new DfmSubComponent("CP", "Connector (pneumatic)"),
            new DfmSubComponent("CY", "Cylinder"),
            new DfmSubComponent("DE", "Driver (electrical)"),
            new DfmSubComponent("DR", "Driver (robot)"),
            new DfmSubComponent("DV", "Driver (vision)"),
            new DfmSubComponent("H1", "Holder/Nest 1"),
            new DfmSubComponent("H2", "Holder/Nest 2"),
            new DfmSubComponent("H3", "Holder/Nest 3"),
            new DfmSubComponent("ME", "Mechanism"),
            new DfmSubComponent("M1", "Motor 1"),
            new DfmSubComponent("M2", "Motor 2"),
            new DfmSubComponent("M3", "Motor 3"),
            new DfmSubComponent("MP", "Mechanical Part"),
            new DfmSubComponent("NE", "Needle"),
            new DfmSubComponent("NO", "Nozzle"),
            new DfmSubComponent("PC", "PLC cable"),
            new DfmSubComponent("PO", "PLC connector"),
            new DfmSubComponent("PR", "PLC card"),
            new DfmSubComponent("RO", "Rollers"),
            new DfmSubComponent("RT", "Robot Tool"),
            new DfmSubComponent("SC", "Screws"),
            new DfmSubComponent("SE", "Sensor (Electrical)"),
            new DfmSubComponent("SF", "Sensor Flow"),
            new DfmSubComponent("SH", "Shim"),
            new DfmSubComponent("SL", "Sensor (Load-cell)"),
            new DfmSubComponent("SO", "Stopper"),
            new DfmSubComponent("SP", "Sensor (Positioning)"),
            new DfmSubComponent("SR", "Sensor (Pressure)"),
            new DfmSubComponent("TU", "Tubes"),
            new DfmSubComponent("VD", "Valve (directional)"),
            new DfmSubComponent("VP", "Valve (pressure)"),
            new DfmSubComponent("VV", "Valve (vacuum)"),
            new DfmSubComponent("PL", "Peeler"),
            new DfmSubComponent("OO", "Other"),
        };

        public bool HasHierarchy => true;
        public bool SupportsSixStepWizard => true;

        public IReadOnlyList<DfmErrorType> GetErrorTypes() => DefaultErrorTypes;
        public IReadOnlyList<DfmComponent> GetComponents() => DefaultComponents;
        public IReadOnlyList<DfmSubComponent> GetSubComponents() => DefaultSubComponents;

        public IReadOnlyList<string> GetCategories()
            => DefaultErrorTypes.Select(t => t.ErrorMessage).ToList();

        public IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category)
        {
            DfmErrorType found = DefaultErrorTypes.FirstOrDefault(t =>
                string.Equals(t.ErrorMessage, (category ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
            if (found == null)
                return new List<ManualDowntimeReasonEntry>();

            return found.SubTypes.Select(s => new ManualDowntimeReasonEntry
            {
                Category = found.ErrorMessage,
                Reason = s.Name,
                ErrorCode = s.Code + "OOOO-01",
                ErrorMessage = found.ErrorMessage,
                DefaultDetail = found.ErrorMessage + " - " + s.Name,
                Severity = found.Prefix == "F" ? "critical" : "error",
                NeedsDetails = false,
            }).ToList();
        }

        public HiveError BuildSixStepError(
            DfmErrorType errorType,
            DfmErrorSubType subType,
            DfmComponent component,
            DfmSubComponent subComponent,
            int index,
            RepairAction repairAction = null)
        {
            if (errorType == null || subType == null || component == null || subComponent == null)
                return null;

            if (string.IsNullOrWhiteSpace(errorType.Prefix)
                || string.IsNullOrWhiteSpace(errorType.ErrorMessage)
                || string.IsNullOrWhiteSpace(subType.Code)
                || !subType.Code.StartsWith(errorType.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (index < 1 || index > 99)
                return null;

            string suffix = repairAction != null && !string.IsNullOrWhiteSpace(repairAction.Code)
                ? repairAction.Code.Trim()
                : string.Empty;

            string code = subType.Code + component.Code + subComponent.Code + "-" + index.ToString("00", CultureInfo.InvariantCulture) + suffix;
            string detail = component.Name + " " + subComponent.Name + " - " + subType.Name
                + " (" + index.ToString("00", CultureInfo.InvariantCulture) + ")"
                + (suffix.Length > 0 && repairAction != null ? " [" + repairAction.Label + "]" : string.Empty);

            return new HiveError
            {
                Code = code,
                Message = errorType.ErrorMessage,
                Detail = detail,
                Severity = errorType.Prefix == "F" ? "critical" : "error",
                StopsMachine = true,
            };
        }

        public HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.ErrorCode) || string.IsNullOrWhiteSpace(entry.ErrorMessage))
                return null;

            string body = !string.IsNullOrWhiteSpace(details)
                ? details.Trim()
                : !string.IsNullOrWhiteSpace(entry.DefaultDetail)
                    ? entry.DefaultDetail.Trim()
                    : entry.Reason.Trim();

            return new HiveError
            {
                Code = entry.ErrorCode.Trim(),
                Message = entry.ErrorMessage.Trim(),
                Detail = body,
                Severity = string.IsNullOrWhiteSpace(entry.Severity) ? "error" : entry.Severity.Trim(),
                StopsMachine = true,
            };
        }
    }

    /// <summary>
    /// Reads custom hierarchical manual downtime definitions from
    /// <c>Data\Settings\ManualDowntimeReasons.json</c>. When required configuration is missing
    /// or empty, returns <c>null</c> from <see cref="ToHiveError"/> instead of silently
    /// substituting <c>O99OOOO-01</c>.
    /// </summary>
    public sealed class JsonManualDowntimeReasonProvider : IManualDowntimeReasonProvider
    {
        public const string FileName = "ManualDowntimeReasons.json";

        private readonly List<ManualDowntimeReasonEntry> _entries;

        public JsonManualDowntimeReasonProvider(string dataDirectory)
            : this(LoadEntries(Path.Combine(dataDirectory ?? string.Empty, "Settings", FileName)))
        {
        }

        public JsonManualDowntimeReasonProvider(IEnumerable<ManualDowntimeReasonEntry> entries)
        {
            _entries = (entries ?? Enumerable.Empty<ManualDowntimeReasonEntry>())
                .Where(e => e != null
                    && !string.IsNullOrWhiteSpace(e.Category)
                    && !string.IsNullOrWhiteSpace(e.Reason)
                    && !string.IsNullOrWhiteSpace(e.ErrorCode)
                    && !string.IsNullOrWhiteSpace(e.ErrorMessage))
                .ToList();
        }

        public bool HasHierarchy => _entries.Count > 0;
        public bool SupportsSixStepWizard => false;

        public IReadOnlyList<DfmErrorType> GetErrorTypes() => new List<DfmErrorType>();
        public IReadOnlyList<DfmComponent> GetComponents() => new List<DfmComponent>();
        public IReadOnlyList<DfmSubComponent> GetSubComponents() => new List<DfmSubComponent>();

        public IReadOnlyList<string> GetCategories()
        {
            return _entries
                .Select(e => e.Category.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public IReadOnlyList<ManualDowntimeReasonEntry> GetReasons(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return new List<ManualDowntimeReasonEntry>();

            return _entries
                .Where(e => string.Equals(e.Category.Trim(), category.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public HiveError BuildSixStepError(
            DfmErrorType errorType,
            DfmErrorSubType subType,
            DfmComponent component,
            DfmSubComponent subComponent,
            int index,
            RepairAction repairAction = null)
        {
            return null;
        }

        public HiveError ToHiveError(ManualDowntimeReasonEntry entry, string details)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.ErrorCode) || string.IsNullOrWhiteSpace(entry.ErrorMessage))
                return null;

            string prefix = "[" + entry.Category.Trim() + " / " + entry.Reason.Trim() + "] ";
            string body = !string.IsNullOrWhiteSpace(details)
                ? details.Trim()
                : !string.IsNullOrWhiteSpace(entry.DefaultDetail)
                    ? entry.DefaultDetail.Trim()
                    : entry.Reason.Trim();

            return new HiveError
            {
                Code = entry.ErrorCode.Trim(),
                Message = entry.ErrorMessage.Trim(),
                Detail = prefix + body,
                Severity = string.IsNullOrWhiteSpace(entry.Severity) ? "error" : entry.Severity.Trim(),
                StopsMachine = true,
            };
        }

        private static List<ManualDowntimeReasonEntry> LoadEntries(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return new List<ManualDowntimeReasonEntry>();

                var loaded = JsonConvert.DeserializeObject<List<ManualDowntimeReasonEntry>>(File.ReadAllText(path, Encoding.UTF8));
                return loaded ?? new List<ManualDowntimeReasonEntry>();
            }
            catch (Exception)
            {
                return new List<ManualDowntimeReasonEntry>();
            }
        }
    }
}
