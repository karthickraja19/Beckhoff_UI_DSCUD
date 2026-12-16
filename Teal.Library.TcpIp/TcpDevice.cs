using System;
using System.Diagnostics;
using System.Threading;
using Teal.Library.Contracts;
using Teal.Library.Log;
using Teal.Library.Twincat;

namespace Teal.Library.TcpIp
{
    /// <summary>
    /// A scanner or vision. The PLC owns the connection to the device; this class only
    /// sets the PLC's HMI command bits (hmicmd) and reads back what the PLC reports (status,
    /// alarm, out). Connect, Disconnect and Trigger are the three buttons of the TCP/IP page.
    /// </summary>
    /// <remarks>
    /// The PLC acts on hmicmd only while the machine is in manual mode (E_MachineState.MANUAL).
    /// The HMI holds that mode while the page is on screen, so this class does not set it.
    /// A command bit is set to TRUE and the PLC clears it again itself, so it is written
    /// without a read-back.
    ///
    /// The odd spellings in the member names (recived_string, responseTimeOut) are the PLC
    /// declarations verbatim - they have to match.
    /// </remarks>
    public abstract class TcpDevice
    {
        // typeScnFB and typeVisionFB both have these.
        private const string _hmiConnect = ".hmicmd.connect";
        private const string _hmiDisconnect = ".hmicmd.disconnect";
        private const string _statusConnected = ".status.connected";
        private const string _statusBusy = ".status.busy";
        private const string _alarmActive = ".alarm.alarmActive";

        private readonly TwincatCard _card;
        private readonly int _connectTimeout;
        private readonly int _pollInterval;

        /// <param name="arrayName">The array in the PLC block that holds this kind of device, for example ScannerData.</param>
        protected TcpDevice(TwincatCard card, NetworkDeviceProperties properties, string arrayName)
        {
            if (card == null)
                throw new ArgumentNullException(nameof(card));
            if (properties == null)
                throw new ArgumentNullException(nameof(properties));
            if (string.IsNullOrWhiteSpace(properties.InstancePath))
                throw new InvalidOperationException("the card gives no DUT name for this kind of device (CardsConfiguration.json)");

            _card = card;
            _connectTimeout = properties.ConnectTimeout;
            ResponseTimeout = properties.ResponseTimeout;
            _pollInterval = properties.PollIntervalMs > 0 ? properties.PollIntervalMs : 10;

            Name = properties.Name;
            EnumName = string.IsNullOrEmpty(properties.EnumName) ? properties.Name : properties.EnumName;
            Id = properties.Id;
            StationName = properties.StationName;

            // For example MAIN.scannercall.ScannerData[1]
            Instance = properties.InstancePath.Trim() + "." + arrayName + "[" + Id + "]";
        }

        public string Name { get; }
        public string EnumName { get; }
        public int Id { get; }
        public string StationName { get; }

        /// <summary>The device's full PLC symbol, for example MAIN.scannercall.ScannerData[1].</summary>
        public string Instance { get; }

        /// <summary>Milliseconds to wait for a reply after a command.</summary>
        protected int ResponseTimeout { get; }

        /// <summary>
        /// The PLC symbol of the device's status struct (typeScnFBstatus or typeVisionFBstatus).
        /// The HMI subscribes to it for the device's live status.
        /// </summary>
        public string HmiDisplaySymbol { get { return Instance + ".status"; } }

        public bool IsConnected { get { return ReadFlag(_statusConnected); } }
        public bool IsBusy { get { return ReadFlag(_statusBusy); } }
        public bool AlarmActive { get { return ReadFlag(_alarmActive); } }

        /// <summary>
        /// Asks the PLC to open the connection and waits until it reports connected.
        /// Returns true when connected.
        /// </summary>
        public virtual bool Connect()
        {
            if (IsConnected)
                return true;

            if (!Pulse(_hmiConnect, "Connect"))
                return false;

            if (WaitFor(() => IsConnected, _connectTimeout))
                return true;

            Fail("Connect", "did not connect within " + _connectTimeout + " ms");
            return false;
        }

        /// <summary>
        /// Asks the PLC to close the connection and waits until it reports disconnected.
        /// </summary>
        public virtual void Disconnect()
        {
            if (!Pulse(_hmiDisconnect, "Disconnect"))
                return;

            if (!WaitFor(() => !IsConnected, _connectTimeout))
                Fail("Disconnect", "still connected after " + _connectTimeout + " ms");
        }

        /// <summary>
        /// Sends the device's trigger. A scanner reads a barcode, a vision takes its picture and
        /// sends the command if one is given.
        /// </summary>
        public abstract bool Trigger(string command);

        /// <summary>
        /// Triggers the device and waits for its reply. Returns an empty string when nothing came
        /// back in time.
        /// </summary>
        public abstract string TriggerAndRead(string command, int timeoutMs = 0);

        /// <summary>The string the PLC last received from the device. Empty for a device that has none.</summary>
        public abstract string ReceivedData { get; }

        /// <summary>Asks the PLC to clear the device's receive buffer. Does nothing for a device that has none.</summary>
        public virtual bool ClearBuffer()
        {
            return true;
        }

        /// <summary>What the PLC reports as wrong with the device, for the message when a command fails.</summary>
        protected virtual string AlarmText()
        {
            return AlarmActive ? "the PLC reports an alarm" : string.Empty;
        }

        #region PLC access

        /// <summary>Sets one of this device's command bits (for example ".hmicmd.trigger") TRUE.</summary>
        protected bool Pulse(string member, string action)
        {
            if (_card.WriteNoVerify<bool>(Instance + member, true))
                return true;

            Fail(action, member + " could not be written");
            return false;
        }

        /// <summary>Writes a text member of this device (for example ".hmicmd.trigger_cmd").</summary>
        protected bool WriteText(string member, string value)
        {
            return _card.WriteNoVerify<string>(Instance + member, value);
        }

        /// <summary>Waits until the condition is true or the timeout runs out. Returns true if it became true.</summary>
        protected bool WaitFor(Func<bool> condition, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();

            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                if (condition())
                    return true;

                Thread.Sleep(_pollInterval);
            }

            return false;
        }

        protected bool ReadFlag(string member)
        {
            return _card.Read<bool>(Instance + member);
        }

        protected string ReadText(string member)
        {
            return _card.Read<string>(Instance + member) ?? string.Empty;
        }

        protected T ReadValue<T>(string member)
        {
            return _card.Read<T>(Instance + member);
        }

        /// <summary>
        /// Logs why a command failed. The PLC accepts HMI commands in manual mode only, so that is
        /// part of every message, along with whatever alarm the PLC has set.
        /// </summary>
        protected void Fail(string action, string reason)
        {
            string alarm = AlarmText();
            string message = Name + ": " + reason
                + (alarm.Length > 0 ? " (" + alarm + ")" : string.Empty)
                + ". The PLC accepts HMI commands in manual mode only.";

            Logger.WriteLog(LogType.Error, GetType().Name, action, "Error", message);
        }

        #endregion
    }
}
