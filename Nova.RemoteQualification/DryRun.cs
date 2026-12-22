using System;
using System.Collections.Generic;
using Teal.Library.Log;

namespace Nova.RemoteQualification
{
    // REMOTE QUALIFICATION, IN SHORT
    //
    // The machine runs 24 hours without product. The software writes a log of it, the log is
    // sent to ICT, and ICT decides whether the machine passes.
    //
    // This project has three files:
    //   DryRun.cs             the 24-hour run: start, unit entered, unit finished, state changed
    //   QualificationLog.cs   writes the log files that are sent to ICT
    //   QualificationDlls.cs  calls the two DLLs of ICT that give the test serial numbers and ids
    //
    // What happens for one unit:
    //   1. The PLC says a unit entered   -> UnitEntered  : UUID.dll gives its serial number and input time.
    //   2. The PLC logs a DryRun row     -> UnitFinished : the output time and cycle times are added.
    //   3. HIVE makes its message of it  -> QualificationLog.SaveUnit writes one line in the log.
    //
    // Rules: ICT's "Remote Qualification Quick Start Guide" V11.

    /// <summary>One unit of the 24-hour dry run.</summary>
    public class DryRunUnit
    {
        // From UUID.dll, when the unit enters.
        public string SerialNumber;
        public DateTime InputTime;
        public string MacAddress;

        // Added when the unit is finished.
        public DateTime OutputTime;
        public double UnitCycleTime;     // unit_ct:   this unit's output time - its input time (s)
        public double OutputCycleTime;   // output_ct: this unit's output time - the output time of the unit before (s)
    }

    /// <summary>The 24-hour dry run. Switched on and off on the Setting page, HIVE Control tab.</summary>
    public static class DryRun
    {
        // ---------- Set once when the software starts (App.xaml.cs) ----------

        /// <summary>The supplier's full English name in capitals (App.config HiveDryRunSiCode).</summary>
        public static string SiCode = "";

        /// <summary>True when PlcSymbols.json names the PLC's unit-entered signal (Status.UnitEntered).</summary>
        public static bool PlcReportsUnitEntered;

        /// <summary>True when PlcSymbols.json names the PLC's DryRun custom log (CustomLog.Logs.DryRun).</summary>
        public static bool PlcSendsDryRunLog;

        // ---------- The run ----------

        /// <summary>True while the dry run is on. Always off when the software starts.</summary>
        public static bool IsOn { get; private set; }

        // The units inside the machine now. The first one in is the first one out.
        private static readonly Queue<DryRunUnit> UnitsInside = new Queue<DryRunUnit>();

        private static DateTime? _lastOutputTime;

        // The PLC signals arrive at the same time on different threads: one at a time, please.
        private static readonly object OneAtATime = new object();

        /// <summary>Why the dry run cannot be switched on, in words for the operator. Null = it can.</summary>
        public static string WhyItCannotStart()
        {
            if (!PlcReportsUnitEntered)
                return "The PLC does not report units entering the machine (Status.UnitEntered is blank in PlcSymbols.json).";

            if (!PlcSendsDryRunLog)
                return "The PLC's DryRun log is not connected (CustomLog.Logs.DryRun is blank in PlcSymbols.json).";

            if (string.IsNullOrWhiteSpace(SiCode))
                return "The SI code is not set (HiveDryRunSiCode in App.config: the supplier's full English name in capitals).";

            return QualificationDlls.WhyTheyCannotBeUsed();
        }

        /// <summary>Switches the dry run on. Do this while the machine is empty.</summary>
        public static void Start()
        {
            lock (OneAtATime)
            {
                UnitsInside.Clear();
                _lastOutputTime = null;
                IsOn = true;
            }
        }

        public static void Stop()
        {
            lock (OneAtATime)
            {
                IsOn = false;
                UnitsInside.Clear();
            }
        }

        /// <summary>A unit entered the machine. UUID.dll must be called now: its input time is the time of the call.</summary>
        public static void UnitEntered(int hiveState, int previousHiveState)
        {
            lock (OneAtATime)
            {
                if (!IsOn)
                    return;

                DryRunUnit unit = null;
                try
                {
                    unit = QualificationDlls.GetUnit(SiCode, hiveState, previousHiveState);
                }
                catch (Exception ex)
                {
                    LogProblem("UUID.dll gave no serial number, so this unit will not be in the log: " + ex.Message);
                }

                // Also added when it failed (null), so the units behind it keep their own numbers.
                UnitsInside.Enqueue(unit);
            }
        }

        /// <summary>A unit is finished. Gives its numbers and times, or null when it cannot be reported.</summary>
        public static DryRunUnit UnitFinished()
        {
            DateTime now = DateTime.Now;

            lock (OneAtATime)
            {
                if (!IsOn)
                    return null;

                if (UnitsInside.Count == 0)
                {
                    LogProblem("A unit finished, but the PLC never reported that it entered. It is not in the log.");
                    return null;
                }

                DateTime? outputTimeBefore = _lastOutputTime;
                _lastOutputTime = now;

                DryRunUnit unit = UnitsInside.Dequeue();
                if (unit == null)
                    return null;   // UUID.dll failed for it; already logged

                unit.OutputTime = now;
                unit.UnitCycleTime = Seconds(unit.InputTime, now);
                unit.OutputCycleTime = outputTimeBefore == null ? 0 : Math.Min(3600, Seconds(outputTimeBefore.Value, now));
                return unit;
            }
        }

        /// <summary>
        /// The HIVE state changed. Gives the id and time UMSID.dll makes for the change, or null
        /// when the dry run is off or the DLL failed.
        /// </summary>
        public static StateId StateChanged(int hiveState, int previousHiveState)
        {
            lock (OneAtATime)
            {
                if (!IsOn)
                    return null;

                try
                {
                    return QualificationDlls.GetStateId(SiCode, hiveState, previousHiveState);
                }
                catch (Exception ex)
                {
                    LogProblem("UMSID.dll gave no id for this state change: " + ex.Message);
                    return null;
                }
            }
        }

        private static double Seconds(DateTime from, DateTime to)
        {
            return Math.Round((to - from).TotalSeconds, 2);
        }

        private static void LogProblem(string text)
        {
            Logger.WriteLog(LogType.Error, "RemoteQualification", "DryRun", "[Error/Alert] 24-hour dry run: " + text, "");
        }
    }
}
