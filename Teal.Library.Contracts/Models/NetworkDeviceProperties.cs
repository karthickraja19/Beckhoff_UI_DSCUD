namespace Teal.Library.Contracts
{
    /// <summary>
    /// Everything the library needs to bind a TCP/IP device (scanner, vision) to its
    /// PLC function block. One class per device type derives from this and fills in the
    /// defaults it knows - see <see cref="ScannerProperties"/> and <see cref="VisionProperties"/>.
    /// </summary>
    public class NetworkDeviceProperties
    {
        public string Name { get; set; }

        /// <summary>Key the application looks the device up by. Falls back to Name.</summary>
        public string EnumName { get; set; }

        /// <summary>The device's index in the PLC array that holds its kind of device. The PLC arrays start at 1.</summary>
        public int Id { get; set; }

        public NetworkDeviceType DeviceType { get; set; } = NetworkDeviceType.Unknown;

        /// <summary>
        /// The PLC block that maps this kind of device, for example MAIN.scannercall. The
        /// library adds the array name and <see cref="Id"/> itself.
        /// </summary>
        public string InstancePath { get; set; }

        /// <summary>
        /// Milliseconds to wait for the PLC to report the connection. The PLC gives up after
        /// its own 5 s (par.connectTimeOut), so this is a little longer: the PLC's alarm is set
        /// by the time the library gives up.
        /// </summary>
        public int ConnectTimeout { get; set; } = 6000;

        /// <summary>Milliseconds to wait for a reply after a command (the PLC's par.triggerTimeOut is 5 s).</summary>
        public int ResponseTimeout { get; set; } = 6000;

        /// <summary>How often to re-read the PLC while waiting on it.</summary>
        public int PollIntervalMs { get; set; } = 10;

        public string StationName { get; set; }
    }
}
