using SkiaSharp;
using System.Runtime.InteropServices;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// One row of the Static / Dynamic log: one vision command of a run. The PLC declares it as
    /// <c>ST_SDLog</c> (Calibration\StaticDynamic\ST_SDLog.TcDUT) and FB_SDWork.WriteLog logs it
    /// with <c>MAIN.sdlog.LogRow(ADR(st), SIZEOF(st))</c>.
    ///
    /// The members are the PLC struct's, in the same order; their names are the CSV columns
    /// (the PLC's type prefix left off). Layout rules: see <see cref="ProductionLogModel"/>. The
    /// PLC struct has no pack attribute, so each member is aligned to its own size (Pack = 8).
    /// </summary>
    /// TYPE ST_Dry_Run_Log :
    //STRUCT
    //    S_NO      : DINT ;
	//    Barcode   : STRING(100);
    //    Station   : STRING(100);
    //    CycleTime : LREAL;
	//    Result    : STRING(10);
    //END_STRUCT
    //END_TYPE
        [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Ansi)]
    public struct DryRunLogModel
    {
        public int S_NO;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string Machine_Name;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 101)] public string Barcode;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 101)] public string Station;

        public double CycleTime;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 10)] public string Result;
    }
}
