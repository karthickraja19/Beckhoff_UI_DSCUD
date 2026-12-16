using System.Runtime.InteropServices;

namespace Teal.Library.Twincat
{
    /// <summary>
    /// The robot's inputs, as the PLC declares them (typeRobotFBHwInputs, Robot{Id}_hw_IO_GVL.hwInputs
    /// AT %I*): the same members in the same order, one byte each. <see cref="TwincatRobot"/> reads
    /// the PLC's bytes at these members' offsets, so a member added to the PLC struct is added
    /// here too. The byte comments are the robot's EtherCAT process image.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct typeRobotFBHwInputs
    {
        [MarshalAs(UnmanagedType.I1)] public bool SO512_READY; // Byte 64.0
        [MarshalAs(UnmanagedType.I1)] public bool SO513_RUNNING; // Byte 64.1
        [MarshalAs(UnmanagedType.I1)] public bool SO514_PAUSED; // Byte 64.2
        [MarshalAs(UnmanagedType.I1)] public bool SO515_SPARE; // Byte 64.3
        [MarshalAs(UnmanagedType.I1)] public bool SO516_ERROR; // Byte 64.4
        [MarshalAs(UnmanagedType.I1)] public bool SO517_ESTOPON; // Byte 64.5
        [MarshalAs(UnmanagedType.I1)] public bool SO518_SAFEGUARD_ON; // Byte 64.6
        [MarshalAs(UnmanagedType.I1)] public bool SO519_SERROR; // Byte 64.7
        [MarshalAs(UnmanagedType.I1)] public bool SO520_MOTOR_ON; // Byte 65.0
        [MarshalAs(UnmanagedType.I1)] public bool SO521_SPARE; // Byte 65.1
        [MarshalAs(UnmanagedType.I1)] public bool SO522_SPARE; // Byte 65.2
        [MarshalAs(UnmanagedType.I1)] public bool SO523_HEARTBEAT_MIRROR; // Byte 65.3
        [MarshalAs(UnmanagedType.I1)] public bool SO524_AUTO_MODE; // Byte 65.4
        [MarshalAs(UnmanagedType.I1)] public bool SO525_TEACH_MODE; // Byte 65.5
        [MarshalAs(UnmanagedType.I1)] public bool SO526_TEST_MODE; // Byte 65.6
        [MarshalAs(UnmanagedType.I1)] public bool SO527_SPARE; // Byte 65.7
        [MarshalAs(UnmanagedType.I1)] public bool SO528_SPARE; // Byte 66.0
        [MarshalAs(UnmanagedType.I1)] public bool SO529_SPARE; // Byte 66.1
        [MarshalAs(UnmanagedType.I1)] public bool SO530_SPARE; // Byte 66.2
        [MarshalAs(UnmanagedType.I1)] public bool SO531_SPARE; // Byte 66.3
        [MarshalAs(UnmanagedType.I1)] public bool SO532_SPARE; // Byte 66.4
        [MarshalAs(UnmanagedType.I1)] public bool SO533_SPARE; // Byte 66.5
        [MarshalAs(UnmanagedType.I1)] public bool SO534_SPARE; // Byte 66.6
        [MarshalAs(UnmanagedType.I1)] public bool SO535_SPARE; // Byte 66.7
        [MarshalAs(UnmanagedType.I1)] public bool SO536_SPARE; // Byte 67.0
        [MarshalAs(UnmanagedType.I1)] public bool SO537_SPARE; // Byte 67.1
        [MarshalAs(UnmanagedType.I1)] public bool SO538_SPARE; // Byte 67.2
        [MarshalAs(UnmanagedType.I1)] public bool SO539_SPARE; // Byte 67.3
        [MarshalAs(UnmanagedType.I1)] public bool SO540_SPARE; // Byte 67.4
        [MarshalAs(UnmanagedType.I1)] public bool SO541_SPARE; // Byte 67.5
        [MarshalAs(UnmanagedType.I1)] public bool SO542_SPARE; // Byte 67.6
        [MarshalAs(UnmanagedType.I1)] public bool SO543_SPARE; // Byte 67.7
        [MarshalAs(UnmanagedType.I1)] public bool SO544_SPARE; // Byte 68.0
        [MarshalAs(UnmanagedType.I1)] public bool SO545_SPARE; // Byte 68.1
        [MarshalAs(UnmanagedType.I1)] public bool SO546_SPARE; // Byte 68.2
        [MarshalAs(UnmanagedType.I1)] public bool SO547_SPARE; // Byte 68.3
        [MarshalAs(UnmanagedType.I1)] public bool SO548_SPARE; // Byte 68.4
        [MarshalAs(UnmanagedType.I1)] public bool SO549_SPARE; // Byte 68.5
        [MarshalAs(UnmanagedType.I1)] public bool SO550_SPARE; // Byte 68.6
        [MarshalAs(UnmanagedType.I1)] public bool SO551_SPARE; // Byte 68.7
        [MarshalAs(UnmanagedType.I1)] public bool SO552_SPARE; // Byte 69.0
        [MarshalAs(UnmanagedType.I1)] public bool SO553_SPARE; // Byte 69.1
        [MarshalAs(UnmanagedType.I1)] public bool SO554_SPARE; // Byte 69.2
        [MarshalAs(UnmanagedType.I1)] public bool SO555_SPARE; // Byte 69.3
        [MarshalAs(UnmanagedType.I1)] public bool SO556_SPARE; // Byte 69.4
        [MarshalAs(UnmanagedType.I1)] public bool SO557_SPARE; // Byte 69.5
        [MarshalAs(UnmanagedType.I1)] public bool SO558_SPARE; // Byte 69.6
        [MarshalAs(UnmanagedType.I1)] public bool SO559_SPARE; // Byte 69.7
        public byte GOB70_PLC_MODE_MIRROR; // Byte 70 (70.0 - 70.7)
        public byte GOB71_VARIANT_NUM_MIRROR; // Byte 71 (71.0 - 71.7)
        public byte GOB72_SPARE; // Byte 72 (72.0 - 72.7)
        public byte GOB73_SPARE; // Byte 73 (73.0 - 73.7)
        public byte GOB74_SPARE; // Byte 74 (74.0 - 74.7)
        public byte GOB75_SPARE; // Byte 75 (75.0 - 75.7)
        public byte GOB76_SPARE; // Byte 76 (76.0 - 76.7)
        public byte GOB77_SPARE; // Byte 77 (77.0 - 77.7)
        public byte GOB78_SPARE; // Byte 78 (78.0 - 78.7)
        public byte GOB79_SPARE; // Byte 79 (79.0 - 79.7)
        public byte GOW40_AUTO_STATUS_NUM_BYTE1; // Byte 80-81 (80.0 - 81.7) B1
        public byte GOW40_AUTO_STATUS_NUM_BYTE2; // Byte 80-81 (80.0 - 81.7) B2
        public byte GOW41_SYSTEM_ERROR_NUM_BYTE1; // Byte 82-83 (82.0 - 83.7) B1
        public byte GOW41_SYSTEM_ERROR_NUM_BYTE2; // Byte 82-83 (82.0 - 83.7) B2
        public byte GOW42_PROCESS_ERROR_NUM_BYTE1; // Byte 84-85 (84.0 - 85.7) B1
        public byte GOW42_PROCESS_ERROR_NUM_BYTE2; // Byte 84-85 (84.0 - 85.7) B2
        public byte GOW43_SPARE_BYTE1; // Byte 86-87 (86.0 - 87.7) B1
        public byte GOW43_SPARE_BYTE2; // Byte 86-87 (86.0 - 87.7) B2
        public byte GOW44_SPARE_BYTE1; // Byte 88-89 (88.0 - 89.7) B1
        public byte GOW44_SPARE_BYTE2; // Byte 88-89 (88.0 - 89.7) B2
        [MarshalAs(UnmanagedType.I1)] public bool PO720_SPARE; // Byte 90.0
        [MarshalAs(UnmanagedType.I1)] public bool PO721_SPARE; // Byte 90.1
        [MarshalAs(UnmanagedType.I1)] public bool PO722_SPARE; // Byte 90.2
        [MarshalAs(UnmanagedType.I1)] public bool PO723_SPARE; // Byte 90.3
        [MarshalAs(UnmanagedType.I1)] public bool PO724_SPARE; // Byte 90.4
        [MarshalAs(UnmanagedType.I1)] public bool PO725_SPARE; // Byte 90.5
        [MarshalAs(UnmanagedType.I1)] public bool PO726_SPARE; // Byte 90.6
        [MarshalAs(UnmanagedType.I1)] public bool PO727_SPARE; // Byte 90.7
        [MarshalAs(UnmanagedType.I1)] public bool PO728_GRIPPER_OPEN; // Byte 91.0
        [MarshalAs(UnmanagedType.I1)] public bool PO729_GRIPPER_CLOSE; // Byte 91.1
        [MarshalAs(UnmanagedType.I1)] public bool PO730_CCD_TRIGGER_READY; // Byte 91.2
        [MarshalAs(UnmanagedType.I1)] public bool PO731_SPARE; // Byte 91.3
        [MarshalAs(UnmanagedType.I1)] public bool PO732_SPARE; // Byte 91.4
        [MarshalAs(UnmanagedType.I1)] public bool PO733_SPARE; // Byte 91.5
        [MarshalAs(UnmanagedType.I1)] public bool PO734_SPARE; // Byte 91.6
        [MarshalAs(UnmanagedType.I1)] public bool PO735_SPARE; // Byte 91.7
        [MarshalAs(UnmanagedType.I1)] public bool PO736_SPARE; // Byte 92.0
        [MarshalAs(UnmanagedType.I1)] public bool PO737_DRY_RUN_ACK; // Byte 92.1
        [MarshalAs(UnmanagedType.I1)] public bool PO738_RESET_ALL_ACK; // Byte 92.2
        [MarshalAs(UnmanagedType.I1)] public bool PO739_END_OF_CYCLE_RUN; // Byte 92.3
        [MarshalAs(UnmanagedType.I1)] public bool PO740_CALIBRATION_MODE; // Byte 92.4
        [MarshalAs(UnmanagedType.I1)] public bool PO741_SYSTEM_BGLOGIC_RUN; // Byte 92.5
        [MarshalAs(UnmanagedType.I1)] public bool PO742_PROCESS_BGLOGIC_RUN; // Byte 92.6
        [MarshalAs(UnmanagedType.I1)] public bool PO743_SPARE; // Byte 92.7
        [MarshalAs(UnmanagedType.I1)] public bool PO744_SPARE; // Byte 93.0
        [MarshalAs(UnmanagedType.I1)] public bool PO745_SPARE; // Byte 93.1
        [MarshalAs(UnmanagedType.I1)] public bool PO746_END_OF_CYCLE_CMPLT; // Byte 93.2
        [MarshalAs(UnmanagedType.I1)] public bool PO747_PROCESS_ERROR; // Byte 93.3
        [MarshalAs(UnmanagedType.I1)] public bool PO748_SPARE; // Byte 93.4
        [MarshalAs(UnmanagedType.I1)] public bool PO749_SPARE; // Byte 93.5
        [MarshalAs(UnmanagedType.I1)] public bool PO750_SPARE; // Byte 93.6
        [MarshalAs(UnmanagedType.I1)] public bool PO751_SPARE; // Byte 93.7
        [MarshalAs(UnmanagedType.I1)] public bool PO752_IN_HOME; // Byte 94.0
        [MarshalAs(UnmanagedType.I1)] public bool PO753_IN_PICK_ZONE_1; // Byte 94.1
        [MarshalAs(UnmanagedType.I1)] public bool PO754_IN_BTM_CCD_ZONE_2; // Byte 94.2
        [MarshalAs(UnmanagedType.I1)] public bool PO755_IN_PLACE_ZONE_3; // Byte 94.3
        [MarshalAs(UnmanagedType.I1)] public bool PO756_IN_ZONE_4; // Byte 94.4
        [MarshalAs(UnmanagedType.I1)] public bool PO757_IN_ZONE_5; // Byte 94.5
        [MarshalAs(UnmanagedType.I1)] public bool PO758_IN_ZONE_6; // Byte 94.6
        [MarshalAs(UnmanagedType.I1)] public bool PO759_IN_ZONE_7; // Byte 94.7
        [MarshalAs(UnmanagedType.I1)] public bool PO760_IN_ZONE_8; // Byte 95.0
        [MarshalAs(UnmanagedType.I1)] public bool PO761_IN_ZONE_9; // Byte 95.1
        [MarshalAs(UnmanagedType.I1)] public bool PO762_IN_ZONE_10; // Byte 95.2
        [MarshalAs(UnmanagedType.I1)] public bool PO763_IN_ZONE_11; // Byte 95.3
        [MarshalAs(UnmanagedType.I1)] public bool PO764_IN_ZONE_12; // Byte 95.4
        [MarshalAs(UnmanagedType.I1)] public bool PO765_IN_ZONE_13; // Byte 95.5
        [MarshalAs(UnmanagedType.I1)] public bool PO766_IN_ZONE_14; // Byte 95.6
        [MarshalAs(UnmanagedType.I1)] public bool PO767_IN_ZONE_15; // Byte 95.7
        public byte GOB96_SEQ_NUM_MIRROR; // Byte 96 (96.0 - 96.7)
        public byte GOB97_STACKER_NUM_MIRROR; // Byte 97 (97.0 - 97.7)
        public byte GOB98_BLISTER_NUM_MIRROR; // Byte 98 (98.0 - 98.7)
        public byte GOB99_SYSTEM_STATUS_NUM_MIRROR; // Byte 99 (99.0 - 99.7)
        public byte GOB100_CALIBRATION_NUM_MIRROR; // Byte 100 (100.0 - 100.7)
        public byte GOB101_ROBOT_SPEED_MIRROR; // Byte 101 (101.0 - 101.7)
        public byte GOB102_SPARE; // Byte 102 (102.0 - 102.7)
        public byte GOB103_SPARE; // Byte 103 (103.0 - 103.7)
        public byte GOB104_SPARE; // Byte 104 (104.0 - 104.7)
        public byte GOB105_SPARE; // Byte 105 (105.0 - 105.7)
        public byte GOW54_X_POS_BYTE1; // Byte 106-107 (106.0 - 107.7) B1
        public byte GOW54_X_POS_BYTE2; // Byte 106-107 (106.0 - 107.7) B2
        public byte GOW55_SPARE_BYTE1; // Byte 108-109 (108.0 - 109.7) B1
        public byte GOW55_SPARE_BYTE2; // Byte 108-109 (108.0 - 109.7) B2
        public byte GOW56_Y_POS_BYTE1; // Byte 110-111 (110.0 - 111.7) B1
        public byte GOW56_Y_POS_BYTE2; // Byte 110-111 (110.0 - 111.7) B2
        public byte GOW57_SPARE_BYTE1; // Byte 112-113 (112.0 - 113.7) B1
        public byte GOW57_SPARE_BYTE2; // Byte 112-113 (112.0 - 113.7) B2
        public byte GOW58_U_POS_BYTE1; // Byte 114-115 (114.0 - 115.7) B1
        public byte GOW58_U_POS_BYTE2; // Byte 114-115 (114.0 - 115.7) B2
        public byte GOW59_SPARE_BYTE1; // Byte 116-117 (116.0 - 117.7) B1
        public byte GOW59_SPARE_BYTE2; // Byte 116-117 (116.0 - 117.7) B2
        public byte GOW60_SPARE_BYTE1; // Byte 118-119 (118.0 - 119.7) B1
        public byte GOW60_SPARE_BYTE2; // Byte 118-119 (118.0 - 119.7) B2
        public byte GOW61_SPARE_BYTE1; // Byte 120-121 (120.0 - 121.7) B1
        public byte GOW61_SPARE_BYTE2; // Byte 120-121 (120.0 - 121.7) B2
        public byte GOW62_SPARE_BYTE1; // Byte 122-123 (122.0 - 123.7) B1
        public byte GOW62_SPARE_BYTE2; // Byte 122-123 (122.0 - 123.7) B2
        public byte GOW63_SPARE_BYTE1; // Byte 124-125 (124.0 - 125.7) B1
        public byte GOW63_SPARE_BYTE2; // Byte 124-125 (124.0 - 125.7) B2
        public byte GOW64_SPARE_BYTE1; // Byte 126-127 (126.0 - 127.7) B1
        public byte GOW64_SPARE_BYTE2; // Byte 126-127 (126.0 - 127.7) B2
    }

