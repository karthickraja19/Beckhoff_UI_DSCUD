using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using NLog;

namespace Teal.Library.Log
{
    /// <summary>
    /// Application-wide logging helpers: error, alarm, machine and cycle time logs,
    /// plus the on-screen log queue. For model-based CSV logs use <see cref="CustomLog{T}"/>.
    /// </summary>
    public static class Logger
    {
        public static ConcurrentQueue<string> logQueue = new ConcurrentQueue<string>();

        /// <summary>
        /// Writes one line to the log chosen by <paramref name="logType"/> and, unless it is an
        /// AlarmError, adds it to the on-screen log queue. errorTime and classFilePath are not
        /// used. The calling method and line number are filled in automatically.
        /// </summary>
        public static void WriteLog(
            LogType logType,
            string moduleName = "",
            string stationName = "",
            string message = "",
            string errorMessage = "",
            DateTime? errorTime = null,
            [CallerMemberName] string functionName = "",
            [CallerFilePath] string classFilePath = "",
            [CallerLineNumber] int lineNo = 0)
        {
            try
            {
                var logger = LogManager.GetLogger(GetLoggerName(logType));

                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string machineName = FormatLogField(GlobalDiagnosticsContext.Get("MachineName"));
                string shiftName = FormatLogField(GlobalDiagnosticsContext.Get("ShiftName"));

                moduleName = FormatLogField(moduleName);
                stationName = FormatLogField(stationName);
                functionName = FormatLogField(functionName);
                message = FormatLogField(message);
                errorMessage = FormatLogField(errorMessage);

                string logMessage;
                if (logType == LogType.AlarmError)
                {
                    logMessage = $"{stationName},{errorMessage},{now},{shiftName},";
                }
                else
                {
                    logMessage =
                        $"{now},{logType},{moduleName},{functionName},{stationName}," +
                        $"{message},{errorMessage},{lineNo},{machineName}";

                    AddTotheArrayList(
                        $"{now}|{logType}|{moduleName}|{stationName}|{functionName}|" +
                        $"{lineNo}|{message}|{errorMessage}|{machineName}");
                }

                logger.Log(MapLogType(logType), logMessage);
            }
            catch (Exception ex)
            {
                LogManager.GetLogger("MachineLog").Error($"Logger Failure : {ex}");
            }
        }

        /// <summary>Writes one cycle time line to the CycleTime log. False if it could not be written.</summary>
        public static bool WriteCycleTimeToCSV(string machineMode, string cycleTime)
        {
            try
            {
                var logger = LogManager.GetLogger("CycleTime");

                string shift = FormatLogField(GlobalDiagnosticsContext.Get("ShiftName"));
                string machineName = FormatLogField(GlobalDiagnosticsContext.Get("MachineName"));

                string logData =
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}," +
                    $"{FormatLogField(machineMode)}," +
                    $"{FormatLogField(cycleTime)}," +
                    $"{machineName}," +
                    $"{shift}";

                logger.Info(logData);
                return true;
            }
            catch (Exception ex)
            {
                LogManager.GetLogger("MachineLog").Error($"CycleTime Logger Failure : {ex}");
                return false;
            }
        }

        /// <summary>Adds a line to the on-screen log queue.</summary>
        public static void AddTotheArrayList(string _sloginfo)
        {
            try
            {
                logQueue.Enqueue(_sloginfo);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Adds a line to the on-screen log queue with the current time in front of it.</summary>
        public static void AddRunningLoglist(string list, bool wlog = true)
        {
            AddTotheArrayList("[" + DateTime.Now.ToString() + "] | " + list);
        }

        /// <summary>Picks the NLog logger name for a log type.</summary>
        private static string GetLoggerName(LogType logType)
        {
            switch (logType)
            {
                case LogType.Error: return "ErrorLog";
                case LogType.AlarmError: return "AlarmLog";
                case LogType.RunningLog: return "RunningLogger";
                case LogType.DryRun: return "DryRunLogger";
                case LogType.DummyRun: return "DummyRunLogger";
                case LogType.CycleTime: return "CycleTime";
                case LogType.Cpk: return "CpkLogger";
                case LogType.Grr: return "GRRLogger";
                default: return "MachineLog";   // Info, MachineLog
            }
        }

        /// <summary>Converts our LogType to the matching NLog level.</summary>
        private static LogLevel MapLogType(LogType logType)
        {
            switch (logType)
            {
                case LogType.Error:
                case LogType.AlarmError:
                    return LogLevel.Error;
                default:
                    return LogLevel.Info;
            }
        }

        /// <summary>Makes a value safe for one CSV cell: no line breaks, tabs, commas or double quotes.</summary>
        private static string FormatLogField(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string formatted = value
                .Replace("\r\n", " ")
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Replace("\t", " ")
                .Replace(",", " ")
                .Replace("\"", "'")
                .Trim();

            while (formatted.Contains("  "))
                formatted = formatted.Replace("  ", " ");

            return formatted;
        }
    }
}
