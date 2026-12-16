namespace Teal.Library.Contracts
{
    /// <summary>
    /// A vision system's binding to its PLC function block (FB_VisionSD). Everything else it
    /// needs is on <see cref="NetworkDeviceProperties"/>.
    /// </summary>
    public class VisionProperties : NetworkDeviceProperties
    {
        public VisionProperties()
        {
            DeviceType = NetworkDeviceType.Vision;
        }

        /// <summary>
        /// The string the PLC sends to trigger a read, when the caller gives none. Kept here so
        /// the HMI does not repeat it at every call site.
        /// </summary>
        public string TriggerCommand { get; set; } = string.Empty;
    }
}
