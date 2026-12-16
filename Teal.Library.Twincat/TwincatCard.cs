using System;
using System.Collections.Generic;
using Teal.Library.Contracts;
using Teal.Library.Contracts.Enum;
using Teal.Library.Contracts.Models;
using Teal.Library.Log;
using TwinCAT.Ads;

namespace Teal.Library.Twincat
{
    public class TwincatCard : ICard, IInputOutput
    {
        private string _connectionId;
        private string _dbName;
        private int _portNo;
        private string _servoDUTName;
        private string _stepperDUTName;
        private string _axisStepperDUTName;
        private string _cylinderDUTName;
        private string _vacuumDUTName;
        private int _inputCount;
        private int _outputCount;
        private const string _dot = ".";
        public bool[] Input;
        public bool[] Output;
        AdsClient client = new AdsClient();

        // The last card state that was logged - null until the first check.
        private readonly object _stateLock = new object();
        private bool? _lastLoggedRunning;

        // The standard blocks' digital IO: GVL_Inputs.Inputs / GVL_Outputs.Outputs, ARRAY[1..n] OF BOOL.
        private const string DefaultInputArray = "GVL_Inputs.Inputs";
        private const string DefaultOutputArray = "GVL_Outputs.Outputs";
        private readonly string _inputArray;
        private readonly string _outputArray;
        private readonly int _ioFirstIndex;
        private readonly IoImage _inputImage;
        private readonly IoImage _outputImage;

        /// <summary>
        /// Creates the card from its properties. Call ConnectCard before reading or writing.
        /// </summary>
        public TwincatCard(CardProperties cardProperties)
        {
            if (cardProperties == null)
                throw new ArgumentNullException(nameof(cardProperties));
            _connectionId = cardProperties.ConnectionId;
            _dbName = cardProperties.DBName;
            _portNo = cardProperties.PortNo;
            _servoDUTName = cardProperties.ServoDUTName;
            _stepperDUTName = cardProperties.StepperDUTName;
            _axisStepperDUTName = cardProperties.AxisStepperDUTName;
            _vacuumDUTName = cardProperties.VacuumDUTName;
            _cylinderDUTName = cardProperties.CylinderDUTName;
            _inputCount = cardProperties.InputCount;
            _outputCount = cardProperties.OutputCount;
            _inputArray = string.IsNullOrWhiteSpace(cardProperties.InputArray) ? DefaultInputArray : cardProperties.InputArray.Trim();
            _outputArray = string.IsNullOrWhiteSpace(cardProperties.OutputArray) ? DefaultOutputArray : cardProperties.OutputArray.Trim();
            _ioFirstIndex = cardProperties.IOFirstIndex;
            _inputImage = new IoImage(_inputArray, _inputCount, "InputCount", "ReadAllInput");
            _outputImage = new IoImage(_outputArray, _outputCount, "OutputCount", "ReadAllOutput");
            Input = new bool[Math.Max(0, _inputCount)];
            Output = new bool[Math.Max(0, _outputCount)];
        }

        /// <summary>The PLC's ARRAY OF BOOL the digital inputs are read from, e.g. GVL_Inputs.Inputs.</summary>
        public string InputArray
        {
            get { return _inputArray; }
        }

        /// <summary>The PLC's ARRAY OF BOOL the digital outputs are read from and written to, e.g. GVL_Outputs.Outputs.</summary>
        public string OutputArray
        {
            get { return _outputArray; }
        }

        /// <summary>The first index of both IO arrays: input and output bit 0 is this element.</summary>
        public int IOFirstIndex
        {
            get { return _ioFirstIndex; }
        }
        public string ConnectionId
        {
            get { return _connectionId; }
        }
        public string DBName
        {
            get { return _dbName; }
        }
        public int PortNo
        {
            get { return _portNo; }
        }
        public AdsClient Client
        {
            get { return client; }
        }
        public string StepperDUTName
        {
            get { return _stepperDUTName; }
        }

        /// <summary>The PLC's FB_Stepper_EL7062_Mapping instance (EL7062 axis steppers); empty when the card has none.</summary>
        public string AxisStepperDUTName
        {
            get { return _axisStepperDUTName; }
        }
        public string ServoDUTName
        {
            get { return _servoDUTName; }
        }
        public string CylinderDUTName
        {
            get { return _cylinderDUTName; }
        }
        public string VacuumDUTName
        {
            get { return _vacuumDUTName; }
        }
        public int InputCount
        {
            get { return _inputCount; }
        }
        public int OutputCount
        {
            get { return _outputCount; }
        }

