using System;
using Nova.Abstractions.Services;

namespace Nova.ViewModels.Pages.Manual
{
    /// <summary>
    /// Manual &gt; Dispenser: the two-component glue dispensers (SV series, RS-232), one per
    /// station. Recipe, ratio / time / volume and speed are written, then Save sends them
    /// to the dispenser; Start / Stop dispense; Read status runs the cyclic status read
    /// that fills the live values.
    /// </summary>
    public sealed class DispenserControlViewModel : PlcDevicePanelViewModel
    {
        public override string SelectorCaption => "Select dispenser";

        /// <summary>
        /// Every error number the PLC's dispenser block reports (FB_DispenserSD, "Alarm text" region,
        /// PLC project DSCUD3_1) with its text: 1 to 4 come from the RS-232 link, 1000 and up from
        /// the dispenser itself (1000 + its own alarm number). Keep it in step with that list.
        /// </summary>
        private static readonly string ErrorReference =
            "All error numbers" + Environment.NewLine
            + "1 - no reply from dispenser" + Environment.NewLine
            + "2 - dispenser did not answer OK" + Environment.NewLine
            + "3 - send error (TX buffer)" + Environment.NewLine
            + "4 - receive error (RX buffer)" + Environment.NewLine
            + "1000 - dispenser not communicating" + Environment.NewLine
            + "1002 - Valve A fluid pressure alarm" + Environment.NewLine
            + "1003 - Valve B fluid pressure alarm" + Environment.NewLine
            + "1004 - Valve A current overload" + Environment.NewLine
            + "1005 - Valve B current overload" + Environment.NewLine
            + "1006 - Level difference alarm" + Environment.NewLine
            + "1011 - Valve A encoder fault" + Environment.NewLine
            + "1012 - Valve B encoder fault" + Environment.NewLine
            + "1013 - Valve A not connected" + Environment.NewLine
            + "1014 - Valve B not connected" + Environment.NewLine
            + "1015 - Valve A logical position error" + Environment.NewLine
            + "1016 - Valve B logical position error" + Environment.NewLine
            + "1017 - Valve A logical speed error" + Environment.NewLine
            + "1018 - Valve B logical speed error" + Environment.NewLine
            + "1019 - Valve A speed fault" + Environment.NewLine
            + "1020 - Valve B speed fault" + Environment.NewLine
            + "1021 - Valve A connection abnormal" + Environment.NewLine
            + "1022 - Valve B connection abnormal" + Environment.NewLine
            + "Any other number - unknown error" + Environment.NewLine
            + Environment.NewLine
            + "Press Reset error to clear an error once its cause is fixed.";

        public DispenserControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";
            AutoModeKey = "AutoMode";
            AlarmActiveKey = "AlarmActive";
            AlarmCodeKey = "AlarmCode";
            AlarmTextKey = "AlarmText";

            AddIndicator("Powered", "PowerOn");
            AddIndicator("Ready", "Ready");
            AddIndicator("Busy", "Busy");
            AddIndicator("Dispensing", "Dispensing");
            AddIndicator("Done", "Done");
            AddIndicator("Status valid", "DataValid");
            AddIndicator("Suction on", "SuctionOn");
            AddIndicator("Error", "Error", onIsBad: true);

            AddSwitch("Read status", "ReadStatus", "Reads the dispenser's status continuously, which fills the values below.");

            AddCommand("Start", "Start", "Play", isPrimary: true);
            AddCommand("Stop", "Stop", "Square");
            AddCommand("Reset error", "Reset", "RotateCcw");

            // Error details: a pop-up with the current error (number and text) and what every number means.
            AddDetailsButton("Error details", "Info", "Dispenser error details", ErrorReference);

