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

            AddSettings("Dispensing settings", "Save to dispenser", "Save",
                new DeviceSetting("Recipe (file) no.", "Recipe", "", 0, 99, 0, readBackKey: "RecipeInUse"),
                new DeviceSetting("Mixing ratio", "Ratio", ": 1", 0, 99.9, 1, readBackKey: "RatioInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: true),
                new DeviceSetting("Time", "Time", "s", 0, 99.9, 1, readBackKey: "TimeInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: false),
                new DeviceSetting("Volume", "Volume", "µl", 0, 999.9, 1, readBackKey: "VolumeInUse",
                    visibleWhenKey: "DualFluid", visibleWhenValue: false),
                new DeviceSetting("Speed", "Speed", "µl/s", 0, 999.9, 1, readBackKey: "SpeedInUse"));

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

            AddReadings("As the dispenser reports",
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
            };
            AddSettings("Pass / fail limits", null, null, true,
                new NominalSetting("Nominal value", "MinWeight", "MaxWeight", "g", 0, maxWeightGrams, 4, tolerance)
                {
                    Placeholder = "Nominal weight in g",
                    StartsEmpty = true,
                },
                tolerance);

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

        public VibrationSensorControlViewModel(IPlcDeviceService service, IDialogService dialog = null)
            : base(service, dialog)
        {
            ConnectedKey = "Connected";

            // The red warning banner at the top (like the dispenser's) shows while the PLC
            // reports a communication error with the sensor; the PLC's alarm.berror is never set.
            AlarmActiveKey = "CommError";
            AlarmCodeKey = "ErrorId";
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
                Number("Axis (1 X, 2 Y, 3 Z)", "Axis", "", 0),
                Number("Error id", "ErrorId", "", 0));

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

            AddSettings("Temperature limits", null, null,
                new DeviceSetting("Minimum temperature", "MinTemperature", "°C", 0, 100, 1),
                new DeviceSetting("Maximum temperature", "MaxTemperature", "°C", 0, 100, 1),
                new DeviceSetting("Tolerance", "Tolerance", "°C", 0, 10, 1));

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
}