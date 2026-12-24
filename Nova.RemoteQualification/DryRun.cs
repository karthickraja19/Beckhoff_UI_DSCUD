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

        /// <summary>
        /// True when PlcSymbols.json names the PLC's counter of units entering (Status.UnitEntered,
        /// with Status.UnitEnteredIsCounter true).
        /// </summary>
        public static bool PlcCountsUnitsEntering;

        /// <summary>True when PlcSymbols.json names the PLC's DryRun custom log (CustomLog.Logs.DryRun).</summary>
        public static bool PlcSendsDryRunLog;

        // Fixed values for now, until the PLC's DryRun log gives them. Blank = left empty in the log.

        /// <summary>fixture_id of every unit (App.config DryRunFixtureId).</summary>
        public static string FixedFixtureId = "";

        /// <summary>failure_code of a failed unit (App.config DryRunFailureCode). A passed unit is always "NA".</summary>
        public static string FixedFailureCode = "";

        // ---------- The run ----------

        /// <summary>True while the dry run is on. Always off when the software starts.</summary>
        public static bool IsOn { get; private set; }

        // The units inside the machine now, each under the number the PLC gave it when it entered.
        // They may come out in any order: the PLC sends the same number when the unit is finished.
        private static readonly Dictionary<int, DryRunUnit> UnitsInside = new Dictionary<int, DryRunUnit>();

        private static DateTime? _lastOutputTime;

        // The PLC signals arrive at the same time on different threads: one at a time, please.
        private static readonly object OneAtATime = new object();

        /// <summary>Why the dry run cannot be switched on, in words for the operator. Null = it can.</summary>
        public static string WhyItCannotStart()
        {
            if (!PlcCountsUnitsEntering)
                return "The PLC does not count the units entering the machine (PlcSymbols.json: Status.UnitEntered must name the counter and Status.UnitEnteredIsCounter must be true).";

            if (!PlcSendsDryRunLog)
                return "The PLC's DryRun log is not connected (CustomLog.Logs.DryRun is blank in PlcSymbols.json).";

            if (string.IsNullOrWhiteSpace(SiCode))
                return "The SI code is not set (HiveDryRunSiCode in App.config: the supplier's full English name in capitals).";

            return QualificationDlls.WhyTheyCannotBeUsed();
        }

        /// <summary>Switches the dry run on. Do this while the machine is empty.</summary>
        public static void Start()
        {
            QualificationLog.ReadDummyValues();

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

        /// <summary>
        /// A unit entered the machine; number is the PLC's counter (Scanning_Dry.i).
        /// UUID.dll must be called now: its input time is the time of the call.
        /// </summary>
        public static void UnitEntered(int number, int hiveState, int previousHiveState)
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

                // A number seen before (the PLC was restarted and counts from 1 again) is replaced.
                UnitsInside[number] = unit;
            }
        }

        /// <summary>
        /// A unit is finished. Its barcode ends with the number it got when it entered ("Trai1 : 7").
        /// Gives its serial number and times, or null when it cannot be reported.
        /// </summary>
        public static DryRunUnit UnitFinished(string barcode)
        {
            DateTime now = DateTime.Now;

            lock (OneAtATime)
            {
                if (!IsOn)
                    return null;

                DateTime? outputTimeBefore = _lastOutputTime;
                _lastOutputTime = now;

                int number = NumberIn(barcode);
                if (!UnitsInside.TryGetValue(number, out DryRunUnit unit))
                {
                    LogProblem("The unit with barcode \"" + barcode + "\" finished, but no unit with that number entered. It is not in the log.");
                    return null;
                }
                    
                UnitsInside.Remove(number);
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

        /// <summary>"Trai1 : 7" gives 7: the number after the last colon. -1 when there is none.</summary>
        private static int NumberIn(string barcode)
        {
            string text = barcode ?? "";
            string end = text.Substring(text.LastIndexOf(':') + 1);
            return int.TryParse(end, out int number) ? number : -1;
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