            AddSettings("Dispensing settings", "Save to dispenser", "Save",
                new DeviceSetting("Recipe (file) no.", "Recipe", "", 0, 99, 0, readBackKey: "RecipeInUse")
                {
                    Note = "0 keeps the file the dispenser has now. 1 to 99 selects that file before the values are sent.",
                },
                new DeviceSetting("Mixing ratio", "Ratio", ": 1", 0, 99.9, 1, readBackKey: "RatioInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: true)
                {
                    Note = "Dual fluid dispensers only. Sent with one decimal (9.7 is sent as 97).",
                },
                new DeviceSetting("Time", "Time", "s", 0, 99.9, 1, readBackKey: "TimeInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: false)
                {
                    Note = "Single fluid dispensers only: how long a shot runs.",
                },
                new DeviceSetting("Volume", "Volume", "µl", 0, 999.9, 1, readBackKey: "VolumeInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: false)
                {
                    Note = "Single fluid dispensers only: the volume of a shot.",
                },
                new DeviceSetting("Speed", "Speed", "µl/s", 0, 999.9, 1, readBackKey: "SpeedInUse")
                {
                    Note = "The dispensing speed, sent for both types.",
                });

            AddGroupNote("Dispensing settings", "Save to dispenser sends only the values that fit the dispenser's type: the mixing ratio "
                + "for a dual fluid dispenser, time and volume for a single fluid one; speed goes to both. "
                + "The In use column shows what the dispenser reports back.");

            AddReadings("Dispenser",
                Number("Mode (0 time, 1 auto, 2 volume, 3 suction, 4 drop)", "Mode", "", 0),
                Number("Dispenser alarm code", "DeviceAlarm", "", 0),
                Text("Last reply", "LastReply"));

            AddReadings("Side A",
                Number("Speed", "SpeedA", "rpm"),
                Number("Output", "OutputA", "µl"),
                Number("Glue Pressure", "PressureA", "kg"),
                Number("Glue level", "GlueA", "mm"),
                Number("Current", "CurrentA", "A"),
                Number("Turns", "TurnsA", "r"),
                Number("Air Pressure","AirPressureA","Mpa"));

            AddReadings("Side B",
                Number("Speed", "SpeedB", "rpm"),
                Number("Output", "OutputB", "µl"),
                Number("Glue Pressure", "PressureB", "kg"),
                Number("Glue level", "GlueB", "mm"),
                Number("Current", "CurrentB", "A"),
                Number("Turns", "TurnsB", "r"),
                Number("Air Pressure", "AirPressureB", "Mpa"));

            // In the left column, under the buttons: the right column already holds the Dispenser and
            // Side A / Side B cards, and this long card there made the page scroll.
            AddReadings("As the dispenser reports", true,
                Number("Ratio", "ReportedRatio", "", 1),
                Number("Time", "ReportedTime", "s", 1),
                Number("Time speed", "ReportedTimeSpeed", "µl/s", 1),
                Number("Volume", "ReportedVolume", "µl", 1),
                Number("Volume speed", "ReportedVolumeSpeed", "µl/s", 1),
                Number("Auto speed", "ReportedAutoSpeed", "µl/s", 1),
                Number("Pressure limit", "PressureLimit", "kg", 2),
                Number("Ratio fix", "RatioFix", "", 2),
                Number("Level deviation", "LevelDeviation", "", 2),
                Number("Suction speed", "SuctionSpeed", "", 1),
                Number("Suction time", "SuctionTime", "s", 1),
                Number("Drop speed", "DropSpeed", "", 1),
                Number("Drop time", "DropTime", "s", 1),
                Number("Drop interval", "DropInterval", "s", 1));

            Complete();
        }
    }

    /// <summary>
    /// Manual &gt; Weighing: the glue weighing scale (LY-60005003, RS-232). Weigh waits for
    /// a stable weight and judges it against the min / max limits; Read once takes the
    /// current weight; Tare zeroes the scale.
    /// </summary>
    public sealed class WeighingScaleControlViewModel : PlcDevicePanelViewModel
    {
        public override string SelectorCaption => "Select weighing scale";

        /// <summary>
        /// Every error number the PLC's weighing block can report (FB_WeighingSD, the "Alarm text"
        /// region, in the PLC project DSCUD3_1) with the text it gives: 1, 3 and 4 come from the
        /// RS-232 link (E_RS232_ERR), 30xx from the scale's reply or the block's own checks.
        /// Keep it in step with that list.
        /// </summary>
        private static readonly string ErrorReference =
            "All error numbers" + Environment.NewLine
            + "1 - no reply from weighing module - check cable / 9600 8N1" + Environment.NewLine
            + "3 - send error (TX buffer)" + Environment.NewLine
            + "4 - receive error (RX buffer)" + Environment.NewLine
            + "3001 - command cannot be executed (I)" + Environment.NewLine
            + "3002 - overload (+) - empty the weighing pan" + Environment.NewLine
            + "3003 - underload (-)" + Environment.NewLine
            + "3004 - parameter incorrect (L)" + Environment.NewLine
            + "3005 - unknown reply" + Environment.NewLine
            + "3010 - weight not stable in time" + Environment.NewLine
            + "3012 - no reply" + Environment.NewLine
            + "3013 - Calibration not possible now (scale busy / not ready)" + Environment.NewLine
            + "3014 - Calibration failed - empty the pan, no vibration" + Environment.NewLine
            + "Any other number - unknown error" + Environment.NewLine
            + Environment.NewLine
            + "Press Reset error to clear an error once its cause is fixed.";

        public WeighingScaleControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";
            AutoModeKey = "AutoMode";
            AlarmActiveKey = "AlarmActive";
            AlarmCodeKey = "AlarmCode";
            AlarmTextKey = "AlarmText";
            AlarmDetailKey = "AlarmDetail";

            AddIndicator("Stable", "Stable");
            AddIndicator("Unstable", "Unstable", onIsBad: true);
            AddIndicator("Busy", "Busy");
            AddIndicator("Weighing done", "WeighDone");
            AddIndicator("Pass", "Pass");
            AddIndicator("Fail", "Fail", onIsBad: true);
            AddIndicator("Communication error", "CommError", onIsBad: true);
            AddIndicator("Calibrating", "CalibBusy");
            AddIndicator("Calibration done", "CalibDone");

            AddCommand("Weigh", "Weigh", "Scale", isPrimary: true);
            // Read keeps reading the weight (always on) until Stop.
            AddCommand("Read", "ReadOnce", "Eye");
            AddCommand("Tare / zero", "Tare", "CircleDashed");
            AddCommand("Stop", "Stop", "Square");
            AddCommand("Reset error", "Reset", "RotateCcw");

            // Error details: a pop-up with the current error (number and text) and what every number means.
            AddDetailsButton("Error details", "Info", "Weighing error details", ErrorReference);

            // Internal calibration: hmicmd.bcalib; the PLC (manual mode only) sends 'C3' to the
            // scale. Every button here is locked for 20 s once it is sent.
            AddCommand("Calibration", "Calibrate", "Crosshair",
                confirm: "Start the scale's internal calibration?\n\nThe weighing pan must be empty and nothing may touch the scale. "
                         + "The other buttons are locked for 20 seconds.",
                lockSeconds: 20);

            // Two inputs: the nominal value and the tolerance (plus-minus, in grams). Write to PLC sets
            // the PLC's minimum to nominal - tolerance and its maximum to nominal + tolerance: a weighing
            // inside that band passes, outside it fails. Reset sets both limits to 0 in the PLC.
            // The boxes start empty and show their placeholders.
            // The heaviest weight the band may reach, in grams: the nominal value plus the tolerance
            // may not go above it. One place to change it (the glue samples weigh a few grams to 20 g).
            const double maxWeightGrams = 30;
            var tolerance = new ToleranceSetting("Tolerance (±)", "MinWeight", "MaxWeight", "g", 0, maxWeightGrams / 2, 4)
            {
                Placeholder = "1 g",
                StartsEmpty = true,
                Note = "Plus and minus around the nominal value: a tolerance of 1 g and a nominal value of 30 g pass from 29 to 31 g.",
            };
            AddSettings("Pass / fail limits", null, null, true,
                new NominalSetting("Nominal value", "MinWeight", "MaxWeight", "g", 0, maxWeightGrams, 4, tolerance)
                {
                    Placeholder = "Nominal weight in g",
                    StartsEmpty = true,
                    Note = "The weight the glue should have. The nominal value plus the tolerance may not go above "
                           + maxWeightGrams.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " g.",
                },
                tolerance);

            AddGroupNote("Pass / fail limits", "Write to PLC sets the PLC's minimum weight to nominal minus tolerance and its maximum "
                + "to nominal plus tolerance. A weighing inside that band, ends included, passes; outside it fails. "
                + "Reset sets both limits to 0, so every weighing fails until a nominal value is written again.");

            // The read mode is shown in the "Scale settings" card; the PLC sets it, so there is no input for it.
            AddGroupNote("Pass / fail limits", "Set by the PLC, shown only. 0 (S): wait for a stable weight. 1 (SI): read the current weight "
                + "at once, stable or not. 2 (SIR) and 3 (SNR): the scale sends the weight continuously; the PLC reads with SI for these.",
                "Read mode");

            AddReadings("Weight",
                Number("Actual weight", "Weight", "g", 4),
                Text("Last reply", "LastReply"));

            AddReadings("Scale settings (set by the PLC)",
                Number("Read mode (0 S, 1 SI, 2 SIR, 3 SNR)", "ReadMode", "", 0),
                Number("Stable timeout", "StableTimeout", "ms", 0));

            // The scale's serial port. The PLC has no variable for it yet (the EL6022 terminal holds the
            // setting), so this card appears once the symbol map names BaudRateText and ParityText.
            AddReadings("Serial port",
                Text("Baud rate", "BaudRateText"),
                Text("Parity", "ParityText"));

            Complete();
        }
    }

