using System.Collections.Generic;
using Teal.Library.Contracts;
using Teal.Library.Twincat;

namespace Teal.Library.TcpIp
{
    /// <summary>
    /// A device the PLC reaches over a TCP socket and sends a command string to - the scanner
    /// and the vision. typeScnFB and typeVisionFB declare the same trigger bit, reply string
    /// and socket alarms, so they are read here once.
    /// </summary>
    public abstract class SocketDevice : TcpDevice
    {
        private const string _hmiTrigger = ".hmicmd.trigger";
        private const string _outReceivedString = ".out.recived_string";

        protected SocketDevice(TwincatCard card, NetworkDeviceProperties properties, string arrayName)
            : base(card, properties, arrayName)
        {
        }

        /// <summary>The string the PLC last received from the device - the barcode or the vision's result.</summary>
        public override string ReceivedData { get { return ReadText(_outReceivedString); } }

        public bool ConnectionTimeoutAlarm { get { return ReadFlag(".alarm.connectionTimeout"); } }
        public bool DisconnectionTimeoutAlarm { get { return ReadFlag(".alarm.disconnectionTimeout"); } }
        public bool ResponseTimeoutAlarm { get { return ReadFlag(".alarm.responseTimeOut"); } }
        public bool TriggerTimeoutAlarm { get { return ReadFlag(".alarm.triggerTimeOut"); } }
        public bool DeviceDisconnectedAlarm { get { return ReadFlag(".alarm.deviceDisconnected"); } }

        /// <summary>
        /// Sends the trigger. <paramref name="command"/> is what the PLC sends to the device, for
        /// a device that takes one (see <see cref="WriteCommand"/>).
        /// </summary>
        public override bool Trigger(string command)
        {
            return WriteCommand(command) && Pulse(_hmiTrigger, "Trigger");
        }

        /// <summary>
        /// Triggers the device and waits for the PLC to receive its reply. Returns an empty string
        /// when nothing came back in time.
        /// </summary>
        /// <remarks>
        /// A reply only counts once the received string has changed since the trigger, so the
        /// previous reply is not mistaken for the new one. The PLC empties the string when a
        /// trigger starts, so the same reply twice in a row is still picked up.
        /// </remarks>
        public override string TriggerAndRead(string command, int timeoutMs = 0)
        {
            string before = ReceivedData;

            if (!Trigger(command))
                return string.Empty;

            bool changed = false;
            string reply = string.Empty;

            bool replied = WaitFor(() =>
            {
                reply = ReceivedData;

                if (reply != before)
                    changed = true;

                return changed && reply.Length > 0;
            }, timeoutMs > 0 ? timeoutMs : ResponseTimeout);

            if (replied)
                return reply;

            Fail("TriggerAndRead", "no reply");
            return string.Empty;
        }

        /// <summary>
        /// Writes the command string the PLC sends on the next trigger. A device that has no
        /// such string (the scanner) leaves this as it is.
        /// </summary>
        protected virtual bool WriteCommand(string command)
        {
            return true;
        }

        protected override string AlarmText()
        {
            var alarms = new List<string>();

            if (ConnectionTimeoutAlarm) alarms.Add("connection timeout");
            if (DisconnectionTimeoutAlarm) alarms.Add("disconnection timeout");
            if (ResponseTimeoutAlarm) alarms.Add("response timeout");
            if (TriggerTimeoutAlarm) alarms.Add("trigger timeout");
            if (DeviceDisconnectedAlarm) alarms.Add("device disconnected");

            return alarms.Count == 0 ? string.Empty : "PLC alarm: " + string.Join(", ", alarms);
        }
    }
}
