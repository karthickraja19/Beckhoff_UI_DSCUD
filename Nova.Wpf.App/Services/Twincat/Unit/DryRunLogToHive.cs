using System;
using Nova.Hive;
using Nova.RemoteQualification;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// In the 24-hour dry run, each row of the PLC's DryRun custom log is one finished unit:
    /// it is reported to HIVE, which also writes it into the remote qualification log.
    /// While the dry run is off nothing happens here; the row only goes to its CSV file.
    /// </summary>
    public static class DryRunLogToHive
    {
        public static void RowReceived(DryRunLogModel row, HiveUnitDataBuilder builder, HiveService hive)
        {
            DryRunUnit unit = DryRun.UnitFinished(row.Barcode);
            if (unit == null)
                return;

            string result = (row.Result ?? "").Trim().ToUpperInvariant();
            bool pass = result == "OK" || result == "PASS";

            // The PLC writes Station_A or Station_B: 1 or 2 in the log.
            string name = (row.Station ?? "").Trim().ToUpperInvariant();
            int? station = name == "STATION_A" ? 1 : name == "STATION_B" ? 2 : (int?)null;

            hive.SendUnit(builder.BuildDryRunUnit(unit, pass, station));
        }
    }
}