    /// <summary>
    /// Manual &gt; Vibration: the vibration and temperature sensors (Banner QM30VT3, Modbus
    /// RS-485). Monitoring reads vibration and temperature continuously and checks them
    /// against the health limits; the sensor's own settings are read back with monitoring off.
    /// </summary>
    public sealed class VibrationSensorControlViewModel : PlcDevicePanelViewModel
    {
        public override string SelectorCaption => "Select vibration sensor";

        /// <summary>
        /// The Modbus error numbers the PLC names for the vibration sensor (FB_VibrationSD, "Alarm id"
        /// region, PLC project DSCUD3_1). The number is only set when the Modbus master reports an
        /// error; a sensor that does not answer at all leaves it at 0. Keep it in step with that list.
        /// </summary>
        private static readonly string ErrorReference =
            "All error numbers" + Environment.NewLine
            + "0 - no Modbus error number (with a communication error: the sensor did not answer)" + Environment.NewLine
            + "1 - ILLEGAL_FUNCTION" + Environment.NewLine
            + "2 - ILLEGAL_DATA_ADDRESS" + Environment.NewLine
            + "3 - ILLEGAL_DATA_VALUE" + Environment.NewLine
            + "4 - SLAVE_DEVICE_FAILURE" + Environment.NewLine
            + "5 - ACKNOWLEDGE" + Environment.NewLine
            + "6 - SLAVE_DEVICE_BUSY" + Environment.NewLine
            + "7 - NEGATIVE_ACKNOWLEDGE" + Environment.NewLine
            + "8 - MEMORY_PARITY" + Environment.NewLine
            + "10 - GATEWAY_PATH_UNAVAILABLE" + Environment.NewLine
            + "11 - GATEWAY_TARGET_DEVICE_FAILED_TO_RESPOND" + Environment.NewLine
            + "32 - CHARREC_TIMEOUT" + Environment.NewLine
            + "33 - ILLEGAL_DATA_SIZE" + Environment.NewLine
            + "34 - ILLEGAL_DEVICE_ADDRESS" + Environment.NewLine
            + "35 - ILLEGAL_DESTINATION_ADDRESS" + Environment.NewLine
            + "36 - ILLEGAL_DESTINATION_SIZE" + Environment.NewLine
            + "37 - NO_RESPONSE" + Environment.NewLine
            + "102 - TXBUFFOVERRUN" + Environment.NewLine
            + "103 - SENDTIMEOUT" + Environment.NewLine
            + "107 - DATASIZEOVERRUN" + Environment.NewLine
            + "110 - STRINGOVERRUN" + Environment.NewLine
            + "120 - INVALIDPOINTER" + Environment.NewLine
            + "150 - CRC" + Environment.NewLine
            + "232 - INVALIDMEMORYADDRESS" + Environment.NewLine
            + "233 - TRANSMITBUFFERTOOSMALL" + Environment.NewLine
            + Environment.NewLine
            + "The limit warnings (vibration warning, over-jerk, temperature warning, over-temperature) have no number: "
            + "they show in the banner while the reading is outside the limits.";