        /// <summary>
        /// The PLC instance that holds one kind of device: {DBName}.{dutName}, for example
        /// MAIN.servocall, or dutName alone when DBName is empty. Null when dutName is empty,
        /// so a device kind the card does not name has no PLC symbols.
        /// </summary>
        public string InstancePath(string dutName)
        {
            if (string.IsNullOrWhiteSpace(dutName))
                return null;
            return string.IsNullOrWhiteSpace(_dbName) ? dutName.Trim() : _dbName.Trim() + _dot + dutName.Trim();
        }

        /// <summary>
        /// True when the PLC can be reached and is in Run state. Every read and write checks
        /// this, so it only logs when the state changes - not on every call.
        /// </summary>
        public bool IsConnected
        {
            get
            {
                try
                {
                    bool running = Client.ReadState().AdsState == AdsState.Run;
                    LogStateChange(running, running ? "Card is running." : "Card is not running.");
                    return running;
                }
                catch (Exception ex)
                {
                    LogStateChange(false, "Card is not reachable: " + ex.Message);
                    return false;
                }
            }
        }

        /// <summary>
        /// Writes the card state to the log, but only when it is different from the last
        /// state logged. Polling the PLC then logs one line when the card goes down or comes
        /// back, instead of one line per read.
        /// </summary>
        private void LogStateChange(bool running, string message)
        {
            lock (_stateLock)
            {
                if (_lastLoggedRunning == running)
                {
                    return;
                }
                _lastLoggedRunning = running;
            }

            if (running)
            {
                Logger.WriteLog(LogType.Info, "Card", "IsConnected", "", message);
            }
            else
            {
                Logger.WriteLog(LogType.Error, "Card", "IsConnected", "Error", message);
            }
        }

