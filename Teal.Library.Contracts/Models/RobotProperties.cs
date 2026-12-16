namespace Teal.Library.Contracts
{
    /// <summary>
    /// A robot on EtherCAT. Its I/O image is the PLC's Robot{Id}_hw_IO_GVL (hwInputs, hwOutputs),
    /// and FB_RobotSD runs it as RobotGVL.Robots[Id]. The PLC arrays start at 1.
    /// </summary>
    public class RobotProperties
    {
        public string Name { get; set; }

        /// <summary>Key the application looks the robot up by. Falls back to Name.</summary>
        public string EnumName { get; set; }

        /// <summary>The robot's number in the PLC: Robot{Id}_hw_IO_GVL and RobotGVL.Robots[Id].</summary>
        public int Id { get; set; }

        public string StationName { get; set; }
    }
}
