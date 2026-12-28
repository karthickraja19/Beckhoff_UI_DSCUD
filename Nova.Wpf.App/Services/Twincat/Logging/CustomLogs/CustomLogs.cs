using Nova.Wpf.App.Services.Twincat.Logging.CustomLogs.Servo_Loops;
using System;
using System.Collections.Generic;
using System.Linq;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Every custom log of the HMI, one per kind of data. Anywhere in the HMI:
    /// <code>CustomLogs.Log(model);</code>
    /// finds the log by the model's type and writes the database row and the CSV row,
    /// and the PLC's rows reach the same object through <see cref="PlcCustomLogBridge"/>.
    ///
    /// A NEW KIND OF DATA (calibration, ...) takes five small steps:
    /// 1. a model struct next to <see cref="ProductionLogModel"/>, the same as the PLC struct;
    /// 2. a <c>CustomLog&lt;T&gt;</c> field here and a line in <see cref="All"/>;
    /// 3. a target and a rule in NLog.config (see Docs\TwinCAT_Integration.md, "Custom logs");
    /// 4. for rows from the PLC: an <c>FB_CustomLog</c> instance in MAIN and its symbol
    ///    under "CustomLog" in Data\PlcSymbols.json, with the key used in <see cref="All"/>.
    /// 5. the log's table [CustomLog_{key}], made by hand: Master.DB.Scripts\CustomLogTables.sql.
    /// Saving into it needs no code (<see cref="CustomLogDatabase"/>).
    /// </summary>
    public static class CustomLogs
    {
        /// <summary>The production log: one row per finished unit. NLog.config: logger "ProductionLogger", target "ProductionTarget".</summary>
        public static readonly CustomLog<ProductionLogModel> Production =
            new CustomLog<ProductionLogModel>("ProductionLogger", "ProductionTarget");

        /// <summary>The Static / Dynamic log: one row per vision command. NLog.config: logger "StaticDynamicLogger", target "StaticDynamicTarget".</summary>
        public static readonly CustomLog<StaticDynamicLogModel> StaticDynamic =
            new CustomLog<StaticDynamicLogModel>("StaticDynamicLogger", "StaticDynamicTarget");

        public static readonly CustomLog<FUN_AUX_CNC_model> Fun_CNC_ABS =
            new CustomLog<FUN_AUX_CNC_model>("FUN_AUX_CNC_modellogger", "FUN_AUX_CNC_modeltarget");

        public static readonly CustomLog<DryRunLogModel> DryRun =
            new CustomLog<DryRunLogModel>("DryRunLogger", "DryRuntarget");
        public static readonly CustomLog<Servo_LoopModelX1> Servo_LoopX1 =
            new CustomLog<Servo_LoopModelX1>("Servo_LoopLoggerX1", "Servo_LooptargetX1");
        public static readonly CustomLog<Servo_LoopModelX2> Servo_LoopX2 =
            new CustomLog<Servo_LoopModelX2>("Servo_LoopLoggerX2", "Servo_LooptargetX2");
        public static readonly CustomLog<Servo_LoopModelY1> Servo_LoopY1 =
            new CustomLog<Servo_LoopModelY1>("Servo_LoopLoggerY1", "Servo_LooptargetY1");
        public static readonly CustomLog<Servo_LoopModelY2> Servo_LoopY2 =
            new CustomLog<Servo_LoopModelY2>("Servo_LoopLoggerY2", "Servo_LooptargetY2");
        public static readonly CustomLog<Servo_LoopModelZ1> Servo_LoopZ1 =
            new CustomLog<Servo_LoopModelZ1>("Servo_LoopLoggerZ1", "Servo_LooptargetZ1");
        public static readonly CustomLog<Servo_LoopModelZ2> Servo_LoopZ2 =
            new CustomLog<Servo_LoopModelZ2>("Servo_LoopLoggerZ2", "Servo_LooptargetZ2");
        public static readonly CustomLog<Servo_LoopModelB1> Servo_LoopB1 =
            new CustomLog<Servo_LoopModelB1>("Servo_LoopLoggerB1", "Servo_LooptargetB1");
        public static readonly CustomLog<Servo_LoopModelB2> Servo_LoopB2 =
            new CustomLog<Servo_LoopModelB2>("Servo_LoopLoggerB2", "Servo_LooptargetB2");
        public static readonly CustomLog<Servo_LoopModelC1> Servo_LoopC1 =
            new CustomLog<Servo_LoopModelC1>("Servo_LoopLoggerC1", "Servo_LooptargetC1");
        public static readonly CustomLog<Servo_LoopModelC2> Servo_LoopC2 =
            new CustomLog<Servo_LoopModelC2>("Servo_LoopLoggerC2", "Servo_LooptargetC2");

        /// <summary>The logs by the key PlcSymbols.json "CustomLog.Logs" uses for the PLC block that feeds them.</summary>
        public static IReadOnlyDictionary<string, ICustomLog> All { get; } =
            new Dictionary<string, ICustomLog>(StringComparer.OrdinalIgnoreCase)
            {
                { "Production", Production },
                { "StaticDynamic", StaticDynamic },
                { "Fun_CNC_ABS",Fun_CNC_ABS },
                { "DryRun" , DryRun},
                { "Servo_LoopX1" , Servo_LoopX1},
                { "Servo_LoopX2" , Servo_LoopX2},
                { "Servo_LoopY1" , Servo_LoopY1},
                { "Servo_LoopY2" , Servo_LoopY2},
                { "Servo_LoopZ1" , Servo_LoopZ1},
                { "Servo_LoopZ2" , Servo_LoopZ2},
                { "Servo_LoopB1" , Servo_LoopB1},
                { "Servo_LoopB2" , Servo_LoopB2},
                { "Servo_LoopC1" , Servo_LoopC1},
                { "Servo_LoopC2" , Servo_LoopC2},
            };

        /// <summary>Where <see cref="Log{T}"/> saves its rows, set once at startup; null without a database.</summary>
        public static CustomLogDatabase Database { get; set; }

        /// <summary>
        /// Writes one row from C#: into the log's database table, then its CSV. (A log's own
        /// <c>Log</c>, e.g. <c>CustomLogs.DryRun.Log(model)</c>, writes the CSV only.)
        /// </summary>
        /// <exception cref="ArgumentException">No custom log has this model.</exception>
        public static void Log<T>(T model) where T : struct
        {
            KeyValuePair<string, ICustomLog> log = All.FirstOrDefault(l => l.Value.ModelType == typeof(T));
            if (log.Value == null)
                throw new ArgumentException("No custom log in CustomLogs.All has the model " + typeof(T).Name + ".");

            try
            {
                Database?.Save(log.Key, model);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "CustomLog", log.Key,
                    "a row of the " + log.Key + " log could not be saved in the database, only in its CSV: " + ex.Message, ex.ToString());
            }

            log.Value.LogModel(model);
        }
    }
}