        /// <summary>
        /// Connects to the PLC over ADS. Returns true when the PLC is in Run state.
        /// </summary>
        public bool ConnectCard()
        {
            try
            {
                Client.Connect(_connectionId, _portNo);
                var server = Client.ReadState();
                if (server.AdsState == AdsState.Run)
                {
                    Logger.WriteLog(LogType.Info, "Card", "ConnectCard()", "", "card is Connected");
                    return true;
                }
                Logger.WriteLog(LogType.Info, "Card", "ConnectCard()", "Error", "Card is not Connected");
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "ConnectCard()", "Exception Error", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Disconnects from the PLC. Returns false if the card was not connected.
        /// </summary>
        public bool DisconnectCard()
        {
            try
            {
                if (IsConnected)
                {
                    Client.Disconnect();
                    var server = Client.ReadState();
                    if (server.AdsState == AdsState.Stop)
                    {
                        Logger.WriteLog(LogType.Info, "Card", "DisconnectCard()", "Error", "card disconnected");
                        return true;
                    }
                    Logger.WriteLog(LogType.Error, "Card", "DisconnectCard()", "Error", "card not closed");
                    return false;
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "DisconnectCard()", "Exception Error", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Reads a PLC variable by its symbol name. Returns the type's default value
        /// (false, 0 or null) if the card is not running or the read fails. The card going
        /// down is logged once by IsConnected, not here.
        /// </summary>
        public T Read<T>(string value)
        {
            try
            {
                if (IsConnected)
                {
                    return (T)Convert.ChangeType(Client.ReadValue(value), typeof(T));
                }
                return default(T);
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "Read<T>()", "Exception Error", ex.Message);
                return default(T);
            }
        }

        /// <summary>
        /// Writes a PLC variable and reads it back. Returns true only if the value read
        /// back matches the value written.
        /// </summary>
        public bool Write<T>(string value, T writeValue)
        {
            try
            {
                if (IsConnected)
                {
                    Client.WriteValue(value, writeValue);
                    T readBack = Read<T>(value);
                    return EqualityComparer<T>.Default.Equals(readBack, writeValue);
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "Write<T>()", "Exception Error", ex.ToString());
                return false;
            }
        }

        /// <summary>
        /// Writes a PLC variable without reading it back. Use it for command bits the PLC
        /// clears by itself - a read-back would report a failure for a write that worked.
        /// </summary>
        public bool WriteNoVerify<T>(string value, T writeValue)
        {
            try
            {
                if (IsConnected)
                {
                    Client.WriteValue(value, writeValue);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "WriteNoVerify<T>()", "Exception Error", ex.ToString());
                return false;
            }
        }

        /// <summary>
        /// Asks the PLC to turn on all servo axes. Returns the value of that bit read back
        /// from the PLC.
        /// </summary>
        public bool OnAllAxes()
        {
            try
            {
                if (IsConnected)
                {
                    Client.WriteValue(_dbName + _dot + _servoDUTName + CommonCommunicateVariable.OnAllAxes.ToString(), true);
                    return (bool)Client.ReadValue(_dbName + _dot + _servoDUTName + CommonCommunicateVariable.OnAllAxes.ToString());
                }
                return false;
            }
            catch (Exception)
            {
                Logger.WriteLog(LogType.Error, "Card", "OnAllAxes", "Exception Error", "Failed to On all Axis");
                return false;
            }
        }

        /// <summary>
        /// Reads one digital input: element IOFirstIndex + inputBit of InputArray.
        /// False when the card is not running or the read fails.
        /// </summary>
        public bool ReadDI(int inputBit)
        {
            try
            {
                if (inputBit >= 0 && IsConnected)
                {
                    return Read<bool>(Element(_inputArray, inputBit));
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "ReadDI", "Exception Error", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Reads back one digital output: element IOFirstIndex + outputBit of OutputArray.
        /// False when the card is not running or the read fails.
        /// </summary>
        public bool ReadDO(int outputBit)
        {
            try
            {
                if (outputBit >= 0 && IsConnected)
                {
                    return Read<bool>(Element(_outputArray, outputBit));
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "ReadDO", "Exception Error", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Sets one digital output - element IOFirstIndex + outputBit of OutputArray - and
        /// reads it back. True only when the PLC holds the value written.
        /// </summary>
        public bool WriteDO(int outputBit, bool value)
        {
            try
            {
                if (outputBit >= 0 && IsConnected)
                {
                    return Write<bool>(Element(_outputArray, outputBit), value);
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "WriteDO", "Exception Error", ex.Message);
                return false;
            }
        }
        /// <summary>
        /// Every digital input in one ADS read, indexed by input bit (element IOFirstIndex of
        /// InputArray is bit 0): InputCount of them, or as many as the PLC declares when that
        /// is fewer or InputCount is 0. All off when the card is not running or the read fails.
        /// </summary>
        public bool[] ReadAllInput()
        {
            try
            {
                Input = ReadArray(_inputImage);
                return Input;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "ReadAllInput", "Exception Error", ex.Message);
                return Input;
            }
        }

        /// <summary>As <see cref="ReadAllInput"/>, for OutputArray and OutputCount.</summary>
        public bool[] ReadAllOutput()
        {
            try
            {
                Output = ReadArray(_outputImage);
                return Output;
            }
            catch (Exception ex)
            {
                Logger.WriteLog(LogType.Error, "Card", "ReadAllOutput", "Exception Error", ex.Message);
                return Output;
            }
        }

        private string Element(string array, int bit)
        {
            return array + "[" + (_ioFirstIndex + bit) + "]";
        }

        /// <summary>
        /// Reads the first elements of a PLC ARRAY OF BOOL in one ADS read. The count is the
        /// configured one cut to what the PLC declares (a BOOL is one byte), so a configured
        /// count larger than the array does not fail every read; that is logged once. A
        /// failing read is logged once until a read works again.
        /// </summary>
        private bool[] ReadArray(IoImage image)
        {
            int count = Math.Max(0, image.Configured);
            try
            {
                if (!IsConnected)
                    return new bool[count];

                if (image.Declared <= 0)
                    image.Declared = Client.ReadSymbol(image.Symbol).ByteSize;

                if (image.Configured <= 0 || image.Configured > image.Declared)
                {
                    if (image.Configured > image.Declared && !image.ReportedCount)
                    {
                        image.ReportedCount = true;
                        Logger.WriteLog(LogType.Error, "Card", image.Method, "Count",
                            image.CountName + " is " + image.Configured + " but the PLC declares " + image.Symbol
                            + " with " + image.Declared + " elements; reading " + image.Declared + ".");
                    }
                    count = image.Declared;
                }

                bool[] values = count > 0 ? Client.ReadAny<bool[]>(image.Symbol, new[] { count }) : new bool[0];
                image.Failing = false;
                return values;
            }
            catch (Exception ex)
            {
                image.Declared = 0;   // asked again next time: a new PLC program can change the array
                if (!image.Failing)
                {
                    image.Failing = true;
                    Logger.WriteLog(LogType.Error, "Card", image.Method, "Exception Error", image.Symbol + ": " + ex.Message);
                }
            }
            return new bool[count];
        }

        /// <summary>One of the two IO arrays and what the card has learnt about it.</summary>
        private sealed class IoImage
        {
            public IoImage(string symbol, int configured, string countName, string method)
            {
                Symbol = symbol;
                Configured = configured;
                CountName = countName;
                Method = method;
            }

            public string Symbol { get; }
            public int Configured { get; }
            public string CountName { get; }
            public string Method { get; }

            /// <summary>Elements the PLC declares; 0 until asked, and after a failed read.</summary>
            public int Declared { get; set; }
            public bool ReportedCount { get; set; }
            public bool Failing { get; set; }
        }
    }
}