        public VibrationSensorControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";

            // The red warning banner at the top (like the dispenser's) shows while the PLC
            // reports a communication error with the sensor; the PLC's alarm.berror is never set.
            AlarmActiveKey = "CommError";
            AlarmCodeKey = "ErrorId";
            AlarmTextKey = "ErrorText";   // the Modbus error name, when the PLC has one (empty for no answer at all)
            AlarmTitle = "Communication error: the sensor does not answer";

            // The same banner also shows the PLC's limit warnings: the vibration warning is yellow,
            // the others are red (so is the communication error above).
            AddAlarmCondition("VibrationWarning", "Vibration warning: the vibration is outside the minimum / maximum limits.", isCaution: true);
            AddAlarmCondition("OverJerk", "Over-jerk: the vibration has reached the over-jerk limit.");
            AddAlarmCondition("TemperatureWarning", "Temperature warning: the temperature is outside the minimum / maximum limits.");
            AddAlarmCondition("OverTemperature", "Over-temperature: the temperature has reached the over-temperature limit.");

           //AddIndicator("Data valid", "DataValid");
            //AddIndicator("Busy", "Busy");
            AddIndicator("Vibration warning", "VibrationWarning", onIsCaution: true);
            AddIndicator("Over-jerk", "OverJerk", onIsBad: true);
            AddIndicator("Temperature warning", "TemperatureWarning", onIsBad: true);
            AddIndicator("Over-temperature", "OverTemperature", onIsBad: true);
           // AddIndicator("Settings read", "ConfigReadDone");
          //  AddIndicator("Settings written", "ConfigWriteDone");
          //  AddIndicator("Settings write failed", "ConfigWriteError", onIsBad: true);
            AddIndicator("Communication error", "CommError", onIsBad: true);

