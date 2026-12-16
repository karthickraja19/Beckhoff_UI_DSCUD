using System;
using System.Threading;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.Stepper
{
    /// <summary>
    /// A stepper driven through I/O (conveyor style): the PLC's FB_StepperSD with
    /// config.baxisstepper FALSE. The card's {DBName}.{StepperDUTName} is the PLC's
    /// FB_StepperMapping instance (MAIN.steppercall), which holds every stepper's ST_STEPPER in
    /// stepperdata[Id] and runs it with stepper[Id]. It runs at its drive's own speed until it
    /// is stopped.
    /// </summary>
    /// <remarks>
    /// The PLC takes the HMI commands (stepperdata[Id].hmicmd) only while the stepper's module
    /// is in MANUAL, and keeps each one as written - it clears none of them except bfwd/brev on
    /// bstop. So every command here also clears the commands that would override it:
    /// Forward/Reverse latch until Stop, and Stop holds bstop until the next Forward or Reverse.
    /// The HMI has no on or off for it (hmicmd.benable/bdisable are not written).
    /// </remarks>
    public class IOStepper : IStepper
    {
        // Member name inside the PLC's FB_StepperMapping.
        private const string DataArray = "stepperdata";

        // Long enough for the PLC to see the reset bit before it is cleared again.
        private const int PulseMs = 200;

        private readonly TwincatCard _card;
        private bool _isError;
        private bool _isRunning;

        //PLC Command Variables - under stepperdata[Id].hmicmd
        private readonly string _forwardCmd;
        private readonly string _reverseCmd;
        private readonly string _stopCmd;
        private readonly string _resetCmd;

        //PLC Status Variables - under stepperdata[Id].status
        private readonly string _plcError;
        private readonly string _plcRunning;

        //PLC Parameter - stepperdata[Id].par.fMvelocity (LREAL, % of the drive's speed range)
        private readonly string _manualVelocity;

        /// <summary>Lowest and highest manual velocity the PLC takes, in % of the drive's speed range.</summary>
        public const double MinVelocity = 0;
        public const double MaxVelocity = 100;

        /// <summary>
        /// Creates the I/O stepper from its properties.
        /// </summary>
        public IOStepper(TwincatCard twincatCard, StepperProperties stepperProperties)
        {
            if (stepperProperties == null)
                throw new ArgumentNullException(nameof(stepperProperties));

            _card = twincatCard;
            Name = stepperProperties.Name;
            EnumName = stepperProperties.EnumName;
            Id = stepperProperties.Id;

            // No StepperDUTName on the card: the stepper has no PLC symbols, and every command
            // logs that it failed.
            string instance = twincatCard?.InstancePath(twincatCard.StepperDUTName);
            if (instance == null)
                return;

            string data = instance + "." + DataArray + "[" + Id + "].";
            string cmd = data + "hmicmd.";
            _forwardCmd = cmd + "bfwd";
            _reverseCmd = cmd + "brev";
            _stopCmd = cmd + "bstop";
            _resetCmd = cmd + "breset";
            _manualVelocity = data + "par.fMvelocity";

            HmiDisplaySymbol = data + "status";
            _plcError = HmiDisplaySymbol + ".berror";
            _plcRunning = HmiDisplaySymbol + ".bbusy";
        }

        public string Name { get; }
        public string EnumName { get; }

        /// <summary>Index of the stepper in the PLC's stepperdata array.</summary>
        public int Id { get; }

        /// <summary>
        /// Full PLC symbol of the stepper's status struct (ST_STEPPER_STATUS), for example
        /// MAIN.steppercall.stepperdata[1].status. Null when the card names no StepperDUTName.
        /// </summary>
        public string HmiDisplaySymbol { get; }

        public bool Error
        {
            get { return _isError; }
            set { _isError = value; }
        }

        /// <summary>The PLC's run latch (status.bbusy): TRUE from Forward or Reverse until Stop.</summary>
        public bool Running
        {
            get { return _isRunning; }
            set { _isRunning = value; }
        }

        /// <summary>
        /// The velocity the PLC jogs the stepper with in MANUAL (par.fMvelocity), in % of the
        /// drive's speed range (0-100; FB_StepperMapping turns it into the EL7047's velocity
        /// output), as last read by <see cref="UpdateIOStepperProperties"/> or written by
        /// <see cref="SetManualVelocity"/>. NaN until either has worked.
        /// </summary>
        public double ManualVelocity { get; private set; } = double.NaN;

        /// <summary>
        /// Writes the MANUAL jog velocity (par.fMvelocity) and reads it back. The PLC uses it on
        /// its next cycle, so a stepper already running changes speed at once.
        /// </summary>
        /// <param name="percent">% of the drive's speed range, <see cref="MinVelocity"/> to <see cref="MaxVelocity"/>.</param>
        /// <returns>False when the value is out of range or the write did not take.</returns>
        public bool SetManualVelocity(double percent)
        {
            if (double.IsNaN(percent) || percent < MinVelocity || percent > MaxVelocity)
            {
                Logger.WriteLog(LogType.Error, nameof(IOStepper), nameof(SetManualVelocity), "OutOfRange",
                    $"{EnumName}: velocity {percent} is outside {MinVelocity}-{MaxVelocity} %.");
                return false;
            }

            try
            {
                if (string.IsNullOrEmpty(_manualVelocity) || _card == null || !_card.Write<double>(_manualVelocity, percent))
                {
                    Logger.WriteLog(LogType.Error, nameof(IOStepper), nameof(SetManualVelocity), "WriteFailed",
                        $"Failed to write {_manualVelocity ?? "par.fMvelocity"}.");
                    return false;
                }

                ManualVelocity = percent;
                return true;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(IOStepper), nameof(SetManualVelocity), "Exception", ex.ToString());
                return false;
            }
        }

        /// <summary>Runs forward until <see cref="Stop"/>.</summary>
        public void Forward()
        {
            if (WriteCommand(_stopCmd, false, nameof(Forward)) && WriteCommand(_reverseCmd, false, nameof(Forward)))
                WriteCommand(_forwardCmd, true, nameof(Forward));
        }

        /// <summary>Runs in reverse until <see cref="Stop"/>.</summary>
        public void Reverse()
        {
            if (WriteCommand(_stopCmd, false, nameof(Reverse)) && WriteCommand(_forwardCmd, false, nameof(Reverse)))
                WriteCommand(_reverseCmd, true, nameof(Reverse));
        }

        /// <summary>Stops the run: bstop, held until the next Forward or Reverse.</summary>
        public void Stop()
        {
            WriteCommand(_forwardCmd, false, nameof(Stop));
            WriteCommand(_reverseCmd, false, nameof(Stop));
            WriteCommand(_stopCmd, true, nameof(Stop));
        }

        /// <summary>Pulses breset: the PLC does not clear it, so it is set back FALSE after <see cref="PulseMs"/>.</summary>
        public void Reset()
        {
            if (!WriteCommand(_resetCmd, true, nameof(Reset)))
                return;

            Thread.Sleep(PulseMs);
            WriteCommand(_resetCmd, false, nameof(Reset));
        }

        /// <summary>Reads the stepper's current running and error state and its manual velocity from the PLC.</summary>
        public void UpdateIOStepperProperties()
        {
            try
            {
                if (string.IsNullOrEmpty(HmiDisplaySymbol) || _card == null)
                    return;

                Error = _card.Read<bool>(_plcError);
                Running = _card.Read<bool>(_plcRunning);
                ManualVelocity = _card.Read<double>(_manualVelocity);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(IOStepper), nameof(UpdateIOStepperProperties), "Exception Error", ex.Message);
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
                    Logger.WriteLog(LogType.Error, nameof(IOStepper), method, "WriteFailed", $"Failed to execute {method}.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, nameof(IOStepper), method, "Exception", ex.ToString());
                return false;
            }
        }
    }
}
