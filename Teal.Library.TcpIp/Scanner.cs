using Teal.Library.Contracts;
using Teal.Library.Twincat;

namespace Teal.Library.TcpIp
{
    /// <summary>
    /// A barcode scanner (typeScnFB, FB_ScannerSD). The trigger is fixed in the PLC - it sends
    /// LON to the reader - so the command string of <see cref="Trigger"/> is ignored, and the
    /// barcode that comes back is <see cref="SocketDevice.ReceivedData"/>.
    /// </summary>
    public class Scanner : SocketDevice
    {
        public Scanner(TwincatCard card, ScannerProperties properties)
            : base(card, properties, "ScannerData")
        {
        }

        /// <summary>The reader's error code, empty when clear (alarm.errCode is a STRING, not a number).</summary>
        public string ErrorCode { get { return ReadText(".alarm.errCode"); } }

        /// <summary>The text for <see cref="ErrorCode"/>.</summary>
        public string ErrorText { get { return ReadText(".alarm.errString"); } }

        /// <summary>The PLC sends BCLR to the reader.</summary>
        public override bool ClearBuffer()
        {
            return Pulse(".hmicmd.clrBuffer", "ClearBuffer");
        }

        /// <summary>The PLC sends RESET to the reader. It does not clear the PLC's alarms.</summary>
        public bool ResetReader()
        {
            return Pulse(".hmicmd.reset", "ResetReader");
        }

        /// <summary>The PLC sends BUSYSTAT; the answer arrives in ReceivedData.</summary>
        public bool CheckBusy()
        {
            return Pulse(".hmicmd.chkBusy", "CheckBusy");
        }

        /// <summary>The PLC sends KEYENCE; the answer arrives in ReceivedData.</summary>
        public bool CheckVersion()
        {
            return Pulse(".hmicmd.chkVersion", "CheckVersion");
        }
    }
}
