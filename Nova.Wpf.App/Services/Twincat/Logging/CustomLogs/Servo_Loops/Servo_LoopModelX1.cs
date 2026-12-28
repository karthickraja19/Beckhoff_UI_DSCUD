using SkiaSharp;
using System;
using System.Runtime.InteropServices;

namespace Nova.Wpf.App.Services.Twincat.Logging.CustomLogs.Servo_Loops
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
    //TYPE st_servoloop :
    //STRUCT
    //    currenttime : STRING(100);
    //    cycle : INT;
	   // cmd_pos : LREAL;
	   // act_pos : LREAL;
	   // act_vel : LREAL;
	   // act_acc : LREAL;
    //END_STRUCT
    //END_TYPE
    //END_TYPE
    [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Ansi)]
    public struct Servo_LoopModelX1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 101)] public string currenttime;
        public int cycle;
        public double cmd_pos;
        public double act_pos;
        public double act_vel;
        public double act_acc;
    }
}