            AddSwitch("Monitoring", "Monitoring", "Reads vibration and temperature continuously and checks them against the limits. "
                + "Switch it off to read the sensor's settings.");

          //  AddCommand("Read", "ReadSettings", "Download");

            // Error details: a pop-up with the current warnings / error and what every number means.
            AddDetailsButton("Error details", "Info", "Vibration sensor error details", ErrorReference);
            AddSettings("Health limits", null, null, true,
                Limit("Vibration minimum", "VibrationMin", "mm/s", 0, 1000, 3, "0.00 mm/s",
                    note: "Machine idle is about 0.01 to 0.02 mm/s. Vibration warning (yellow) when the vibration falls below this."),
                Limit("Vibration maximum", "VibrationMax", "mm/s", 0, 1000, 3, "65.35 mm/s",
                    note: "Healthy running is about 0.5 to 2.8 mm/s; a typical maximum is 2.8 mm/s. "
                          + "Vibration warning (yellow) when the vibration goes above this."),
                Limit("Over-jerk limit", "OverJerkLimit", "mm/s", 0, 1000, 3, "65.35 mm/s",
                    note: "A typical over-jerk limit is 4.5 mm/s. Over-jerk (red) when the vibration reaches this."),
                Limit("Temperature minimum", "TemperatureMin", "°C", -40, 150, 1, "0 °C",
                    note: "Temperature warning (red) when the temperature falls below this."),
                Limit("Temperature maximum", "TemperatureMax", "°C", -40, 150, 1, "105 °C",
                    note: "Temperature warning (red) when the temperature goes above this."),
                Limit("Over-temperature limit", "OverTemperatureLimit", "°C", -40, 150, 1, "105 °C",
                    note: "Over-temperature (red) when the temperature reaches this."));

