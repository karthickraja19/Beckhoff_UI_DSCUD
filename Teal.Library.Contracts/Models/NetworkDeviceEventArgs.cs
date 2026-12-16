using System;

namespace Teal.Library.Contracts
{
    /// <summary>
    /// What a TCP/IP device reports - a payload it sent, or the reason a command failed.
    /// Device specific arguments derive from this, so a handler written against the base
    /// keeps working for every component.
    /// </summary>
    public class NetworkDeviceEventArgs : EventArgs
    {
        public string Name { get; set; }
        public NetworkDeviceType DeviceType { get; set; }

        /// <summary>The string the device sent, or the reason the command failed.</summary>
        public string Message { get; set; }

        public uint ErrorCode { get; set; }
        public DateTime Timestamp { get; }

        /// <summary>
        /// Creates the event data for a device, stamped with the current time.
        /// </summary>
        public NetworkDeviceEventArgs(string name, NetworkDeviceType deviceType = NetworkDeviceType.Unknown, string message = "")
        {
            Name = name;
            DeviceType = deviceType;
            Message = message ?? string.Empty;
            Timestamp = DateTime.UtcNow;
        }
    }
}
