using System;
using Teal.Library.Contracts;
using Teal.Library.Twincat;

namespace Teal.Library.TcpIp
{
    /// <summary>
    /// Turns a device's properties into the object behind it, so the Connect, Disconnect and
    /// Trigger buttons work on one <see cref="TcpDevice"/> whatever was selected.
    /// </summary>
    public static class TcpDeviceFactory
    {
        /// <summary>
        /// Creates the Scanner or Vision that matches the properties (ScannerProperties or
        /// VisionProperties). Throws NotSupportedException for a device type with no class yet.
        /// </summary>
        public static TcpDevice Create(TwincatCard card, NetworkDeviceProperties properties)
        {
            switch (properties.DeviceType)
            {
                case NetworkDeviceType.Scanner:
                    return new Scanner(card, (ScannerProperties)properties);

                case NetworkDeviceType.Vision:
                    return new Vision(card, (VisionProperties)properties);

                default:
                    throw new NotSupportedException(properties.DeviceType + " has no class yet.");
            }
        }
    }
}
