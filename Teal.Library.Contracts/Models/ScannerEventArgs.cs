namespace Teal.Library.Contracts
{
    public class ScannerEventArgs : NetworkDeviceEventArgs
    {
        /// <summary>The barcode the scanner read. The same string as Message.</summary>
        public string Code
        {
            get { return Message; }
            set { Message = value; }
        }

        /// <summary>
        /// Creates the event data for a scanner, with the barcode it read.
        /// </summary>
        public ScannerEventArgs(string scannerName, string code = "")
            : base(scannerName, NetworkDeviceType.Scanner, code)
        {
        }
    }
}