            AddGroupNote("Health limits", "The sensor measures the vibration as RMS velocity in mm/s and reports up to about 65.35 mm/s. "
                + "Yellow is the vibration warning; every other warning and a communication error are red. "
                + "While a limit is out, the warning pop-up comes back every 2 minutes.");
               // new DeviceSetting("Scale factor", "ScaleFactor", "", 0, 100, 4))

            AddReadings("Live",
                Number("Vibration (RMS velocity)", "Vibration", "mm/s", 3),
                Number("Temperature", "Temperature", "°C", 1));

            AddReadings("Sensor settings",

                Text("Baud rate", "BaudRateText"),
                Text("Parity", "ParityText"),
                Number("Modbus address", "ModbusAddress", "", 0),
                Number("Axis (1 X, 2 Y, 3 Z)", "Axis", "", 0));
                //Number("Error id", "ErrorId", "", 0)

            Complete();
        }
    }

    /// <summary>
    /// Manual &gt; Chiller: the water chiller controllers (Delta DTK, Modbus RS-485), the PLC's
    /// MAIN.chillercall.chiller_data[n]. The PLC reads the temperature all the time
    /// (config.breadalways) and checks it against the limits; ON and OFF are HMI commands, and
    /// the set temperature is sent by the PLC's auto sequence, not from here.
    /// </summary>
    public sealed class ChillerControlViewModel : PlcDevicePanelViewModel
    {
        public override string SelectorCaption => "Select chiller";

        /// <summary>
        /// What the chiller's PLC block reports (FB_ChillerSD, "Alarm" region, PLC project DSCUD3_1):
        /// the texts it gives for each fault, and the temperature controller's sensor codes. The
        /// error number is the Modbus error number of the RS-485 link. Keep it in step with that block.
        /// </summary>
        private static readonly string ErrorReference =
            "What the chiller can report" + Environment.NewLine
            + "Controller not responding - the chiller does not answer on RS-485" + Environment.NewLine
            + "Temperature sensor error - the controller sends a sensor code instead of a temperature (list below)" + Environment.NewLine
            + "Write refused - the set temperature or ON / OFF was not accepted (check that the controller's Communication write is YES)" + Environment.NewLine
            + "Not reached in time - the set temperature was not reached within the reach time" + Environment.NewLine
            + "Out of range - the water temperature is outside the minimum / maximum" + Environment.NewLine
            + Environment.NewLine
            + "Sensor codes" + Environment.NewLine
            + "8001 - starting, no temperature yet" + Environment.NewLine
            + "8003 - temperature sensor not connected" + Environment.NewLine
            + "8004 - wrong sensor type" + Environment.NewLine
            + "8006 - ADC input error" + Environment.NewLine
            + "8007 - memory read / write error" + Environment.NewLine
            + "Any other code - sensor error" + Environment.NewLine
            + Environment.NewLine
            + "The error number is the Modbus error number of the RS-485 link; it is 0 when the chiller simply does not answer. "
            + "The vibration sensor's Error details lists the Modbus numbers." + Environment.NewLine
            + "Press Reset error to clear a write refused error once its cause is fixed.";

        public ChillerControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";

            // The red warning banner (like the dispenser's): the PLC says what is wrong in
            // status.salarmtext, and the Modbus error id when there is one.
            AlarmActiveKey = "Error";
            AlarmCodeKey = "ErrorId";
            AlarmTextKey = "AlarmText";

