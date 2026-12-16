using Teal.Library.Contracts;
using Teal.Library.Twincat;

namespace Teal.Library.TcpIp
{
    /// <summary>
    /// A vision system (typeVisionFB, FB_VisionSD). The trigger sends the command string to the
    /// camera, and its result is <see cref="SocketDevice.ReceivedData"/>. The PLC has no reset
    /// or clear-buffer bit for it: it clears its buffer itself at every trigger.
    /// </summary>
    public class Vision : SocketDevice
    {
        private readonly string _triggerCommand;

        public Vision(TwincatCard card, VisionProperties properties)
            : base(card, properties, "VisionData")
        {
            _triggerCommand = properties.TriggerCommand ?? string.Empty;
        }

        /// <summary>The command string the PLC sends on the next trigger.</summary>
        public string TriggerCommand { get { return ReadText(".hmicmd.trigger_cmd"); } }

        /// <summary>
        /// Writes the command before the trigger bit is set, because the PLC takes the string on
        /// the scan it sees the trigger. With no command given, the one in the properties is sent.
        /// </summary>
        protected override bool WriteCommand(string command)
        {
            if (string.IsNullOrEmpty(command))
                command = _triggerCommand;

            if (command.Length == 0)
                return true;

            if (WriteText(".hmicmd.trigger_cmd", command))
                return true;

            Fail("Trigger", "the trigger command could not be written");
            return false;
        }
    }
}
