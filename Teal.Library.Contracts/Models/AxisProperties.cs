namespace Teal.Library.Contracts
{
    public class AxisProperties
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string EnumName { get; set; }
        public double Pulse { get; set; }
        public double NegativeLimit { get; set; }
        public double PositiveLimit { get; set; }
        public double Velocity { get; set; }
        public double Acceleration { get; set; }
        public double Deceleration { get; set; }
        public int Timeout { get; set; }
        public bool Homed { get; set; }
        public MotorType Type { get; set; }
    }
}