            AddIndicator("Ready", "Ready");
            AddIndicator("Running", "Running");
            AddIndicator("Temperature reached", "TemperatureReached");
            AddIndicator("In range", "InRange");
            AddIndicator("Sensor OK", "SensorOk");
            AddIndicator("Writing", "WriteBusy");
            AddIndicator("Communication error", "CommError", onIsBad: true);
            AddIndicator("Sensor error", "SensorError", onIsBad: true);
            AddIndicator("Write refused", "WriteError", onIsBad: true);
            AddIndicator("Not reached in time", "NotReached", onIsBad: true);
            AddIndicator("Out of range", "OutOfRange", onIsBad: true);

            AddCommand("ON", "On", "Power", isPrimary: true);
            AddCommand("OFF", "Off", "PowerOff",
                confirm: "Switch the chiller off?");
            // Clears the PLC's "write refused" error only.
            AddCommand("Reset error", "Reset", "RotateCcw");

            // Error details: a pop-up with the current error and what the chiller can report.
            AddDetailsButton("Error details", "Info", "Chiller error details", ErrorReference);

            AddSettings("Temperature limits", null, null,
                new DeviceSetting("Minimum temperature", "MinTemperature", "°C", 0, 100, 1)
                {
                    Note = "Out of range warning when the water temperature falls below this. The PLC starts with 15 °C.",
                },
                new DeviceSetting("Maximum temperature", "MaxTemperature", "°C", 0, 100, 1)
                {
                    Note = "Out of range warning when the water temperature goes above this. The PLC starts with 30 °C.",
                },
                new DeviceSetting("Tolerance", "Tolerance", "°C", 0, 10, 1)
                {
                    Note = "The chiller counts as at its set temperature when the water is within plus or minus this of it. The PLC starts with 1 °C.",
                });

            AddGroupNote("Temperature limits", "The set temperature is sent by the PLC's sequence, not from here. Temperature reached "
                + "lights once the water has stayed within the tolerance for 10 seconds; if that does not happen within 20 minutes "
                + "after a new set temperature, the chiller reports not reached in time.");

            AddReadings("Live",
                Number("Temperature", "Temperature", "°C", 1),
                Number("Set temperature in the chiller", "SetTemperature", "°C", 1),
                Number("Target from the sequence", "TargetTemperature", "°C", 1));

            AddReadings("Controller",
                Number("Sensor code (0 = ok)", "SensorCode", "", 0),
                 Number("Modbus error id", "ErrorId", "", 0),
                Number("Modbus address", "ModbusAddress", "", 0),
                Number("Stable time", "StableTime", "s", 0),
                Number("Reach timeout", "ReachTime", "min", 0));

