namespace Teal.Library.Contracts
{
    public interface IAxis
    {
        int Id { get; }
        string Name { get; }
        string EnumName { get; }
        double Pulse { get;}
        double Velocity { get; }
        double Acceleration { get; }
        double Deceleration { get; }
        MotorType Type { get; }
        bool Homed { set; get; }
        bool Enabled { set; get; }
        bool AxisError { set; get; }
        bool PositiveLimitSense { set; get; }
        bool NegativeLimitSense { set; get; }
        bool HomeSense { set; get; }
        bool AxisRunning { set; get; }
        double CurrentPosition { set; get; }
        double CurrentVelocity { set; get; }

        /// <summary>Turns the axis on.</summary>
        void On();

        /// <summary>Turns the axis off.</summary>
        void Off();

        /// <summary>Clears the axis error.</summary>
        void Reset();

        /// <summary>Stops the axis.</summary>
        void Stop();

        /// <summary>Moves to the given position at the given velocity.</summary>
        void MoveAbsolute(double position, double velocity);

        /// <summary>Moves by the given distance at the given velocity.</summary>
        void MoveRelative(double position, double velocity);

        /// <summary>Starts jogging forward at the given velocity.</summary>
        void JogForward(double velocity);

        /// <summary>Stops the forward jog.</summary>
        void JogForwardStop();

        /// <summary>Starts jogging backward at the given velocity.</summary>
        void JogBackward(double velocity);

        /// <summary>Stops the backward jog.</summary>
        void JogBackwardStop();

        /// <summary>Stops homing.</summary>
        void HomeStop();

        /// <summary>Starts homing at the given velocity.</summary>
        void Home(double velocity);
    }
}
