namespace Teal.Library.Contracts
{
    /// <summary>
    /// The kinds of device the machine talks to over TCP/IP rather than over I/O.
    /// Scanner and Vision have classes so far - the rest are here so config, logging and
    /// the HMI can already name them.
    /// </summary>
    public enum NetworkDeviceType
    {
        Unknown = 0,
        Scanner,

        /// <summary>Not a TCP/IP device any more: the robot is on EtherCAT (TwincatRobot). Kept so Vision keeps its number.</summary>
        Robot,

        /// <summary>
        /// The vision system (camera). It keeps the number Camera used to have, so a value
        /// saved as Camera before now loads as Vision.
        /// </summary>
        Vision,
        Sfca,
        Pdc,
        Printer,
        Generic
    }
}
