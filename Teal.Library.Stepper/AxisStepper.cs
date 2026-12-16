using System;
using System.Threading;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.Stepper
{
    /// <summary>
    /// A stepper driven as an EL7062 axis: the PLC's FB_Stepper_EL7062 (MC_Power, MC_Jog,
    /// MC_MoveVelocity, MC_Stop). The card's {DBName}.{AxisStepperDUTName} is the PLC's
    /// FB_Stepper_EL7062_Mapping instance (MAIN.stepperEL7062call), which holds every axis
    /// stepper's typeStepperEL7062FB in StepperData[Id] and runs it with Steppers[Id]. Forward /
    /// Reverse run at the PLC's own par.Velocity until Stop.
    /// </summary>
    /// <remarks>
    /// The PLC takes the HMI commands (StepperData[Id].hmicmd) only while the stepper's module
    /// is in MANUAL. jogPlus / jogMinus are one-scan requests the PLC clears itself; enable,
    /// disable, stop and continuousOn are levels it keeps as written, so every command here
    /// also clears the commands that would override it. It also implements the I/O stepper's
    /// contract, so one set of Forward / Reverse / Stop / Reset serves both kinds.
    /// </remarks>
    public class AxisStepper : IStepper
    {
        // Member name inside the PLC's FB_Stepper_EL7062_Mapping.
        private const string DataArray = "StepperData";

        // Long enough for the PLC to see the reset bit before it is cleared again.
        private const int PulseMs = 200;

        private readonly TwincatCard _card;

        //PLC Command Variables - under StepperData[Id].hmicmd
        private readonly string _enableCmd;
        private readonly string _disableCmd;
        private readonly string _jogPlusCmd;
        private readonly string _jogMinusCmd;
        private readonly string _stopCmd;
        private readonly string _continuousOnCmd;

        // StepperData[Id].in.reset - the mapping block also writes it, from the PLC's reset button.
        private readonly string _resetCmd;

        //PLC Status Variables - under StepperData[Id].status / .alarm
        private readonly string _enableStatus;
        private readonly string _safeStatus;
        private readonly string _jogPositiveStatus;
        private readonly string _jogNegativeStatus;
        private readonly string _continuousOnStatus;
        private readonly string _alarmActive;

        /// <summary>Creates the axis stepper from its properties.</summary>
        public AxisStepper(TwincatCard twincatCard, StepperProperties stepperProperties)
        {
            if (stepperProperties == null)
                throw new ArgumentNullException(nameof(stepperProperties));

            _card = twincatCard;
            Name = stepperProperties.Name;
            EnumName = stepperProperties.EnumName;
            Id = stepperProperties.Id;

            // No AxisStepperDUTName on the card: the stepper has no PLC symbols, and every
            // command logs that it failed.
            string instance = twincatCard?.InstancePath(twincatCard.AxisStepperDUTName);
            if (instance == null)
                return;

            string data = instance + "." + DataArray + "[" + Id + "].";
            string cmd = data + "hmicmd.";
            _enableCmd = cmd + "enable";
            _disableCmd = cmd + "disable";
            _jogPlusCmd = cmd + "jogPlus";
            _jogMinusCmd = cmd + "jogMinus";
            _stopCmd = cmd + "stop";
            _continuousOnCmd = cmd + "continuousOn";
            _resetCmd = data + "in.reset";

            HmiDisplaySymbol = data + "status";
            _enableStatus = HmiDisplaySymbol + ".enableStatus";
            _safeStatus = HmiDisplaySymbol + ".safe";
            _jogPositiveStatus = HmiDisplaySymbol + ".joggingInPosDir";
            _jogNegativeStatus = HmiDisplaySymbol + ".joggingNegDir";
            _continuousOnStatus = HmiDisplaySymbol + ".continuousOnSatus"; // sic: the PLC's member name
            _alarmActive = data + "alarm.alarmActive";
        }

        public string Name { get; }
        public string EnumName { get; }

        /// <summary>Index of the stepper in the PLC's StepperData array.</summary>
        public int Id { get; }

        /// <summary>
        /// Full PLC symbol of the stepper's status struct (typeStepperEL7062FBStatus), for example
        /// MAIN.stepperEL7062call.StepperData[1].status. Null when the card names no AxisStepperDUTName.
        /// </summary>
        public string HmiDisplaySymbol { get; }

        /// <summary>The PLC's alarm latch (alarm.alarmActive), as last read by <see cref="UpdateAxisStepperProperties"/>.</summary>
        public bool Error { get; set; }

        /// <summary>The stepper is jogging in either direction or in continuous-on, as last read.</summary>
        public bool Running { get; set; }

        /// <summary>The drive is powered (status.enableStatus), as last read.</summary>
        public bool Enabled { get; private set; }

        /// <summary>The PLC's safe bit (status.safe), as last read.</summary>
        public bool Safe { get; private set; }

        public bool PositiveDir { get; private set; }

        public bool NegativeDir { get; private set; }

        public bool ContinuousOn { get; private set; }

        /// <summary>Runs forward until <see cref="Stop"/>.</summary>
        public void Forward()
        {
            Run(_jogPlusCmd, nameof(Forward));
        }

        /// <summary>Runs in reverse until <see cref="Stop"/>.</summary>
        public void Reverse()
        {
            Run(_jogMinusCmd, nameof(Reverse));
        }

        /// <summary>Stops the run: stop, held until the next Forward or Reverse.</summary>
        public void Stop()
        {
            WriteCommand(_jogPlusCmd, false, nameof(Stop));
            WriteCommand(_jogMinusCmd, false, nameof(Stop));
            WriteCommand(_stopCmd, true, nameof(Stop));
            WriteCommand(_continuousOnCmd, false, nameof(Stop));
        }

        /// <summary>Pulses in.reset; set back FALSE after <see cref="PulseMs"/>.</summary>
        public void Reset()
        {
            if (!WriteCommand(_resetCmd, true, nameof(Reset)))
                return;

            Thread.Sleep(PulseMs);
            WriteCommand(_resetCmd, false, nameof(Reset));
        }

        /// <summary>Powers the drive: enable, with disable cleared first.</summary>
        public void Enable()
        {
            if (WriteCommand(_enableCmd, false, nameof(Enable)) && WriteCommand(_disableCmd, false, nameof(Enable)))
                WriteCommand(_enableCmd, true, nameof(Enable));
        }

        /// <summary>Removes power: disable, with enable cleared first.</summary>
        public void Disable()
        {
            if (WriteCommand(_enableCmd, false, nameof(Disable)) && WriteCommand(_disableCmd, false, nameof(Disable)))
                WriteCommand(_disableCmd, true, nameof(Disable));
        }

        /// <summary>Reads the stepper's current status and alarm from the PLC.</summary>
        public void UpdateAxisStepperProperties()
        {
            try
            {
                if (string.IsNullOrEmpty(HmiDisplaySymbol) || _card == null)
                    return;

                Enabled = _card.Read<bool>(_enableStatus);
                Safe = _card.Read<bool>(_safeStatus);
                PositiveDir = _card.Read<bool>(_jogPositiveStatus);
                NegativeDir = _card.Read<bool>(_jogNegativeStatus);
                ContinuousOn = _card.Read<bool>(_continuousOnStatus);
                Error = _card.Read<bool>(_alarmActive);
                Running = PositiveDir || NegativeDir || ContinuousOn;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(AxisStepper), nameof(UpdateAxisStepperProperties), "Exception Error", ex.Message);
            }
        }

        /// <summary>
        /// Forward / Reverse as the PLC runs them: clear stop and the other direction, then
        /// request the direction (a one-scan pulse the PLC takes) and latch continuousOn so the
        /// move goes on until <see cref="Stop"/>.
        /// </summary>
        private void Run(string direction, string method)
        {
            string other = direction == _jogPlusCmd ? _jogMinusCmd : _jogPlusCmd;

            if (WriteCommand(_stopCmd, false, method)
                && WriteCommand(other, false, method)
                && WriteCommand(direction, false, method))
            {
                WriteCommand(direction, true, method);
                WriteCommand(_continuousOnCmd, true, method);
            }
        }

        /// <summary>
        /// Writes one command bit without reading it back: the PLC clears some of them itself,
        /// so a read-back could report a write that worked as failed.
        /// </summary>
        private bool WriteCommand(string plcVariable, bool value, string method)
        {
            try
            {
                if (string.IsNullOrEmpty(plcVariable) || _card == null || !_card.WriteNoVerify<bool>(plcVariable, value))
                {
                    Logger.WriteLog(LogType.Error, nameof(AxisStepper), method, "WriteFailed", $"Failed to execute {method}.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(AxisStepper), method, "Exception", ex.ToString());
                return false;
            }
        }
    }
}
