using System;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.Servo
{
    /// <summary>
    /// A servo axis run by the PLC's FB_ServoSD. The card's {DBName}.{ServoDUTName} is the
    /// PLC's FB_ServoMapping instance (MAIN.servocall), which holds every servo in two arrays
    /// indexed by <see cref="Id"/>: servoItf[Id] (SERVO_INTERFACE) takes the HMI commands and
    /// servo[Id] (FB_ServoSD) reports HMI_DISPLAY (SERVO_SD_HMI_DISPLAY).
    /// The PLC only takes HMI commands while the axis's module is in MANUAL; Stop is taken in
    /// every mode.
    /// </summary>
    /// "servocall.servo[1].ServoInterface.HMI_CMD.bSERVO_ENABLE"
    public class AxisServo : IAxis
    {
        // Member names inside the PLC's FB_ServoMapping.
        private const string InterfaceArray = "servoItf";
        private const string ServoArray = "servo";

        private readonly TwincatCard _card;

        // Command Variables - under servoItf[Id].HMI_CMD
        private readonly string _onCmd;
        private readonly string _offCmd;
        private readonly string _resetCmd;
        private readonly string _stopCmd;

        private readonly string _homeCmd;
        private readonly string _homeVelocityVar;

        private readonly string _jogForwardCmd;
        private readonly string _jogBackwardCmd;
        private readonly string _jogVelocityVar;
        private readonly string _jogAccVar;
        private readonly string _jogDecVar;

        private readonly string _moveAbsoluteCmd;
        private readonly string _absolutePositionVar;
        private readonly string _absoluteVelocityVar;
        private readonly string _absoluteAccVar;
        private readonly string _absoluteDecVar;

        private readonly string _moveRelativeCmd;
        private readonly string _relativePositionVar;
        private readonly string _relativeVelocityVar;

        // Status Variables - under servo[Id].HMI_DISPLAY
        private readonly string _homedVar;
        private readonly string _enabledVar;
        private readonly string _axisErrorVar;
        private readonly string _positiveLimitVar;
        private readonly string _negativeLimitVar;
        private readonly string _homeSensorVar;
        private readonly string _axisRunningVar;
        private readonly string _currentPositionVar;
        private readonly string _currentVelocityVar;

        public AxisServo(TwincatCard twincatCard, AxisProperties properties)
        {
            _card = twincatCard ?? throw new ArgumentNullException(nameof(twincatCard));

            if (properties == null)
                throw new ArgumentNullException(nameof(properties));

            Id = properties.Id;
            Name = properties.Name;
            EnumName = properties.EnumName;
            Pulse = properties.Pulse;
            NegativeLimit = properties.NegativeLimit;
            PositiveLimit = properties.PositiveLimit;
            Velocity = properties.Velocity;
            Acceleration = properties.Acceleration;
            Deceleration = properties.Deceleration;
            Timeout = properties.Timeout;
            Type = properties.Type;

            // No ServoDUTName on the card: the servo has no PLC symbols, and every command
            // logs that it failed.
            string instance = _card.InstancePath(_card.ServoDUTName);
            if (instance == null)
                return;

            // Full ADS path, e.g. MAIN.servocall.servoItf[1].HMI_CMD. - ADS needs the whole
            // path; servoItf[1] alone only resolves inside FB_ServoMapping.
            string cmd = instance + "." + InterfaceArray + "[" + Id + "].HMI_CMD.";
            _onCmd = cmd + "bSERVO_ENABLE";
            _offCmd = cmd + "bSERVO_DISABLE";
            _resetCmd = cmd + "bCLEAR_ERROR";
            _stopCmd = cmd + "uHOME_CMD.bSTOP";

            _homeCmd = cmd + "uHOME_CMD.bHOME_CMD";
            _homeVelocityVar = cmd + "uHOME_CMD.rHOME_VELOCITY";

            _jogForwardCmd = cmd + "uJOG_CMD.bSERVO_JOG_FOR";
            _jogBackwardCmd = cmd + "uJOG_CMD.bSERVO_JOB_BAC";
            _jogVelocityVar = cmd + "uJOG_CMD.rJOG_VELOCITY";
            _jogAccVar = cmd + "uJOG_CMD.rAcc";
            _jogDecVar = cmd + "uJOG_CMD.rDec";

            _moveAbsoluteCmd = cmd + "uABS_CMD.bABS_MOVE_CMD";
            _absolutePositionVar = cmd + "uABS_CMD.rABS_POSITION";
            _absoluteVelocityVar = cmd + "uABS_CMD.rABS_VELOCITY";
            _absoluteAccVar = cmd + "uABS_CMD.rAcc";
            _absoluteDecVar = cmd + "uABS_CMD.rDec";

            _moveRelativeCmd = cmd + "uREL_CMD.bREL_MOVE_CMD";
            _relativePositionVar = cmd + "uREL_CMD.rREL_POSITION";
            _relativeVelocityVar = cmd + "uREL_CMD.rREL_VELOCITY";

            HmiDisplaySymbol = instance + "." + ServoArray + "[" + Id + "].HMI_DISPLAY";
            string display = HmiDisplaySymbol + ".";
            _homedVar = display + "bAXIS_HOMED";
            _enabledVar = display + "bAXIS_ENABLE";
            _axisErrorVar = display + "bAXIS_ERROR";
            _positiveLimitVar = display + "bPOS_LMT";
            _negativeLimitVar = display + "bNEG_LMT";
            _homeSensorVar = display + "bAXIS_HOME";
            _axisRunningVar = display + "bAXIS_RUNNING";
            _currentPositionVar = display + "lAXIS_CUR_POS";
            _currentVelocityVar = display + "lAXIS_CUR_VELOCITY";
        }

        public int Id { get; }
        public string Name { get; }
        public string EnumName { get; }

        public double Pulse { get; }
        public double NegativeLimit { get; }
        public double PositiveLimit { get; }
        public double Velocity { get; }
        public double Acceleration { get; }
        public double Deceleration { get; }
        public int Timeout { get; }
        public MotorType Type { get; }

        /// <summary>
        /// Full PLC symbol of the axis's status struct (SERVO_SD_HMI_DISPLAY), for example
        /// MAIN.servocall.servo[1].HMI_DISPLAY. Null when the card names no ServoDUTName.
        /// </summary>
        public string HmiDisplaySymbol { get; }

        public bool Homed { get; set; }
        public bool Enabled { get; set; }
        public bool AxisError { get; set; }
        public bool PositiveLimitSense { get; set; }
        public bool NegativeLimitSense { get; set; }
        public bool HomeSense { get; set; }
        public bool AxisRunning { get; set; }
        public double CurrentPosition { get; set; }
        public double CurrentVelocity { get; set; }

        public void On()
        {
            PulseCommand(_onCmd, nameof(On));
        }

        public void Off()
        {
            PulseCommand(_offCmd, nameof(Off));
        }

        public void Reset()
        {
            PulseCommand(_resetCmd, nameof(Reset));
        }

        public void Stop()
        {
            PulseCommand(_stopCmd, nameof(Stop));
        }

        public void Home(double velocity)
        {
            _card.Write<double>(_homeVelocityVar, velocity);
            PulseCommand(_homeCmd, nameof(Home));
        }

        /// <summary>The PLC has one stop for homing and moves, so this is <see cref="Stop"/>.</summary>
        public void HomeStop()
        {
            PulseCommand(_stopCmd, nameof(HomeStop));
        }

        /// <summary>Jogs forward until <see cref="JogForwardStop"/> - the PLC jogs while the bit is TRUE.</summary>
        public void JogForward(double velocity = -1)
        {
            if (velocity < 0)
                velocity = Velocity;

            _card.Write<double>(_jogVelocityVar, velocity);
            _card.Write<double>(_jogAccVar, Acceleration);
            _card.Write<double>(_jogDecVar, Deceleration);

            WriteCommand(_jogForwardCmd, true, nameof(JogForward));
        }

        /// <summary>Jogs backward until <see cref="JogBackwardStop"/> - the PLC jogs while the bit is TRUE.</summary>
        public void JogBackward(double velocity = -1)
        {
            if (velocity < 0)
                velocity = Velocity;

            _card.Write<double>(_jogVelocityVar, velocity);
            _card.Write<double>(_jogAccVar, Acceleration);
            _card.Write<double>(_jogDecVar, Deceleration);

            WriteCommand(_jogBackwardCmd, true, nameof(JogBackward));
        }

        public void JogForwardStop()
        {
            WriteCommand(_jogForwardCmd, false, nameof(JogForwardStop));
        }

        public void JogBackwardStop()
        {
            WriteCommand(_jogBackwardCmd, false, nameof(JogBackwardStop));
        }

        /// <summary>
        /// Moves to the position. The PLC refuses it (alarm E117) until the axis is homed.
        /// The axis's Acceleration and Deceleration go to the PLC with it (rAcc / rDec); 0 means
        /// the PLC uses the NC axis defaults.
        /// </summary>
        public void MoveAbsolute(double position, double velocity = -1)
        {
            try
            {
                if (velocity < 0)
                    velocity = Velocity;

                // Position and velocity first: the PLC takes them in the cycle it sees the command bit.
                _card.Write<double>(_absoluteVelocityVar, velocity);
                _card.Write<double>(_absoluteAccVar, Acceleration);
                _card.Write<double>(_absoluteDecVar, Deceleration);
                _card.Write<double>(_absolutePositionVar, position);

                PulseCommand(_moveAbsoluteCmd, nameof(MoveAbsolute));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(
                    LogType.Error,
                    nameof(AxisServo),
                    nameof(MoveAbsolute),
                    "Exception",
                    ex.ToString());
            }
        }

        public void MoveRelative(double position, double velocity = -1)
        {
            try
            {
                if (velocity < 0)
                    velocity = Velocity;

                _card.Write<double>(_relativeVelocityVar, velocity);
                _card.Write<double>(_relativePositionVar, position);

                PulseCommand(_moveRelativeCmd, nameof(MoveRelative));
            }
            catch (Exception ex)
            {
                Logger.WriteLog(
                    LogType.Error,
                    nameof(AxisServo),
                    nameof(MoveRelative),
                    "Exception",
                    ex.ToString());
            }
        }

        public void UpdateAxisProperties()
        {
            try
            {
                Homed = _card.Read<bool>(_homedVar);
                Enabled = _card.Read<bool>(_enabledVar);
                AxisError = _card.Read<bool>(_axisErrorVar);
                PositiveLimitSense = _card.Read<bool>(_positiveLimitVar);
                NegativeLimitSense = _card.Read<bool>(_negativeLimitVar);
                HomeSense = _card.Read<bool>(_homeSensorVar);
                AxisRunning = _card.Read<bool>(_axisRunningVar);

                CurrentPosition = _card.Read<double>(_currentPositionVar);
                CurrentVelocity = _card.Read<double>(_currentVelocityVar);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(
                    LogType.Error,
                    nameof(AxisServo),
                    nameof(UpdateAxisProperties),
                    "Exception",
                    ex.ToString());
            }
        }

        /// <summary>
        /// Sets a command bit the PLC clears once it has taken it, so it is not read back -
        /// a read-back would report a failure for a write that worked.
        /// </summary>
        private void PulseCommand(string plcVariable, string method)
        {
            WriteCommand(plcVariable, true, method, verify: false);
        }

        private void WriteCommand(string plcVariable, bool value, string method, bool verify = true)
        {
            try
            {
                bool written = !string.IsNullOrEmpty(plcVariable)
                    && (verify ? _card.Write<bool>(plcVariable, value) : _card.WriteNoVerify<bool>(plcVariable, value));
                if (!written)
                {
                    Logger.WriteLog(
                        LogType.Error,
                        nameof(AxisServo),
                        method,
                        "WriteFailed",
                        $"Failed to execute {method}.");
                    return;
                }

                Logger.WriteLog(
                    LogType.Info,
                    nameof(AxisServo),
                    method,
                    "Success",
                    $"{method} executed successfully.");
            }
            catch (Exception ex)
            {
                Logger.WriteLog(
                    LogType.Error,
                    nameof(AxisServo),
                    method,
                    "Exception",
                    ex.ToString());
            }
        }
    }
}
