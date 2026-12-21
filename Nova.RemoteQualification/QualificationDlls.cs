using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Nova.RemoteQualification
{
    /// <summary>What UMSID.dll gives for one HIVE state change.</summary>
    public class StateId
    {
        public string Id;
        public DateTime Time;
    }

    /// <summary>
    /// Calls the two DLLs of ICT. They lie beside the exe; the build copies them from
    /// References\RemoteQualification. ICT accepts only the newest version.
    ///
    ///   UUID.dll   answers  input_time &amp;&amp; unit_sn &amp;&amp; mac_addr     for one unit
    ///   UMSID.dll  answers  state_change_time &amp;&amp; id              for one state change
    ///
    /// Each call also makes the DLL write files of its own ("Uuid log" and "Umsid log" in the
    /// current folder, C:\systemMod Files and C:\systemLog Files). Leave those alone.
    /// </summary>
    public static class QualificationDlls
    {
        private static readonly Version OldestAccepted = new Version(3, 0, 0, 1);

        [DllImport("UUID.dll")]
        private static extern IntPtr GenerateUuid(IntPtr siCode, int machineState, int previousState);

        [DllImport("UMSID.dll")]
        private static extern IntPtr GenerateUmsid(IntPtr siCode, int machineState, int previousState);

        public static DryRunUnit GetUnit(string siCode, int hiveState, int previousHiveState)
        {
            string[] answer = Call(GenerateUuid, siCode, hiveState, previousHiveState, 3);
            return new DryRunUnit { InputTime = ReadTime(answer[0]), SerialNumber = answer[1], MacAddress = answer[2] };
        }

        public static StateId GetStateId(string siCode, int hiveState, int previousHiveState)
        {
            string[] answer = Call(GenerateUmsid, siCode, hiveState, previousHiveState, 2);
            return new StateId { Time = ReadTime(answer[0]), Id = answer[1] };
        }

        /// <summary>Why the DLLs cannot be used on this PC, in words for the operator. Null = they can.</summary>
        public static string WhyTheyCannotBeUsed()
        {
            if (!Environment.Is64BitProcess)
                return "The remote qualification DLLs are 64 bit and this software is running as 32 bit.";

            string folder = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string dll in new[] { "UUID.dll", "UMSID.dll" })
            {
                string file = Path.Combine(folder, dll);
                if (!File.Exists(file))
                    return dll + " is not beside the software (" + folder + ").";

                FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
                var version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
                if (version < OldestAccepted)
                    return dll + " is version " + version + ", which ICT no longer accepts. Use " + OldestAccepted + " or newer.";
            }

            // UUID.dll takes the MAC address from the network card with this name.
            bool hasHiveCard = NetworkInterface.GetAllNetworkInterfaces()
                .Any(card => string.Equals(card.Name, "HIVE", StringComparison.OrdinalIgnoreCase));
            if (!hasHiveCard)
                return "No network card is named \"HIVE\". Rename the one used for HIVE in Windows (ncpa.cpl), or ICT rejects the data.";

            // The DLLs always write +0800 behind their times, so the PC must be in that time zone.
            if (TimeZoneInfo.Local.GetUtcOffset(DateTime.Now) != TimeSpan.FromHours(8))
                return "The Windows time zone is not UTC+08:00, so the times in the log would not agree. Set it and restart the software.";

            return null;
        }

        /// <summary>Calls a DLL and cuts its answer into its parts, which are separated by "&amp;&amp;".</summary>
        private static string[] Call(Func<IntPtr, int, int, IntPtr> dll, string siCode, int hiveState, int previousHiveState, int partsExpected)
        {
            IntPtr siCodeText = Marshal.StringToHGlobalAnsi(siCode);
            try
            {
                string answer = Marshal.PtrToStringAnsi(dll(siCodeText, hiveState, previousHiveState)) ?? "";
                string[] parts = answer.Split(new[] { "&&" }, StringSplitOptions.None).Select(part => part.Trim()).ToArray();

                if (parts.Length != partsExpected || parts.Any(part => part == ""))
                    throw new InvalidOperationException("unexpected answer \"" + answer + "\"");

                return parts;
            }
            finally
            {
                Marshal.FreeHGlobal(siCodeText);
            }
        }

        /// <summary>
        /// "2025-09-01T09:55:22.406+0800". The time is this PC's own time and the DLL always
        /// writes +0800 behind it, so only the part before the + is read.
        /// </summary>
        private static DateTime ReadTime(string text)
        {
            string time = text.Split('+')[0];
            return DateTime.ParseExact(time, "yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        }
    }
}
