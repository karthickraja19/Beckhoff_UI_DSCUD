namespace Teal.Library.Contracts
{
    /// <summary>
    /// A barcode scanner's binding to its PLC function block (FB_ScannerSD). Everything it
    /// needs is on <see cref="NetworkDeviceProperties"/>.
    /// </summary>
    public class ScannerProperties : NetworkDeviceProperties
    {
        public ScannerProperties()
        {
            DeviceType = NetworkDeviceType.Scanner;
        }
    }
}