            Complete();
        }
    }

    /// <summary>
    /// Manual &gt; Laser: the distance lasers (Keyence IL on a DL-EC1A, EtherCAT), the PLC's
    /// MAIN.lasercall.laser_data[n]. The PLC reads them all the time, subtracts the zero offset
    /// and judges the result against the minimum / maximum limit (FB_LaserSD).
    /// </summary>
    public sealed class LaserControlViewModel : PlcDevicePanelViewModel
    {
        public override string SelectorCaption => "Select laser";

        /// <summary>What the laser's PLC block reports (FB_LaserSD, "Alarm" region). Keep it in step with that block.</summary>
        private static readonly string ErrorReference =
            "What the laser can report" + Environment.NewLine
            + "No EtherCAT - the DL-EC1A is not in OP: check its power and network cable" + Environment.NewLine
            + "Amplifier / DL-EC1A error - check the amplifier's display; the system error code on this tab is the DL-EC1A's own" + Environment.NewLine
            + "No valid value - no part under the laser, or its surface is too dark or too shiny" + Environment.NewLine
            + "Part too close - below the measuring range" + Environment.NewLine
            + "Part too far - above the measuring range" + Environment.NewLine
            + "Limits not set - the maximum limit is not above the minimum limit, so no part can pass" + Environment.NewLine
            + Environment.NewLine
            + "There is nothing to reset: each error goes away by itself once its cause is fixed.";

        public LaserControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";

            // The red warning banner: the PLC says what is wrong in status.salarmtext, and the
            // DL-EC1A's error code when there is one.
            AlarmActiveKey = "Error";
            AlarmCodeKey = "SystemErrorCode";
            AlarmTextKey = "AlarmText";

            // The PLC does not count this one as an error (status.berror stays FALSE).
            AddAlarmCondition("LimitError", "Limits not set: the maximum limit must be above the minimum limit, or no part can pass.",
                isCaution: true);

            AddIndicator("Ready", "Ready");
            AddIndicator("Pass", "Pass");
            AddIndicator("Fail", "Fail", onIsBad: true);
            AddIndicator("Zero active", "ZeroActive");
            AddIndicator("Invalid", "Invalid", onIsBad: true);
            AddIndicator("Under range", "UnderRange", onIsBad: true);
            AddIndicator("Over range", "OverRange", onIsBad: true);
            AddIndicator("Limits not set", "LimitError", onIsCaution: true);
            AddIndicator("Warning", "Warning", onIsCaution: true);
            AddIndicator("Communication error", "CommError", onIsBad: true);
            AddIndicator("Amplifier error", "AmplifierError", onIsBad: true);
            AddIndicator("System error", "SystemError", onIsBad: true);

            // The PLC drops a Zero pressed while there is no valid value, so it is refused here with the reason.
            AddCommand("Zero", "Zero", "CircleDashed", isPrimary: true,
                confirm: "Set the present distance as zero?\n\nThe master part must be in place under the laser. "
                         + "The limits are checked against the distance from this zero.",
                requiredKey: "Valid", requiredText: "the laser has no valid value now");
            AddCommand("Clear zero", "ClearZero", "Undo2",
                confirm: "Remove the zero offset?\n\nThe limits are then checked against the distance the amplifier shows.");
            // Not offered until the symbol map names it: the PLC's block does nothing with its reset yet.
            AddCommand("Reset", "Reset", "RotateCcw");

            AddDetailsButton("Error details", "Info", "Laser error details", ErrorReference);

            // The limits are for the distance after zero: about -20 to 20 mm with a zero set, 55 to 75 mm
            // (the IL-S065's measuring range) without one. The range allows both.
            const double lowest = -20;
            const double highest = 75;
            DeviceSetting minimum = Limit("Minimum limit", "MinLimit", "mm", lowest, highest, 3,
                note: "Pass when the distance after zero is at or above this.");
            AddSettings("Range limits", null, null, true,
                minimum,
                new UpperLimitSetting("Maximum limit", "MaxLimit", "mm", lowest, highest, 3, minimum)
                {
                    Placeholder = minimum.Placeholder,
                    StartsEmpty = true,
                    Note = "Pass when the distance after zero is at or below this. It must be above the minimum limit.",
                });

            AddGroupNote("Range limits", "With a zero set, enter the limits around 0, for example -0.1 and 0.1 mm. Without one, enter "
                + "the distance from the laser: the IL-S065 measures 55 to 75 mm. Reset sets both limits to 0, so every part fails "
                + "until limits are written again. The PLC's sequence may set its own limits over these.");

            AddReadings("Live",
                NumberWhile("Valid", "Distance after zero", "Distance", "mm", 3),
                NumberWhile("Valid", "Distance from the laser", "RawDistance", "mm", 3),
                Number("Zero offset", "ZeroOffset", "mm", 3));

            AddReadings("Amplifier",
                Number("Amplifier ID on the DL-EC1A", "AmplifierId", "", 0),
                Number("Scale (mm per count)", "Scale", "", 4),
                Number("System error code", "SystemErrorCode", "", 0));

            Complete();
        }
    }
}
