using System.Runtime.InteropServices;

namespace Nova.Wpf.App.Services.Twincat.HmiDisplay
{
    /// <summary>
    /// The PLC's ST_PLC_To_UI (GVL_Channel_Interface.CNCData.CNC_Ch[n].PlcToUi), field for field:
    /// what one CNC channel reports to the HMI. Subscribed whole, while the CNC tab or a 5 axis
    /// move needs it.
    /// </summary>
    /// <remarks>
    /// Laid out as TwinCAT lays it out (each field aligned to its own size): 1488 bytes with
    /// AXIS_COUNT = 7, M-codes 31..99 and VE variables 1..100 (CNC_Config). A change to the PLC
    /// struct or to those constants must be made here too; a size that no longer matches is
    /// reported and the CNC tab shows no status.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct ST_PLC_To_UI
    {
        public const int AxisCount = 7;
        public const int MCodeFirst = 31;
        public const int MCodeCount = 69;
        public const int VeFirst = 1;
        public const int VeCount = 100;

        [MarshalAs(UnmanagedType.I1)] public bool bReadyState;
        [MarshalAs(UnmanagedType.I1)] public bool bCyclehold;
        [MarshalAs(UnmanagedType.I1)] public bool bReseting;
        [MarshalAs(UnmanagedType.I1)] public bool bCycleRunning;
        [MarshalAs(UnmanagedType.I1)] public bool bErrorState;
        [MarshalAs(UnmanagedType.I1)] public bool bAutoModeEnabled;
        [MarshalAs(UnmanagedType.I1)] public bool bMDIModeEnabled;
        [MarshalAs(UnmanagedType.I1)] public bool bJogModeEnabled;
        [MarshalAs(UnmanagedType.I1)] public bool bReferenceModeEnabled;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MCodeCount, ArraySubType = UnmanagedType.I1)] public bool[] MCodeOn;
        public float nPrgFeedRate;
        public float nActFeedRate;
        public int nStopCondition;
        [MarshalAs(UnmanagedType.I1)] public bool bErrorOccured;
        [MarshalAs(UnmanagedType.I1)] public bool bWaitingForContinue;
        [MarshalAs(UnmanagedType.I1)] public bool bWaitingForTechFnAck;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 81)] public string sCNCProgramFileNameRunning;
        [MarshalAs(UnmanagedType.I1)] public bool bMeasurementRunning;
        [MarshalAs(UnmanagedType.I1)] public bool bFeedHold;
        [MarshalAs(UnmanagedType.I1)] public bool bSingleBlock;
        [MarshalAs(UnmanagedType.I1)] public bool bOptionalStop;
        [MarshalAs(UnmanagedType.I1)] public bool bResumeMotion;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = AxisCount)] public ST_AxisStatusData[] stAxisCmdStatus;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = VeCount)] public double[] stVEVar;
    }

    /// <summary>The PLC's ST_AxisStatusData: 72 bytes.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct ST_AxisStatusData
    {
        public float rCmdVelo;
        public float rActVelo;
        public float rCmdPosPCS;
        public float rActPosPCS;
        public float rTargetPosPCS;
        public float rDisToGoPosPCS;
        public float rCmdPosACS;
        public float rActPosACS;
        public float rTargetPosACS;
        public ushort nState;
        [MarshalAs(UnmanagedType.I1)] public bool bHomingDone;
        public float rPosLag;
        [MarshalAs(UnmanagedType.I1)] public bool bInPosWindow;
        [MarshalAs(UnmanagedType.I1)] public bool bInPos;
        [MarshalAs(UnmanagedType.I1)] public bool bMoving;
        [MarshalAs(UnmanagedType.I1)] public bool bEnabled;
        [MarshalAs(UnmanagedType.I1)] public bool bError;
        public ST_PLCOpenAxisCmdStatus stAbsCmdStatus;
        public ST_PLCOpenAxisCmdStatus stRelCmdStatus;
        [MarshalAs(UnmanagedType.I1)] public bool bReferenceDone;
        public double bPostitionOffset;
    }

    /// <summary>The PLC's ST_PLCOpenAxisCmdStatus: 6 bytes.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct ST_PLCOpenAxisCmdStatus
    {
        [MarshalAs(UnmanagedType.I1)] public bool bDone;
        [MarshalAs(UnmanagedType.I1)] public bool bCommandAborted;
        [MarshalAs(UnmanagedType.I1)] public bool bError;
        public ushort nErrorID;
    }
}
