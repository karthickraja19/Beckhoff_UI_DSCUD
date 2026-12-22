using System.Runtime.InteropServices;

namespace Nova.Wpf.App.Services.Twincat.HmiDisplay
{
    /// <summary>
    /// The PLC's CNC_SD_HMI_DISPLAY (MAIN.cnccall.cnc[n].HMI_DISPLAY, FB_CncSD), field for field:
    /// the status of one CNC axis. Positions are mm (deg) in axis coordinates (ACS), velocity mm/s.
    /// </summary>
    /// <remarks>
    /// 48 bytes, each field aligned to its own size as TwinCAT does: 12 BOOLs, INT at 12, UINT at 14,
    /// then the LREALs from 16. A change to the PLC struct must be made here too.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct CNC_SD_HMI_DISPLAY
    {
        /// <summary>The CNC has this axis; every other field is 0 while it is FALSE.</summary>
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_EXISTS;

        /// <summary>The PLC asks the drive to be on. The control loop follows a moment later (PlcToUi ... bEnabled).</summary>
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_ENABLE;
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_DISABLED;
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_ERROR;
        [MarshalAs(UnmanagedType.I1)] public bool bNEG_LMT;
        [MarshalAs(UnmanagedType.I1)] public bool bPOS_LMT;

        /// <summary>The axis has its reference: what a move needs.</summary>
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_REFERENCED;

        /// <summary>FB_CncSD's last "home" move finished. Not the reference.</summary>
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_HOMED;
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_HOME;
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_RUNNING;
        [MarshalAs(UnmanagedType.I1)] public bool bAXIS_IN_POS;

        /// <summary>The channel's manual mode jogs this axis now.</summary>
        [MarshalAs(UnmanagedType.I1)] public bool bJOG_ACTIVE;
        public short nHLI_AXIS_IDX;
        public ushort nLOG_AXIS_NO;
        public double lAXIS_CUR_POS;
        public double lAXIS_TARGET_POS;
        public double lAXIS_FOLLOW_ERR;
        public double lAXIS_CUR_VELOCITY;
    }
}