    /// <summary>
    /// The robot's outputs, as the PLC declares them (typeRobotFBHwOutputs, Robot{Id}_hw_IO_GVL.hwOutputs
    /// AT %Q*): the same members in the same order, one byte each.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct typeRobotFBHwOutputs
    {
        [MarshalAs(UnmanagedType.I1)] public bool SI512_START; // Byte 64.0
        [MarshalAs(UnmanagedType.I1)] public bool SI513_STOP; // Byte 64.1
        [MarshalAs(UnmanagedType.I1)] public bool SI514_PAUSE; // Byte 64.2
        [MarshalAs(UnmanagedType.I1)] public bool SI515_CONTINUE; // Byte 64.3
        [MarshalAs(UnmanagedType.I1)] public bool SI516_RESET; // Byte 64.4
        [MarshalAs(UnmanagedType.I1)] public bool SI517_SPARE; // Byte 64.5
        [MarshalAs(UnmanagedType.I1)] public bool SI518_SPARE; // Byte 64.6
        [MarshalAs(UnmanagedType.I1)] public bool SI519_RESET_ALARM; // Byte 64.7
        [MarshalAs(UnmanagedType.I1)] public bool SI520_SPARE; // Byte 65.0
        [MarshalAs(UnmanagedType.I1)] public bool SI521_SPARE; // Byte 65.1
        [MarshalAs(UnmanagedType.I1)] public bool SI522_SPARE; // Byte 65.2
        [MarshalAs(UnmanagedType.I1)] public bool SI523_HEARTBEAT; // Byte 65.3
        [MarshalAs(UnmanagedType.I1)] public bool SI524_SPARE; // Byte 65.4
        [MarshalAs(UnmanagedType.I1)] public bool SI525_SPARE; // Byte 65.5
        [MarshalAs(UnmanagedType.I1)] public bool SI526_SPARE; // Byte 65.6
        [MarshalAs(UnmanagedType.I1)] public bool SI527_SPARE; // Byte 65.7
        [MarshalAs(UnmanagedType.I1)] public bool SI528_SPARE; // Byte 66.0
        [MarshalAs(UnmanagedType.I1)] public bool SI529_SPARE; // Byte 66.1
        [MarshalAs(UnmanagedType.I1)] public bool SI530_SPARE; // Byte 66.2
        [MarshalAs(UnmanagedType.I1)] public bool SI531_SPARE; // Byte 66.3
        [MarshalAs(UnmanagedType.I1)] public bool SI532_SPARE; // Byte 66.4
        [MarshalAs(UnmanagedType.I1)] public bool SI533_SPARE; // Byte 66.5
        [MarshalAs(UnmanagedType.I1)] public bool SI534_SPARE; // Byte 66.6
        [MarshalAs(UnmanagedType.I1)] public bool SI535_SPARE; // Byte 66.7
        [MarshalAs(UnmanagedType.I1)] public bool SI536_SPARE; // Byte 67.0
        [MarshalAs(UnmanagedType.I1)] public bool SI537_SPARE; // Byte 67.1
        [MarshalAs(UnmanagedType.I1)] public bool SI538_SPARE; // Byte 67.2
        [MarshalAs(UnmanagedType.I1)] public bool SI539_SPARE; // Byte 67.3
        [MarshalAs(UnmanagedType.I1)] public bool SI540_SPARE; // Byte 67.4
        [MarshalAs(UnmanagedType.I1)] public bool SI541_SPARE; // Byte 67.5
        [MarshalAs(UnmanagedType.I1)] public bool SI542_SPARE; // Byte 67.6
        [MarshalAs(UnmanagedType.I1)] public bool SI543_SPARE; // Byte 67.7
        [MarshalAs(UnmanagedType.I1)] public bool SI544_SPARE; // Byte 68.0
        [MarshalAs(UnmanagedType.I1)] public bool SI545_SPARE; // Byte 68.1
        [MarshalAs(UnmanagedType.I1)] public bool SI546_SPARE; // Byte 68.2
        [MarshalAs(UnmanagedType.I1)] public bool SI547_SPARE; // Byte 68.3
        [MarshalAs(UnmanagedType.I1)] public bool SI548_SPARE; // Byte 68.4
        [MarshalAs(UnmanagedType.I1)] public bool SI549_SPARE; // Byte 68.5
        [MarshalAs(UnmanagedType.I1)] public bool SI550_SPARE; // Byte 68.6
        [MarshalAs(UnmanagedType.I1)] public bool SI551_SPARE; // Byte 68.7
        [MarshalAs(UnmanagedType.I1)] public bool SI552_SPARE; // Byte 69.0
        [MarshalAs(UnmanagedType.I1)] public bool SI553_SPARE; // Byte 69.1
        [MarshalAs(UnmanagedType.I1)] public bool SI554_SPARE; // Byte 69.2
        [MarshalAs(UnmanagedType.I1)] public bool SI555_SPARE; // Byte 69.3
        [MarshalAs(UnmanagedType.I1)] public bool SI556_SPARE; // Byte 69.4
        [MarshalAs(UnmanagedType.I1)] public bool SI557_SPARE; // Byte 69.5
        [MarshalAs(UnmanagedType.I1)] public bool SI558_SPARE; // Byte 69.6
        [MarshalAs(UnmanagedType.I1)] public bool SI559_SPARE; // Byte 69.7
        public byte GIB70_PLC_MODE_NUM; // Byte 70 (70.0 - 70.7)
        public byte GIB71_VARIANT_NUM; // Byte 71 (71.0 - 71.7)
        public byte GIB72_SPARE; // Byte 72 (72.0 - 72.7)
        public byte GIB73_SPARE; // Byte 73 (73.0 - 73.7)
        public byte GIB74_SPARE; // Byte 74 (74.0 - 74.7)
        public byte GIB75_SPARE; // Byte 75 (75.0 - 75.7)
        public byte GIB76_SPARE; // Byte 76 (76.0 - 76.7)
        public byte GIB77_SPARE; // Byte 77 (77.0 - 77.7)
        public byte GIB78_SPARE; // Byte 78 (78.0 - 78.7)
        public byte GIB79_SPARE; // Byte 79 (79.0 - 79.7)
        public byte GIW40_SPARE_BYTE1; // Byte 80-81 (80.0 - 81.7) B1
        public byte GIW40_SPARE_BYTE2; // Byte 80-81 (80.0 - 81.7) B2
        public byte GIW41_SPARE_BYTE1; // Byte 82-83 (82.0 - 83.7) B1
        public byte GIW41_SPARE_BYTE2; // Byte 82-83 (82.0 - 83.7) B2
        public byte GIW42_SPARE_BYTE1; // Byte 84-85 (84.0 - 85.7) B1
        public byte GIW42_SPARE_BYTE2; // Byte 84-85 (84.0 - 85.7) B2
        public byte GIW43_SPARE_BYTE1; // Byte 86-87 (86.0 - 87.7) B1
        public byte GIW43_SPARE_BYTE2; // Byte 86-87 (86.0 - 87.7) B2
        public byte GIW44_SPARE_BYTE1; // Byte 88-89 (88.0 - 89.7) B1
        public byte GIW44_SPARE_BYTE2; // Byte 88-89 (88.0 - 89.7) B2
        [MarshalAs(UnmanagedType.I1)] public bool PI720_SPARE; // Byte 90.0
        [MarshalAs(UnmanagedType.I1)] public bool PI721_SPARE; // Byte 90.1
        [MarshalAs(UnmanagedType.I1)] public bool PI722_SPARE; // Byte 90.2
        [MarshalAs(UnmanagedType.I1)] public bool PI723_SPARE; // Byte 90.3
        [MarshalAs(UnmanagedType.I1)] public bool PI724_SPARE; // Byte 90.4
        [MarshalAs(UnmanagedType.I1)] public bool PI725_SPARE; // Byte 90.5
        [MarshalAs(UnmanagedType.I1)] public bool PI726_SPARE; // Byte 90.6
        [MarshalAs(UnmanagedType.I1)] public bool PI727_SPARE; // Byte 90.7
        [MarshalAs(UnmanagedType.I1)] public bool PI728_GRIPPER_OPEN_FB; // Byte 91.0
        [MarshalAs(UnmanagedType.I1)] public bool PI729_GRIPPER_CLOSE_FB; // Byte 91.1
        [MarshalAs(UnmanagedType.I1)] public bool PI730_CCD_TRIGGER_CMPLT; // Byte 91.2
        [MarshalAs(UnmanagedType.I1)] public bool PI731_SPARE; // Byte 91.3
        [MarshalAs(UnmanagedType.I1)] public bool PI732_SPARE; // Byte 91.4
        [MarshalAs(UnmanagedType.I1)] public bool PI733_SPARE; // Byte 91.5
        [MarshalAs(UnmanagedType.I1)] public bool PI734_SPARE; // Byte 91.6
        [MarshalAs(UnmanagedType.I1)] public bool PI735_SPARE; // Byte 91.7
        [MarshalAs(UnmanagedType.I1)] public bool PI736_SPARE; // Byte 92.0
        [MarshalAs(UnmanagedType.I1)] public bool PI737_DRY_RUN_ACK; // Byte 92.1
        [MarshalAs(UnmanagedType.I1)] public bool PI738_RESET_ALL_ACK; // Byte 92.2
        [MarshalAs(UnmanagedType.I1)] public bool PI739_END_OF_CYCLE_RUN; // Byte 92.3
        [MarshalAs(UnmanagedType.I1)] public bool PI740_SPARE; // Byte 92.4
        [MarshalAs(UnmanagedType.I1)] public bool PI741_SPARE; // Byte 92.5
        [MarshalAs(UnmanagedType.I1)] public bool PI742_SPARE; // Byte 92.6
        [MarshalAs(UnmanagedType.I1)] public bool PI743_SPARE; // Byte 92.7
        [MarshalAs(UnmanagedType.I1)] public bool PI744_SPARE; // Byte 93.0
        [MarshalAs(UnmanagedType.I1)] public bool PI745_SPARE; // Byte 93.1
        [MarshalAs(UnmanagedType.I1)] public bool PI746_END_OF_CYCLE_CMPLT; // Byte 93.2
        [MarshalAs(UnmanagedType.I1)] public bool PI747_PROCESS_ERROR; // Byte 93.3
        [MarshalAs(UnmanagedType.I1)] public bool PI748_SPARE; // Byte 93.4
        [MarshalAs(UnmanagedType.I1)] public bool PI749_SPARE; // Byte 93.5
        [MarshalAs(UnmanagedType.I1)] public bool PI750_SPARE; // Byte 93.6
        [MarshalAs(UnmanagedType.I1)] public bool PI751_SPARE; // Byte 93.7
        [MarshalAs(UnmanagedType.I1)] public bool PI752_HOME_START; // Byte 94.0 --- to start homing
        [MarshalAs(UnmanagedType.I1)] public bool PI753_PICK_ZONE; // Byte 94.1 --- these are safe booleans for robot before going to such zones
        [MarshalAs(UnmanagedType.I1)] public bool PI754_BTM_CCD_ZONE; // Byte 94.2 --- these are safe booleans for robot before going to such zones
        [MarshalAs(UnmanagedType.I1)] public bool PI755_PLACE_ZONE; // Byte 94.3 --- these are safe booleans for robot before going to such zones
        [MarshalAs(UnmanagedType.I1)] public bool PI756_SAFE_5; // Byte 94.4
        [MarshalAs(UnmanagedType.I1)] public bool PI757_SAFE_6; // Byte 94.5
        [MarshalAs(UnmanagedType.I1)] public bool PI758_SAFE_7; // Byte 94.6
        [MarshalAs(UnmanagedType.I1)] public bool PI759_SAFE_8; // Byte 94.7
        [MarshalAs(UnmanagedType.I1)] public bool PI760_SAFE_9; // Byte 95.0
        [MarshalAs(UnmanagedType.I1)] public bool PI761_SAFE_10; // Byte 95.1
        [MarshalAs(UnmanagedType.I1)] public bool PI762_SAFE_11; // Byte 95.2
        [MarshalAs(UnmanagedType.I1)] public bool PI763_SAFE_12; // Byte 95.3
        [MarshalAs(UnmanagedType.I1)] public bool PI764_SAFE_13; // Byte 95.4
        [MarshalAs(UnmanagedType.I1)] public bool PI765_SAFE_14; // Byte 95.5
        [MarshalAs(UnmanagedType.I1)] public bool PI766_SAFE_15; // Byte 95.6
        [MarshalAs(UnmanagedType.I1)] public bool PI767_SAFE_16; // Byte 95.7
        public byte GIB96_SEQ_NUM; // Byte 96 (96.0 - 96.7)
        public byte GIB97_STACKER_NUM; // Byte 97 (97.0 - 97.7)
        public byte GIB98_BLISTER_NUM; // Byte 98 (98.0 - 98.7)
        public byte GIB99_SYSTEM_STATUS_NUM; // Byte 99 (99.0 - 99.7)
        public byte GIB100_CALIBRATION_NUM; // Byte 100 (100.0 - 100.7)
        public byte GIB101_ROBOT_SPEED; // Byte 101 (101.0 - 101.7)
        public byte GIB102_SPARE; // Byte 102 (102.0 - 102.7)
        public byte GIB103_SPARE; // Byte 103 (103.0 - 103.7)
        public byte GIB104_SPARE; // Byte 104 (104.0 - 104.7)
        public byte GIB105_SPARE; // Byte 105 (105.0 - 105.7)
        public byte GIW54_CCD_X_BYTE1; // Byte 106-107 (106.0 - 107.7) B1
        public byte GIW54_CCD_X_BYTE2; // Byte 106-107 (106.0 - 107.7) B2
        public byte GIW55_SPARE_BYTE1; // Byte 108-109 (108.0 - 109.7) B1
        public byte GIW55_SPARE_BYTE2; // Byte 108-109 (108.0 - 109.7) B2
        public byte GIW56_CCD_Y_BYTE1; // Byte 110-111 (110.0 - 111.7) B1
        public byte GIW56_CCD_Y_BYTE2; // Byte 110-111 (110.0 - 111.7) B2
        public byte GIW57_SPARE_BYTE1; // Byte 112-113 (112.0 - 113.7) B1
        public byte GIW57_SPARE_BYTE2; // Byte 112-113 (112.0 - 113.7) B2
        public byte GIW58_CCD_A_BYTE1; // Byte 114-115 (114.0 - 115.7) B1
        public byte GIW58_CCD_A_BYTE2; // Byte 114-115 (114.0 - 115.7) B2
        public byte GIW59_SPARE_BYTE1; // Byte 116-117 (116.0 - 117.7) B1
        public byte GIW59_SPARE_BYTE2; // Byte 116-117 (116.0 - 117.7) B2
        public byte GIW60_SPARE_BYTE1; // Byte 118-119 (118.0 - 119.7) B1
        public byte GIW60_SPARE_BYTE2; // Byte 118-119 (118.0 - 119.7) B2
        public byte GIW61_SPARE_BYTE1; // Byte 120-121 (120.0 - 121.7) B1
        public byte GIW61_SPARE_BYTE2; // Byte 120-121 (120.0 - 121.7) B2
        public byte GIW62_SPARE_BYTE1; // Byte 122-123 (122.0 - 123.7) B1
        public byte GIW62_SPARE_BYTE2; // Byte 122-123 (122.0 - 123.7) B2
        public byte GIW63_SPARE_BYTE1; // Byte 124-125 (124.0 - 125.7) B1
        public byte GIW63_SPARE_BYTE2; // Byte 124-125 (124.0 - 125.7) B2
        public byte GIW64_SPARE_BYTE1; // Byte 126-127 (126.0 - 127.7) B1
        public byte GIW64_SPARE_BYTE2; // Byte 126-127 (126.0 - 127.7) B2
    }
}
