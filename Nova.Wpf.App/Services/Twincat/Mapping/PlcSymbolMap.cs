using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace Nova.Wpf.App.Services.Twincat.Mapping
{
    /// <summary>
    /// Every TwinCAT variable name the HMI uses, in one place: <c>Data\PlcSymbols.json</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nothing else in the HMI holds a PLC variable name. A service is handed the part of this
    /// map it needs when it is created (App.xaml.cs), so when a PLC variable is renamed, moved
    /// or finally implemented, only the JSON file changes - no code.
    /// </para>
    /// <para>
    /// A blank entry means "the PLC has no variable for this yet": the function it belongs to
    /// reports itself as not available (a disabled button with the reason, a panel that says
    /// so) and nothing is written or shown in its place.
    /// </para>
    /// <para>
    /// The two exceptions are owned by the Beckhoff library, not by the HMI: where each
    /// device's function block is (<c>Data\CardsConfiguration.json</c>: DBName and the
    /// *DUTName entries) and the member names inside those blocks (hmicmd.*, HMI_CMD.*),
    /// which are compiled into <c>References\Beckhoff\Teal.Library.*.dll</c>.
    /// </para>
    /// </remarks>
    public sealed class PlcSymbolMap
    {
        public const string FileName = "PlcSymbols.json";

        /// <summary>HMI to PLC: the machine's push buttons and mode levels.</summary>
        public CommandSymbols Commands { get; set; } = new CommandSymbols();

        /// <summary>PLC to HMI: what the machine is doing.</summary>
        public StatusSymbols Status { get; set; } = new StatusSymbols();

        /// <summary>The operation mode of Config &gt; Device Settings (production, dry run, ...).</summary>
        public RunModeSymbols RunMode { get; set; } = new RunModeSymbols();

        /// <summary>The bypass switches and maintenance stations of Config &gt; Device Settings.</summary>
        public BypassSymbols Bypass { get; set; } = new BypassSymbols();

        public AlarmSymbols Alarms { get; set; } = new AlarmSymbols();

        public SequenceLogSymbols SequenceLog { get; set; } = new SequenceLogSymbols();

        /// <summary>The machine's sub-sequences (DFM v5.6 p.13), by serial and parallel digit, e.g. "21".</summary>
        public Dictionary<string, SequenceSymbols> Sequences { get; set; }

        /// <summary>The PLC's custom logs (FB_CustomLog): one row per log call, written by the HMI as CSV.</summary>
        public CustomLogSymbols CustomLog { get; set; } = new CustomLogSymbols();

        /// <summary>Where the taught recipes are written.</summary>
        public RecipeSymbols Recipe { get; set; } = new RecipeSymbols();

        public CalibrationSymbols Calibration { get; set; } = new CalibrationSymbols();

        /// <summary>The CNC channels that run the two dispensing stations.</summary>
        public CncSymbols Cnc { get; set; } = new CncSymbols();

        /// <summary>Process signals the HMI raises: glue warnings, the picture check's dispensing stop.</summary>
        public ProcessSymbols Process { get; set; } = new ProcessSymbols();

        /// <summary>PLC type names the library-backed devices need.</summary>
        public DeviceSymbols Devices { get; set; } = new DeviceSymbols();

        /// <summary>What the PLC holds about the unit that just finished (read once per Status.UnitDoneCount step).</summary>
        public UnitRecordSymbols UnitRecord { get; set; } = new UnitRecordSymbols();

        /// <summary>Data &gt; Axis: the measured coordinates of the unit that just finished.</summary>
        public CoordinateSymbols Coordinates { get; set; } = new CoordinateSymbols();

        /// <summary>Data &gt; Glue and Health, Home's glue panel, the glue warnings.</summary>
        public GlueSymbols Glue { get; set; } = new GlueSymbols();

        /// <summary>The Manual tab's dispensers, weighing scale and vibration sensors.</summary>
        public ThirdPartyDeviceSymbols ThirdPartyDevices { get; set; } = new ThirdPartyDeviceSymbols();

        /// <summary>
        /// Home &gt; Parameter Dashboard: the PLC variable behind each parameter of
        /// Config &gt; Spec Limits (Production), by parameter name.
        /// </summary>
        public Dictionary<string, ParameterSymbol> Parameters { get; set; }
            = new Dictionary<string, ParameterSymbol>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Home &gt; Sensor Connection Dashboard: the PLC's array of BOOLs that disables the sensors,
        /// one element per <c>Master.Configuration.ESensor</c> member in the enum's order.
        /// </summary>
        public SensorDisableSymbols SensorDisable { get; set; } = new SensorDisableSymbols();

        /// <summary>
        /// Reads the map. A missing or unreadable file gives an empty map - every function
        /// then reports itself as not wired - and says so in <paramref name="warnings"/>.
        /// </summary>
        public static PlcSymbolMap Load(string file, ICollection<string> warnings)
        {
            if (!File.Exists(file))
            {
                warnings?.Add("Data\\" + FileName + " is missing, so nothing is mapped to the PLC: the machine buttons, "
                    + "modes, recipes and calibration are not wired until it is restored.");
                return new PlcSymbolMap();
            }

            try
            {
                var settings = new JsonSerializerSettings
                {
                    // An entry the file sets to null keeps the section's own default.
                    NullValueHandling = NullValueHandling.Ignore,
                    ObjectCreationHandling = ObjectCreationHandling.Replace,
                };
                PlcSymbolMap map = JsonConvert.DeserializeObject<PlcSymbolMap>(File.ReadAllText(file), settings);
                return (map ?? new PlcSymbolMap()).Normalised();
            }
            catch (Exception ex)
            {
                warnings?.Add("Data\\" + FileName + " could not be read (" + ex.Message + "), so nothing is mapped to the "
                    + "PLC until it is corrected.");
                return new PlcSymbolMap();
            }
        }

        /// <summary>
        /// A map keyed by CNC axis name, case ignored. The machine's own file is never
        /// overwritten by a new build, so it may still call the B and C axes A and R.
        /// </summary>
        private static Dictionary<string, T> ByCurrentAxisName<T>(Dictionary<string, T> map)
        {
            var renamed = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, T> entry in map ?? new Dictionary<string, T>())
                renamed[Nova.Abstractions.Data.Models.CncChannelRecipe.CurrentName(entry.Key)] = entry.Value;
            return renamed;
        }

        /// <summary>A section the file left out is an empty one, never null.</summary>
        private PlcSymbolMap Normalised()
        {
            Commands = Commands ?? new CommandSymbols();
            Status = Status ?? new StatusSymbols();
            RunMode = RunMode ?? new RunModeSymbols();
            Bypass = Bypass ?? new BypassSymbols();
            Alarms = Alarms ?? new AlarmSymbols();
            SequenceLog = SequenceLog ?? new SequenceLogSymbols();
            Sequences = new Dictionary<string, SequenceSymbols>(
                Sequences ?? new Dictionary<string, SequenceSymbols>(), StringComparer.OrdinalIgnoreCase);
            CustomLog = CustomLog ?? new CustomLogSymbols();
            CustomLog.Logs = new Dictionary<string, string>(
                CustomLog.Logs ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            Recipe = Recipe ?? new RecipeSymbols();
            Calibration = Calibration ?? new CalibrationSymbols();
            Calibration.StaticDynamic = Calibration.StaticDynamic ?? new StaticDynamicSymbols();
            Calibration.NinePoint = Calibration.NinePoint ?? new NinePointSymbols();
            Cnc = Cnc ?? new CncSymbols();
            Cnc.Members = Cnc.Members ?? new CncMemberSymbols();
            Cnc.AxisCommand = Cnc.AxisCommand ?? new CncAxisCommandSymbols();
            Cnc.AxisIndex = ByCurrentAxisName(Cnc.AxisIndex);
            Cnc.RecipeColumn = ByCurrentAxisName(Cnc.RecipeColumn);
            Cnc.GCodeAxis = ByCurrentAxisName(Cnc.GCodeAxis);
            Cnc.AxisBlock = Cnc.AxisBlock ?? new CncAxisBlockSymbols();
            Process = Process ?? new ProcessSymbols();
            Devices = Devices ?? new DeviceSymbols();
            Devices.IoStepper = Devices.IoStepper ?? new IoStepperSymbols();
            UnitRecord = UnitRecord ?? new UnitRecordSymbols();
            Coordinates = Coordinates ?? new CoordinateSymbols();
            Glue = Glue ?? new GlueSymbols();
            ThirdPartyDevices = ThirdPartyDevices ?? new ThirdPartyDeviceSymbols();
            Parameters = new Dictionary<string, ParameterSymbol>(
                Parameters ?? new Dictionary<string, ParameterSymbol>(), StringComparer.OrdinalIgnoreCase);
            SensorDisable = SensorDisable ?? new SensorDisableSymbols();
            return this;
        }

        /// <summary>
        /// Every single PLC variable the map names (templates with {placeholders} left out),
        /// with what it is for - what <see cref="PlcSymbolCheck"/> looks up in the PLC.
        /// </summary>
        public IEnumerable<KeyValuePair<string, string>> NamedSymbols()
        {
            var symbols = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (purpose, symbol) =>
            {
                if (Has(symbol) && symbol.IndexOf('{') < 0)
                    symbols.Add(new KeyValuePair<string, string>(purpose, symbol.Trim()));
            };

            add("Commands.Start", Commands.Start);
            add("Commands.Pause", Commands.Pause);
            add("Commands.Stop", Commands.Stop);
            foreach (string reset in Commands.Reset ?? new List<string>())
                add("Commands.Reset", reset);
            add("Commands.ManualMode", Commands.ManualMode);
            add("Commands.HomingStart", Commands.HomingStart);
            add("Commands.Heartbeat", Commands.Heartbeat);

            add("Status.MachineState", Status.MachineState);
            add("Status.HomingDone", Status.HomingDone);
            add("Status.OperatorMessage", Status.OperatorMessage);
            add("Status.UnitEntered", Status.UnitEntered);
            add("Status.UnitDoneCount", Status.UnitDoneCount);
            add("Status.UnitDoneSerial", Status.UnitDoneSerial);

            add("RunMode.Request", RunMode.Request);
            add("RunMode.Active", RunMode.Active);
            add("RunMode.ChangeAllowed", RunMode.ChangeAllowed);

            foreach (var bypass in Bypass.Devices ?? new Dictionary<string, List<string>>())
                foreach (string symbol in bypass.Value ?? new List<string>())
                    add("Bypass.Devices." + bypass.Key, symbol);
            foreach (var station in Bypass.MaintenanceStations ?? new Dictionary<string, string>())
                add("Bypass.MaintenanceStations." + station.Key, station.Value);

            add("Alarms.List", Alarms.List);
            foreach (string entry in SequenceLog.Entries ?? new List<string>())
                add("SequenceLog.Entries", entry);
            foreach (var sequence in Sequences)
            {
                add("Sequences." + sequence.Key + ".Disabled", sequence.Value?.Disabled);
                add("Sequences." + sequence.Key + ".Workaround", sequence.Value?.Workaround);
            }
            foreach (var log in CustomLog.Logs ?? new Dictionary<string, string>())
                add("CustomLog.Logs." + log.Key, Has(log.Value) ? log.Value.Trim() + ".nWriteCount" : null);

            add("Recipe.Gantry", Recipe.Gantry);
            add("Recipe.Robot", Recipe.Robot);

            CalibrationTeachSymbols teach = Calibration.Teach ?? new CalibrationTeachSymbols();
            add("Calibration.Teach.NinePoint", teach.NinePoint);
            add("Calibration.Teach.FiveAxis", teach.FiveAxis);
            add("Calibration.Teach.CameraNeedle", teach.CameraNeedle);
            add("Calibration.Teach.NeedleModule", teach.NeedleModule);
            add("Calibration.Teach.Save", teach.Save);
            add("Calibration.Teach.SaveBusy", teach.SaveBusy);
            add("Calibration.Teach.SaveDone", teach.SaveDone);
            add("Calibration.Teach.SaveError", teach.SaveError);
            add("Calibration.Teach.SaveErrorId", teach.SaveErrorId);

            StaticDynamicSymbols sd = Calibration.StaticDynamic ?? new StaticDynamicSymbols();
            add("Calibration.StaticDynamic.Mode", sd.Mode);
            add("Calibration.StaticDynamic.Ccd", sd.Ccd);
            add("Calibration.StaticDynamic.Iteration", sd.Iteration);
            add("Calibration.StaticDynamic.Start", sd.Start);
            add("Calibration.StaticDynamic.End", sd.End);
            add("Calibration.StaticDynamic.Stop", sd.Stop);
            add("Calibration.StaticDynamic.Busy", sd.Busy);
            add("Calibration.StaticDynamic.Done", sd.Done);
            add("Calibration.StaticDynamic.Error", sd.Error);
            add("Calibration.StaticDynamic.Step", sd.Step);
            add("Calibration.StaticDynamic.Count", sd.Count);
            add("Calibration.StaticDynamic.Status", sd.Status);
            add("Calibration.StaticDynamic.VisionX", sd.VisionX);
            add("Calibration.StaticDynamic.VisionY", sd.VisionY);
            add("Calibration.StaticDynamic.VisionZ", sd.VisionZ);

            NinePointSymbols np = Calibration.NinePoint ?? new NinePointSymbols();
            add("Calibration.NinePoint.Station", np.Station);
            add("Calibration.NinePoint.Start", np.Start);
            add("Calibration.NinePoint.Stop", np.Stop);
            add("Calibration.NinePoint.Reset", np.Reset);
            add("Calibration.NinePoint.Status", np.Status);

            if (Calibration.Repeatability != null)
            {
                add("Calibration.Repeatability.CaptureCount", Calibration.Repeatability.CaptureCount);
                add("Calibration.Repeatability.Station", Calibration.Repeatability.Station?.Symbol);
                add("Calibration.Repeatability.X", Calibration.Repeatability.X?.Symbol);
                add("Calibration.Repeatability.Y", Calibration.Repeatability.Y?.Symbol);
                add("Calibration.Repeatability.Serial", Calibration.Repeatability.Serial?.Symbol);
            }

            if (Calibration.Pose != null)
            {
                add("Calibration.Pose.DoneCount", Calibration.Pose.DoneCount);
                foreach (var result in Calibration.Pose.Results ?? new Dictionary<string, ParameterSymbol>())
                    add("Calibration.Pose.Results." + result.Key, result.Value == null ? null : result.Value.Symbol);
            }

            // The channel members the CNC tab and the 5 axis calibration use, for each mapped channel
            // (the per-axis ones for axis 1, the M-code and VE ones for their first number).
            foreach (var channel in Cnc.Channels ?? new Dictionary<string, CncChannelSymbols>())
            {
                if (channel.Value == null || channel.Value.PlcChannel < 1)
                    continue;

                CncMemberSymbols m = Cnc.Members;
                var members = new[]
                {
                    new KeyValuePair<string, string>("AutoModeRequest", m.AutoModeRequest),
                    new KeyValuePair<string, string>("MdiModeRequest", m.MdiModeRequest),
                    new KeyValuePair<string, string>("JogModeRequest", m.JogModeRequest),
                    new KeyValuePair<string, string>("ReferenceModeRequest", m.ReferenceModeRequest),
                    new KeyValuePair<string, string>("Reset", m.Reset),
                    new KeyValuePair<string, string>("CycleStart", m.CycleStart),
                    new KeyValuePair<string, string>("CycleStop", m.CycleStop),
                    new KeyValuePair<string, string>("ProgramPath", m.ProgramPath),
                    new KeyValuePair<string, string>("MdiProgram", m.MdiProgram),
                    new KeyValuePair<string, string>("FeedOverride", m.FeedOverride),
                    new KeyValuePair<string, string>("Status", m.Status),
                    new KeyValuePair<string, string>("MdiModeActive", m.MdiModeActive),
                    new KeyValuePair<string, string>("CycleRunning", m.CycleRunning),
                    new KeyValuePair<string, string>("ErrorState", m.ErrorState),
                };
                foreach (KeyValuePair<string, string> member in members)
                    add("Cnc.Members." + member.Key + " (channel " + channel.Key + ")", Cnc.PathOf(channel.Value.PlcChannel, member.Value));

                int first = 1;
                add("Cnc.Members.MCodeAck (channel " + channel.Key + ")", Cnc.PathOf(channel.Value.PlcChannel, m.MCodeAck, 0, 31));
                add("Cnc.Members.VeVariable (channel " + channel.Key + ")", Cnc.PathOf(channel.Value.PlcChannel, m.VeVariable, 0, first));
                add("Cnc.Members.AxisSetReference (channel " + channel.Key + ")", Cnc.PathOf(channel.Value.PlcChannel, m.AxisSetReference, first));
                add("Cnc.Members.AxisClearReference (channel " + channel.Key + ")", Cnc.PathOf(channel.Value.PlcChannel, m.AxisClearReference, first));
                string abs = Cnc.PathOf(channel.Value.PlcChannel, m.AxisAbsCommand, first);
                if (abs.Length > 0 && Has(Cnc.AxisCommand.Execute))
                    add("Cnc.Members.AxisAbsCommand (channel " + channel.Key + ")", abs + "." + Cnc.AxisCommand.Execute.Trim());

                // The axis block (FB_CncSD) of the channel's first axis.
                CncAxisBlockSymbols b = Cnc.AxisBlock;
                add("Cnc.AxisBlock.Status (channel " + channel.Key + ")", Cnc.AxisBlockPath(b.Status, channel.Value.PlcChannel, first));
                add("Cnc.AxisBlock.AlarmActive (channel " + channel.Key + ")", Cnc.AxisBlockPath(b.AlarmActive, channel.Value.PlcChannel, first));
                foreach (KeyValuePair<string, string> member in b.CommandMembers())
                    add("Cnc.AxisBlock." + member.Key + " (channel " + channel.Key + ")", Cnc.AxisCommandPath(member.Value, channel.Value.PlcChannel, first));
            }

            add("Process.GlueAlertLevel", Process.GlueAlertLevel);
            add("Process.GlueBuzzerMute", Process.GlueBuzzerMute);
            add("Process.PictureDispensingStop", Process.PictureDispensingStop);
            add("Process.HmiStopRequest", Process.HmiStopRequest);
            add("Process.UnitUploadNg", Process.UnitUploadNg);
            add("Process.UnitUploadNgSerial", Process.UnitUploadNgSerial);
            add("Process.EarlyWarningLamp", Process.EarlyWarningLamp);
            add("Process.EarlyWarningBuzzer", Process.EarlyWarningBuzzer);
            add("Process.NgWarningBuzzer", Process.NgWarningBuzzer);

            foreach (var member in UnitRecord.All())
                add("UnitRecord." + member.Key, member.Value == null ? null : member.Value.Symbol);
            foreach (CoordinatePointSymbol point in Coordinates.Points ?? new List<CoordinatePointSymbol>())
                add("Coordinates.Points." + point.Point + "." + point.Axis, point.Symbol);
            foreach (var member in Glue.NamedSymbols())
                add("Glue." + member.Key, member.Value);
            foreach (var member in ThirdPartyDevices.NamedSymbols())
                add(member.Key, member.Value);

            foreach (var parameter in Parameters)
                add("Parameters." + parameter.Key, parameter.Value == null ? null : parameter.Value.Symbol);
            add("SensorDisable.Array", SensorDisable.Array);

            return symbols;
        }

        /// <summary>True when the entry names a PLC variable.</summary>
        public static bool Has(string symbol)
        {
            return !string.IsNullOrWhiteSpace(symbol);
        }

        /// <summary>The entry trimmed, or empty when it is blank.</summary>
        public static string Of(string symbol)
        {
            return string.IsNullOrWhiteSpace(symbol) ? string.Empty : symbol.Trim();
        }
    }

    /// <summary>HMI to PLC. Each is a BOOL unless said otherwise.</summary>
    /// <summary>The PLC array behind the Sensor Connection Dashboard's disable switches.</summary>
    public sealed class SensorDisableSymbols
    {
        /// <summary>
        /// The ARRAY OF BOOL: element FirstIndex + (int)ESensor disables that sensor when TRUE.
        /// Blank = the PLC has none yet, no sensor can be disabled.
        /// </summary>
        public string Array { get; set; }

        /// <summary>The array's lower bound in the PLC: 0 for ARRAY[0..n], 1 for ARRAY[1..n].</summary>
        public int FirstIndex { get; set; }
    }

    public sealed class CommandSymbols
    {
        /// <summary>START push button, pulsed. Also resumes from pause.</summary>
        public string Start { get; set; } = string.Empty;

        /// <summary>PAUSE push button, pulsed.</summary>
        public string Pause { get; set; } = string.Empty;

        /// <summary>STOP push button, pulsed.</summary>
        public string Stop { get; set; } = string.Empty;

        /// <summary>RESET push buttons, pulsed together in this order.</summary>
        public List<string> Reset { get; set; } = new List<string>();

        /// <summary>Held TRUE while a manual screen (Manual, Calibration, Recipe teach) is in front.</summary>
        public string ManualMode { get; set; } = string.Empty;

        /// <summary>Set TRUE by the Homing button; the PLC clears it. Blank: the PLC has no home command.</summary>
        public string HomingStart { get; set; } = string.Empty;

        /// <summary>UDINT counter the HMI keeps changing while it runs. Blank: the PLC has none.</summary>
        public string Heartbeat { get; set; } = string.Empty;

        /// <summary>How long a pulsed button stays TRUE, in ms. The PLC acts on the rising edge.</summary>
        public int PulseMilliseconds { get; set; } = 200;
    }

    /// <summary>PLC to HMI.</summary>
    public sealed class StatusSymbols
    {
        /// <summary>E_MachineState (INT): 0 idle, 1 auto running, 2 pause, 3 homing, 4 alarm, 5 manual, 6 stop.</summary>
        public string MachineState { get; set; } = string.Empty;

        /// <summary>BOOL, TRUE once the machine is homed.</summary>
        public string HomingDone { get; set; } = string.Empty;

        /// <summary>STRING(80): the PLC's own operator message for the state it is in.</summary>
        public string OperatorMessage { get; set; } = string.Empty;

        /// <summary>HIVE Running / Idle: a BOOL pulsed, or an INT counted up, for every unit that enters.</summary>
        public string UnitEntered { get; set; } = string.Empty;

        /// <summary>True when <see cref="UnitEntered"/> is a counter rather than a pulse.</summary>
        public bool UnitEnteredIsCounter { get; set; }

        /// <summary>UDINT/DINT counted up by the PLC for every finished unit (HIVE unit counting, audits).</summary>
        public string UnitDoneCount { get; set; } = string.Empty;

        /// <summary>STRING: serial number of the unit that last finished. Optional.</summary>
        public string UnitDoneSerial { get; set; } = string.Empty;
    }

    /// <summary>The PLC's run mode (E_RunMode).</summary>
    public sealed class RunModeSymbols
    {
        /// <summary>INT the HMI writes: the mode the operator wants.</summary>
        public string Request { get; set; } = string.Empty;

        /// <summary>INT the PLC reports: the mode it is really in.</summary>
        public string Active { get; set; } = string.Empty;

        /// <summary>BOOL, TRUE while the PLC accepts a mode change (standing still and empty).</summary>
        public string ChangeAllowed { get; set; } = string.Empty;

        /// <summary>
        /// The PLC's E_RunMode number for each HMI operation mode, by the mode's name
        /// (Production, DryRun, GRR, CPK, Static, Dynamic, Maintenance). A mode left out or
        /// null has no PLC mode behind it and cannot be selected.
        /// </summary>
        public Dictionary<string, int?> Values { get; set; } = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Bypass levels, each a BOOL the HMI holds.</summary>
    public sealed class BypassSymbols
    {
        /// <summary>
        /// The PLC BOOLs behind each bypass switch, by its name (SafetyDoor, Scanner, Buzzer,
        /// SfcPdca, Vision, Robot). All of a switch's BOOLs are written together. A switch
        /// with none cannot be changed.
        /// </summary>
        public Dictionary<string, List<string>> Devices { get; set; }
            = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The PLC BOOL that takes each station out of production, by station number.</summary>
        public Dictionary<string, string> MaintenanceStations { get; set; }
            = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class AlarmSymbols
    {
        /// <summary>ARRAY OF ST_Alarms: the PLC's central list of active alarms.</summary>
        public string List { get; set; } = string.Empty;
    }

    public sealed class SequenceLogSymbols
    {
        /// <summary>One ST_SeqLog per module: what that module's sequence last reported.</summary>
        public List<string> Entries { get; set; } = new List<string>();
    }

    /// <summary>Where the PLC reports on one sub-sequence of the machine (DFM v5.6 pp.12-13).</summary>
    public sealed class SequenceSymbols
    {
        /// <summary>The module numbers (ST_Alarms.nModuleNo) whose alarms belong to it. Empty: its alarms count as the whole machine's.</summary>
        public List<int> Modules { get; set; } = new List<int>();

        /// <summary>BOOL: taken out of production, so the machine runs without it.</summary>
        public string Disabled { get; set; } = string.Empty;

        /// <summary>BOOL: the manual workaround for it is active (units loaded by hand).</summary>
        public string Workaround { get; set; } = string.Empty;
    }

    public sealed class CustomLogSymbols
    {
        /// <summary>
        /// The PLC's FB_CustomLog instance of each custom log, by the key the HMI's
        /// <c>CustomLogs.All</c> uses (for example "Production": "MAIN.prodlog"). Blank = not fed from the PLC.
        /// </summary>
        public Dictionary<string, string> Logs { get; set; }
            = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class RecipeSymbols
    {
        /// <summary>ARRAY OF FB_Recipe, indexed by gantry: the taught positions.</summary>
        public string Gantry { get; set; } = string.Empty;

        /// <summary>ARRAY OF typeRobotFB, indexed by robot. Blank on a machine without robots.</summary>
        public string Robot { get; set; } = string.Empty;
    }

    public sealed class CalibrationSymbols
    {
        /// <summary>The PLC's taught calibration positions (GVL_CalTeach), written from Data\Calibration\*.json.</summary>
        public CalibrationTeachSymbols Teach { get; set; } = new CalibrationTeachSymbols();

        /// <summary>PD-13 CCD repeatability: one CCD capture at a time (S3.4).</summary>
        public RepeatabilitySymbols Repeatability { get; set; } = new RepeatabilitySymbols();

        /// <summary>PD-14 dispensing pose calibration: the results of one whole calibration (S3.5).</summary>
        public PoseCalibrationSymbols Pose { get; set; } = new PoseCalibrationSymbols();

        /// <summary>The Static &amp; Dynamic tab: the PLC's GVL_StaticDynamic (Static_Seq / Dynamic_Seq).</summary>
        public StaticDynamicSymbols StaticDynamic { get; set; } = new StaticDynamicSymbols();

        /// <summary>The 9-Point tab's run side: the PLC's GVL_NinePoint (NinePoint_Calibration).</summary>
        public NinePointSymbols NinePoint { get; set; } = new NinePointSymbols();
    }

    /// <summary>
    /// The PLC's nine point interface, GVL_NinePoint, read by the sequence NinePoint_Calibration.
    /// Start / Stop / Reset are rising edges (R_TRIG in the sequence). The positions come from
    /// the teach table (<see cref="CalibrationTeachSymbols.NinePoint"/>), not from here.
    /// </summary>
    public sealed class NinePointSymbols
    {
        /// <summary>GVL_NinePoint.STATIONS: stations 1 .. n.</summary>
        public int Stations { get; set; } = 4;

        // HMI to PLC
        public string Station { get; set; } = string.Empty;     // INT: 1..Stations
        public string Start { get; set; } = string.Empty;       // BOOL, rising edge
        public string Stop { get; set; } = string.Empty;        // BOOL, rising edge: end the run now
        public string Reset { get; set; } = string.Empty;       // BOOL, rising edge: clear Done / Failed

        // PLC to HMI
        public string Status { get; set; } = string.Empty;      // ST_NinePointStatus, followed whole

        /// <summary>What a run needs: the station, Start, Stop and the status.</summary>
        public bool CanRun => PlcSymbolMap.Has(Station) && PlcSymbolMap.Has(Start) && PlcSymbolMap.Has(Stop) && PlcSymbolMap.Has(Status);
    }

    /// <summary>
    /// The PLC's Static / Dynamic interface, GVL_StaticDynamic. Start / End / Stop are rising
    /// edges (R_TRIG in the sequences). The positions the cameras move to are the PLC's own
    /// (its recipe rows), so the HMI sends only the mode, the camera and the iteration count.
    /// </summary>
    public sealed class StaticDynamicSymbols
    {
        /// <summary>How many cameras the PLC's sequences serve: CCD 1 .. CCD n (the length of its aRcpGantry / aCncAxis tables).</summary>
        public int Cameras { get; set; } = 2;

        // HMI to PLC
        public string Mode { get; set; } = string.Empty;        // INT: 0 none, 1 static, 2 dynamic
        public string Ccd { get; set; } = string.Empty;         // INT: 1..Cameras
        public string Iteration { get; set; } = string.Empty;   // INT: vision commands per run, 1 or more
        public string Start { get; set; } = string.Empty;       // BOOL, rising edge
        public string End { get; set; } = string.Empty;        // BOOL, rising edge: finish after the running vision command
        public string Stop { get; set; } = string.Empty;        // BOOL, rising edge: abort now

        // PLC to HMI
        public string Busy { get; set; } = string.Empty;        // BOOL
        public string Done { get; set; } = string.Empty;        // BOOL
        public string Error { get; set; } = string.Empty;       // BOOL
        public string Step { get; set; } = string.Empty;        // INT
        public string Count { get; set; } = string.Empty;       // INT: vision commands answered so far
        public string Status { get; set; } = string.Empty;      // STRING(80): CURRENT STATUS
        public string VisionX { get; set; } = string.Empty;     // LREAL
        public string VisionY { get; set; } = string.Empty;     // LREAL
        public string VisionZ { get; set; } = string.Empty;     // LREAL

        /// <summary>What a run needs: the three settings and the three buttons.</summary>
        public bool CanRun => PlcSymbolMap.Has(Mode) && PlcSymbolMap.Has(Ccd) && PlcSymbolMap.Has(Iteration)
            && PlcSymbolMap.Has(Start) && PlcSymbolMap.Has(End) && PlcSymbolMap.Has(Stop);
    }

    /// <summary>
    /// One CCD capture of a repeatability test, read each time <see cref="CaptureCount"/> steps
    /// up. The PLC holds the capture's values until it counts the next one.
    /// </summary>
    public sealed class RepeatabilitySymbols
    {
        /// <summary>UDINT/DINT counted up by the PLC for every capture of a repeatability test.</summary>
        public string CaptureCount { get; set; } = string.Empty;

        /// <summary>INT: the station (1 / 2) whose CCD made the capture. Blank: station 1.</summary>
        public ParameterSymbol Station { get; set; } = new ParameterSymbol();

        /// <summary>LREAL: the capture's X result, mm. Required.</summary>
        public ParameterSymbol X { get; set; } = new ParameterSymbol();

        /// <summary>LREAL: the capture's Y result, mm. Required.</summary>
        public ParameterSymbol Y { get; set; } = new ParameterSymbol();

        /// <summary>STRING: the SN of the unit / UC under the CCD. Blank: Status.UnitDoneSerial is used.</summary>
        public ParameterSymbol Serial { get; set; } = new ParameterSymbol();

        /// <summary>By station number: the gantry name the key starts with ("front", "rear").</summary>
        public Dictionary<string, string> Gantries { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool IsMapped => PlcSymbolMap.Has(CaptureCount) && PlcSymbolMap.Has(X?.Symbol) && PlcSymbolMap.Has(Y?.Symbol);
    }

    /// <summary>
    /// The results of one dispensing pose calibration, read each time <see cref="DoneCount"/>
    /// steps up - the PLC counts it once the flatness and pose routines have all run.
    /// </summary>
    public sealed class PoseCalibrationSymbols
    {
        /// <summary>UDINT/DINT counted up by the PLC when a whole calibration has finished.</summary>
        public string DoneCount { get; set; } = string.Empty;

        /// <summary>
        /// Each result by the key HIVE wants (S3.5 P-12), e.g.
        /// "conveyor_L&amp;front_base_flatness", "conveyor_L&amp;front_dispensing_pose1_C".
        /// </summary>
        public Dictionary<string, ParameterSymbol> Results { get; set; } = new Dictionary<string, ParameterSymbol>(StringComparer.Ordinal);

        public bool IsMapped => PlcSymbolMap.Has(DoneCount)
            && (Results ?? new Dictionary<string, ParameterSymbol>()).Values.Any(r => r != null && PlcSymbolMap.Has(r.Symbol));
    }

    /// <summary>
    /// The teach tables, each ARRAY[1..stations] of a pack_mode 1 record, and the request
    /// that has the PLC store its persistent data.
    /// </summary>
    public sealed class CalibrationTeachSymbols
    {
        public string NinePoint { get; set; } = string.Empty;       // ARRAY OF ST_TeachNinePoint
        public string FiveAxis { get; set; } = string.Empty;        // ARRAY OF ST_TeachFiveAxis
        public string CameraNeedle { get; set; } = string.Empty;    // ARRAY OF ST_TeachCameraNeedle
        public string NeedleModule { get; set; } = string.Empty;    // ARRAY OF ST_TeachNeedleModule

        public string Save { get; set; } = string.Empty;            // BOOL the HMI sets, the PLC clears
        public string SaveBusy { get; set; } = string.Empty;        // BOOL
        public string SaveDone { get; set; } = string.Empty;        // BOOL
        public string SaveError { get; set; } = string.Empty;       // BOOL
        public string SaveErrorId { get; set; } = string.Empty;     // UDINT
    }

    /// <summary>
    /// The CNC channel interface (ST_ChannelData per channel). <see cref="Channel"/> is the
    /// path of one channel with {channel} where its number goes; every member below is
    /// relative to it, with {axis} where an axis number goes.
    /// </summary>
    public sealed class CncSymbols
    {
        /// <summary>For example GVL_Channel_Interface.CNCData.Ch[{channel}].</summary>
        public string Channel { get; set; } = string.Empty;

        /// <summary>How many axes a channel has (the PLC's AXIS_COUNT).</summary>
        public int AxesPerChannel { get; set; } = 7;

        /// <summary>
        /// By HMI channel number: which recipe table (<see cref="RecipeSymbols.Gantry"/> index)
        /// holds the channel's taught positions.
        /// </summary>
        public Dictionary<string, CncChannelSymbols> Channels { get; set; }
            = new Dictionary<string, CncChannelSymbols>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The recipe table of the Pre-Inspection X2 / Z2 positions; 0 = not written. A map
        /// without the property gets 6: the machine's copy of the file is never replaced by the
        /// shipped one.
        /// </summary>
        public int PreInspectionRecipeGantry { get; set; } = 6;

        /// <summary>The same for the Post-Inspection positions.</summary>
        public int PostInspectionRecipeGantry { get; set; } = 7;

        public CncMemberSymbols Members { get; set; } = new CncMemberSymbols();

        /// <summary>
        /// The number of each HMI axis (X1, Y1, Z1, A, R, X2, Z2) inside its channel, 1 to
        /// <see cref="AxesPerChannel"/>: the channel's axis order (the CNC's gruppe[0].achse[n-1]),
        /// which is the PLC's place for it in stAxisCmdStatus[] / stAxisCmd[] and, counted over
        /// both channels, in its list of axis blocks (<see cref="AxisBlockPath"/>).
        /// An axis left out is not offered.
        /// </summary>
        public Dictionary<string, int> AxisIndex { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The column of each HMI axis in the channel's recipe table (FB_Recipe Step[position, column]),
        /// which Load_Pos turns into VE variable (column - 1) * 10 + position for the CNC program.
        /// Empty = <see cref="AxisIndex"/>.
        /// </summary>
        public Dictionary<string, int> RecipeColumn { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The name of each HMI axis in a G-code block (the channel's gruppe[0].achse[n].bezeichnung):
        /// the 5 axis settings may name an axis either way.
        /// </summary>
        public Dictionary<string, string> GCodeAxis { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The recipe column of an axis, or 0 when it has none.</summary>
        public int RecipeColumnOf(string axis)
        {
            int column;
            Dictionary<string, int> map = RecipeColumn != null && RecipeColumn.Count > 0 ? RecipeColumn : AxisIndex;
            return map != null && map.TryGetValue(axis ?? string.Empty, out column) && column >= 1 ? column : 0;
        }

        /// <summary>
        /// The speed written beside every taught CNC position. The PLC's FB_Recipe treats a
        /// position with speed 0 as "not taught"; the real feed is in the CNC program.
        /// </summary>
        public double TaughtVelocity { get; set; } = 1.0;

        /// <summary>The members of one ST_PLCOpenAxisCmd (Members.AxisAbsCommand).</summary>
        public CncAxisCommandSymbols AxisCommand { get; set; } = new CncAxisCommandSymbols();

        /// <summary>The PLC's block for one CNC axis (FB_CncSD): enable, jog, move, stop and status of each axis on its own.</summary>
        public CncAxisBlockSymbols AxisBlock { get; set; } = new CncAxisBlockSymbols();

        public bool IsMapped => PlcSymbolMap.Has(Channel);

        /// <summary>
        /// The full path of a member of one channel, or empty when it is not mapped. {axis} takes
        /// <paramref name="axis"/>, {index} takes <paramref name="index"/> (an M-code or VE variable number).
        /// </summary>
        public string PathOf(int channel, string member, int axis = 0, int index = 0)
        {
            if (!PlcSymbolMap.Has(Channel) || !PlcSymbolMap.Has(member))
                return string.Empty;

            return (Channel.Trim() + "." + member.Trim())
                .Replace("{channel}", channel.ToString())
                .Replace("{axis}", axis.ToString())
                .Replace("{index}", index.ToString());
        }

        /// <summary>
        /// A path of <see cref="AxisBlock"/> for one axis, or empty when it is not mapped. {n} is the
        /// axis's place in the PLC's one list of every channel's axes: (channel - 1) * AxesPerChannel + axis.
        /// </summary>
        public string AxisBlockPath(string template, int channel, int axis)
        {
            if (!PlcSymbolMap.Has(template) || channel < 1 || axis < 1 || axis > AxesPerChannel)
                return string.Empty;

            return template.Trim().Replace("{n}", ((channel - 1) * AxesPerChannel + axis).ToString());
        }

        /// <summary>The path of one member of an axis's command struct (<see cref="CncAxisBlockSymbols.Command"/>), or empty.</summary>
        public string AxisCommandPath(string member, int channel, int axis)
        {
            string command = AxisBlockPath(AxisBlock.Command, channel, axis);
            return command.Length > 0 && PlcSymbolMap.Has(member) ? command + "." + member.Trim() : string.Empty;
        }

        public CncChannelSymbols ChannelMap(int channel)
        {
            CncChannelSymbols symbols;
            return Channels != null && Channels.TryGetValue(channel.ToString(), out symbols) ? symbols : null;
        }
    }

    /// <summary>The members of the PLC's ST_PLCOpenAxisCmd.</summary>
    public sealed class CncAxisCommandSymbols
    {
        public string Execute { get; set; } = string.Empty;        // BOOL
        public string Position { get; set; } = string.Empty;       // LREAL
        public string Velocity { get; set; } = string.Empty;       // LREAL
        public string Acceleration { get; set; } = string.Empty;   // LREAL
        public string Deceleration { get; set; } = string.Empty;   // LREAL
        public string Jerk { get; set; } = string.Empty;           // LREAL
    }

    /// <summary>
    /// One CNC axis's own block in the PLC (FB_CncSD in MAIN.cnccall, FB_CncMapping). {n} is the
    /// axis's place in the PLC's list of all CNC axes (<see cref="CncSymbols.AxisBlockPath"/>); the
    /// members are relative to <see cref="Command"/> (CNC_HMI). The PLC takes them, stop apart,
    /// only while the axis's module is in MANUAL, and clears every bit but the two jog bits itself.
    /// </summary>
    public sealed class CncAxisBlockSymbols
    {
        public string Command { get; set; } = string.Empty;            // CNC_HMI, with {n}
        public string Status { get; set; } = string.Empty;             // CNC_SD_HMI_DISPLAY, with {n} (HmiDisplay\CNC_SD_HMI_DISPLAY)
        public string AlarmActive { get; set; } = string.Empty;        // BOOL, with {n}: the block has an alarm, until the machine's RESET

        public string Enable { get; set; } = string.Empty;             // BOOL: this axis on
        public string Disable { get; set; } = string.Empty;            // BOOL: this axis off
        public string ClearError { get; set; } = string.Empty;         // BOOL
        public string Stop { get; set; } = string.Empty;               // BOOL: ends the block's own move, taken in every mode

        public string JogForward { get; set; } = string.Empty;         // BOOL, held; the PLC never clears it
        public string JogBackward { get; set; } = string.Empty;        // BOOL, held; the PLC never clears it
        public string JogVelocity { get; set; } = string.Empty;        // LREAL, mm/s
        public string JogMode { get; set; } = string.Empty;            // UINT: 1 rapid, 2 velocity, 3 inching
        public string JogIncrement { get; set; } = string.Empty;       // LREAL, mm

        public string MoveExecute { get; set; } = string.Empty;        // BOOL: absolute move
        public string MovePosition { get; set; } = string.Empty;       // LREAL, mm (axis coordinates)
        public string MoveVelocity { get; set; } = string.Empty;       // LREAL, mm/s
        public string MoveAcceleration { get; set; } = string.Empty;   // LREAL
        public string MoveDeceleration { get; set; } = string.Empty;   // LREAL

        public bool IsMapped => PlcSymbolMap.Has(Command) && PlcSymbolMap.Has(Status);

        /// <summary>Every command member by its name in the map.</summary>
        public IEnumerable<KeyValuePair<string, string>> CommandMembers()
        {
            yield return new KeyValuePair<string, string>("Enable", Enable);
            yield return new KeyValuePair<string, string>("Disable", Disable);
            yield return new KeyValuePair<string, string>("ClearError", ClearError);
            yield return new KeyValuePair<string, string>("Stop", Stop);
            yield return new KeyValuePair<string, string>("JogForward", JogForward);
            yield return new KeyValuePair<string, string>("JogBackward", JogBackward);
            yield return new KeyValuePair<string, string>("JogVelocity", JogVelocity);
            yield return new KeyValuePair<string, string>("JogMode", JogMode);
            yield return new KeyValuePair<string, string>("JogIncrement", JogIncrement);
            yield return new KeyValuePair<string, string>("MoveExecute", MoveExecute);
            yield return new KeyValuePair<string, string>("MovePosition", MovePosition);
            yield return new KeyValuePair<string, string>("MoveVelocity", MoveVelocity);
            yield return new KeyValuePair<string, string>("MoveAcceleration", MoveAcceleration);
            yield return new KeyValuePair<string, string>("MoveDeceleration", MoveDeceleration);
        }
    }

    public sealed class CncChannelSymbols
    {
        /// <summary>The channel's number in the PLC interface.</summary>
        public int PlcChannel { get; set; }

        /// <summary>Index of the FB_Recipe that holds this channel's positions; 0 = not written.</summary>
        public int RecipeGantry { get; set; }
    }

    /// <summary>Members of one channel's interface struct.</summary>
    public sealed class CncMemberSymbols
    {
        // HMI to PLC
        public string JogModeRequest { get; set; } = string.Empty;      // BOOL, rising edge selects jog (manual) mode
        public string Reset { get; set; } = string.Empty;               // BOOL, rising edge

        // HMI to PLC: MDI mode and its block (the CNC tab's mode drop-down), cycle start / stop
        public string MdiModeRequest { get; set; } = string.Empty;      // BOOL, rising edge selects MDI mode
        public string MdiProgram { get; set; } = string.Empty;          // STRING(299): the G-code block
        public string CycleStart { get; set; } = string.Empty;          // BOOL, rising edge starts the block
        public string CycleStop { get; set; } = string.Empty;           // BOOL, rising edge

        // HMI to PLC: Auto mode: the channel runs the .nc program in ProgramPath; the single-axis moves need the mode too
        public string AutoModeRequest { get; set; } = string.Empty;     // BOOL, rising edge selects Auto mode
        public string ProgramPath { get; set; } = string.Empty;         // STRING(299): the program to run

        // HMI to PLC: the rest of ST_UI_To_PLC (Setting > CNC)
        public string ReferenceModeRequest { get; set; } = string.Empty; // BOOL, rising edge selects reference (homing) mode
        public string FeedOverride { get; set; } = string.Empty;        // UINT, 0..100 %
        public string MCodeAck { get; set; } = string.Empty;            // BOOL, with {index} = the M-code
        public string VeVariable { get; set; } = string.Empty;          // LREAL, with {index} = the VE variable
        public string AxisAbsCommand { get; set; } = string.Empty;      // ST_PLCOpenAxisCmd, with {axis}
        public string AxisSetReference { get; set; } = string.Empty;    // BOOL, with {axis}; MDI mode only
        public string AxisClearReference { get; set; } = string.Empty;  // BOOL, with {axis}; MDI mode only

        // PLC to HMI: the whole ST_PLC_To_UI, one subscription per channel (HmiDisplay\ST_PLC_To_UI)
        public string Status { get; set; } = string.Empty;

        // PLC to HMI
        public string AutoModeActive { get; set; } = string.Empty;      // BOOL
        public string MdiModeActive { get; set; } = string.Empty;       // BOOL
        public string JogModeActive { get; set; } = string.Empty;       // BOOL
        public string ErrorState { get; set; } = string.Empty;          // BOOL
        public string CycleRunning { get; set; } = string.Empty;        // BOOL
        public string AxisActualPosition { get; set; } = string.Empty;  // REAL, with {axis}
        public string AxisEnabled { get; set; } = string.Empty;         // BOOL, with {axis}
        public string AxisHomed { get; set; } = string.Empty;           // BOOL, with {axis}
        public string AxisMoving { get; set; } = string.Empty;          // BOOL, with {axis}
        public string AxisError { get; set; } = string.Empty;           // BOOL, with {axis}
    }

    public sealed class ProcessSymbols
    {
        /// <summary>INT the HMI writes: 0 none, rising with the glue / nozzle warning level.</summary>
        public string GlueAlertLevel { get; set; } = string.Empty;

        /// <summary>BOOL the HMI writes to silence the glue warning buzzer.</summary>
        public string GlueBuzzerMute { get; set; } = string.Empty;

        /// <summary>BOOL the HMI holds TRUE to stop dispensing after a short picture count.</summary>
        public string PictureDispensingStop { get; set; } = string.Empty;

        /// <summary>
        /// BOOL the HMI holds TRUE while HIVE is in a downtime the HMI raised itself (hash key
        /// error, HIVE upload not confirmed): the PLC finishes the unit in process and stops.
        /// </summary>
        public string HmiStopRequest { get; set; } = string.Empty;

        /// <summary>
        /// BOOL the HMI pulses when HIVE failed a unit or did not confirm it (S12): the unit
        /// must not go to the next station, the PLC diverts it to the NG conveyor.
        /// </summary>
        public string UnitUploadNg { get; set; } = string.Empty;

        /// <summary>STRING the HMI writes before the pulse: the serial number of that unit. Optional.</summary>
        public string UnitUploadNgSerial { get; set; } = string.Empty;

        /// <summary>BOOL the HMI holds TRUE while an early-warning pop-up is open (S17): tower light red.</summary>
        public string EarlyWarningLamp { get; set; } = string.Empty;

        /// <summary>BOOL the HMI holds TRUE while that pop-up is open and not muted: buzzer 2 s on / 1 s off, timed by the PLC.</summary>
        public string EarlyWarningBuzzer { get; set; } = string.Empty;

        /// <summary>BOOL the HMI pulses at a unit's first NG (T6): the PLC sounds the buzzer, the machine goes on.</summary>
        public string NgWarningBuzzer { get; set; } = string.Empty;
    }

    public sealed class DeviceSymbols
    {
        /// <summary>
        /// The PLC type of each device kind's HMI display struct (Servo, IoStepper, Cylinder,
        /// Vacuum, Vision, Scanner). The C# struct of the same name in
        /// Services\Twincat\HmiDisplay reads it.
        /// </summary>
        public Dictionary<string, string> HmiDisplayTypes { get; set; }
            = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string HmiDisplayType(string kind)
        {
            string type;
            return HmiDisplayTypes != null && HmiDisplayTypes.TryGetValue(kind, out type) ? PlcSymbolMap.Of(type) : string.Empty;
        }

        /// <summary>The I/O stepper block's members the library has no command for (the Stepper tab's Enable switch).</summary>
        public IoStepperSymbols IoStepper { get; set; } = new IoStepperSymbols();
    }

    /// <summary>
    /// Members of an I/O stepper's block (stepperdata[Id], ST_STEPPER), relative to it: the
    /// adapter puts the block path the library gives in front. Not looked up by
    /// <see cref="PlcSymbolCheck"/>, as they are not whole names.
    /// </summary>
    public sealed class IoStepperSymbols
    {
        /// <summary>BOOL held TRUE to enable the stepper for manual use (FB_StepperSD latches it).</summary>
        public string Enable { get; set; } = string.Empty;

        /// <summary>BOOL held TRUE to disable it; the PLC clears Enable every scan while it is TRUE.</summary>
        public string Disable { get; set; } = string.Empty;
    }

    /// <summary>A PLC variable with its type: LREAL, REAL, DINT, INT, UDINT, UINT, BOOL or TIME.</summary>
    public sealed class ParameterSymbol
    {
        public string Symbol { get; set; } = string.Empty;

        public string Type { get; set; } = "LREAL";
    }
}
