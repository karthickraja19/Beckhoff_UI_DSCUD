using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Teal.Library.Contracts;
using Teal.Library.Log;

namespace Teal.Library.Twincat
{
    /// <summary>
    /// A robot on EtherCAT. Its I/O image is the PLC's Robot{Id}_hw_IO_GVL: hwInputs
    /// (<see cref="typeRobotFBHwInputs"/>) and hwOutputs (<see cref="typeRobotFBHwOutputs"/>).
    /// As with the card's ReadAllInput and ReadAllOutput, each read is the whole image in one
    /// ADS read. The points are every member but the spares, with each word the robot sends as
    /// two bytes (..._BYTE1 high, ..._BYTE2 low, as FB_RobotSD merges them) given as one.
    /// </summary>
    /// <remarks>
    /// Connected is FB_RobotSD's heartbeat check, RobotGVL.Robots[Id].status.connected - the
    /// I/O image alone cannot say whether the robot is there. A read the PLC refuses is logged
    /// once, not on every read, until a read works again.
    /// </remarks>
    public class TwincatRobot
    {
        private const string _ioGvl = "Robot{0}_hw_IO_GVL";
        private const string _robots = "RobotGVL.Robots[{0}]";

        private static readonly RobotIOLayout _inputLayout = new RobotIOLayout(typeof(typeRobotFBHwInputs));
        private static readonly RobotIOLayout _outputLayout = new RobotIOLayout(typeof(typeRobotFBHwOutputs));

        private readonly TwincatCard _card;
        private readonly HashSet<string> _failing = new HashSet<string>();

        /// <summary>Creates the robot on the card. Call the card's ConnectCard before reading or writing.</summary>
        public TwincatRobot(TwincatCard card, RobotProperties properties)
        {
            if (card == null)
                throw new ArgumentNullException(nameof(card));
            if (properties == null)
                throw new ArgumentNullException(nameof(properties));
            if (properties.Id < 1)
                throw new ArgumentOutOfRangeException(nameof(properties), "A robot's Id is its number in the PLC, from 1.");

            _card = card;
            Id = properties.Id;
            Name = properties.Name;
            EnumName = string.IsNullOrWhiteSpace(properties.EnumName) ? properties.Name : properties.EnumName;
            StationName = properties.StationName;

            string ioGvl = string.Format(_ioGvl, Id);
            InputSymbol = ioGvl + ".hwInputs";
            OutputSymbol = ioGvl + ".hwOutputs";
            ConnectedSymbol = string.Format(_robots, Id) + ".status.connected";
        }

        public int Id { get; }
        public string Name { get; }
        public string EnumName { get; }
        public string StationName { get; }

        /// <summary>The robot's inputs in the PLC, e.g. Robot1_hw_IO_GVL.hwInputs.</summary>
        public string InputSymbol { get; }

        /// <summary>The robot's outputs in the PLC, e.g. Robot1_hw_IO_GVL.hwOutputs.</summary>
        public string OutputSymbol { get; }

        /// <summary>FB_RobotSD's heartbeat check, e.g. RobotGVL.Robots[1].status.connected.</summary>
        public string ConnectedSymbol { get; }

        /// <summary>The size in bytes of the PLC's typeRobotFBHwInputs this library reads.</summary>
        public int InputSize
        {
            get { return _inputLayout.Size; }
        }

        /// <summary>The size in bytes of the PLC's typeRobotFBHwOutputs this library reads.</summary>
        public int OutputSize
        {
            get { return _outputLayout.Size; }
        }

        /// <summary>The input points, all at 0, without reading the PLC.</summary>
        public IReadOnlyList<RobotIOPoint> InputPoints
        {
            get { return _inputLayout.Points(null); }
        }

        /// <summary>The output points, all at 0, without reading the PLC.</summary>
        public IReadOnlyList<RobotIOPoint> OutputPoints
        {
            get { return _outputLayout.Points(null); }
        }

        /// <summary>
        /// True when the PLC sees the robot's heartbeat. False when the card is not running or
        /// the read fails.
        /// </summary>
        public bool IsConnected
        {
            get
            {
                try
                {
                    if (_card.IsConnected)
                    {
                        bool connected = Convert.ToBoolean(_card.Client.ReadValue(ConnectedSymbol));
                        Recovered("IsConnected");
                        return connected;
                    }
                }
                catch (Exception ex)
                {
                    Failed("IsConnected", ConnectedSymbol, ex);
                }
                return false;
            }
        }

        /// <summary>Every input point but the spares. All at 0 when the card is not running or the read fails.</summary>
        public IReadOnlyList<RobotIOPoint> ReadAllInput()
        {
            return _inputLayout.Points(ReadImage(InputSymbol, _inputLayout.Size, "ReadAllInput"));
        }

        /// <summary>Every output point but the spares. All at 0 when the card is not running or the read fails.</summary>
        public IReadOnlyList<RobotIOPoint> ReadAllOutput()
        {
            return _outputLayout.Points(ReadImage(OutputSymbol, _outputLayout.Size, "ReadAllOutput"));
        }

        /// <summary>
        /// Sets one BOOL output, e.g. SI512_START, without reading it back: FB_RobotSD writes the
        /// outputs every PLC scan, so the next read shows what the PLC made of it. Returns false
        /// for a name that is not a BOOL output, or when the card is not running.
        /// </summary>
        public bool WriteOutput(string name, bool value)
        {
            if (!_outputLayout.IsBool(name))
            {
                Logger.WriteLog(LogType.Error, "Robot", "WriteOutput", "Error", Name + ": " + name + " is not a BOOL output of " + OutputSymbol);
                return false;
            }

            return _card.WriteNoVerify<bool>(OutputSymbol + "." + name, value);
        }

        private byte[] ReadImage(string symbol, int size, string method)
        {
            try
            {
                if (_card.IsConnected)
                {
                    byte[] image = (byte[])_card.Client.ReadAny(symbol, typeof(byte[]), new[] { size });
                    Recovered(method);
                    return image;
                }
            }
            catch (Exception ex)
            {
                Failed(method, symbol, ex);
            }
            return null;
        }

        private void Failed(string method, string symbol, Exception ex)
        {
            bool first;
            lock (_failing)
            {
                first = _failing.Add(method);
            }

            if (first)
                Logger.WriteLog(LogType.Error, "Robot", method, "Exception Error", Name + ": could not read " + symbol + ": " + ex.Message);
        }

        private void Recovered(string method)
        {
            lock (_failing)
            {
                _failing.Remove(method);
            }
        }
    }

    /// <summary>
    /// Where each point is in one of the robot's I/O structs: the members in the order of their
    /// offsets, spares left out, and each ..._BYTE1 / ..._BYTE2 pair as one word.
    /// </summary>
    internal sealed class RobotIOLayout
    {
        private const string _spare = "SPARE";
        private const string _highByte = "_BYTE1";
        private const string _lowByte = "_BYTE2";

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly HashSet<string> _bools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public RobotIOLayout(Type type)
        {
            Size = Marshal.SizeOf(type);

            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Select(f => new { f.Name, f.FieldType, Offset = (int)Marshal.OffsetOf(type, f.Name) })
                .OrderBy(f => f.Offset)
                .ToList();
            var offsets = fields.ToDictionary(f => f.Name, f => f.Offset);

            foreach (var field in fields)
            {
                if (field.Name.IndexOf(_spare, StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                int other;
                if (field.Name.EndsWith(_highByte) && offsets.TryGetValue(Word(field.Name, _highByte) + _lowByte, out other))
                {
                    _entries.Add(new Entry(Word(field.Name, _highByte), RobotIOType.Word, field.Offset, other));
                    continue;
                }

                // Merged into its _BYTE1 above.
                if (field.Name.EndsWith(_lowByte) && offsets.ContainsKey(Word(field.Name, _lowByte) + _highByte))
                    continue;

                if (field.FieldType == typeof(bool))
                {
                    _entries.Add(new Entry(field.Name, RobotIOType.Bool, field.Offset, -1));
                    _bools.Add(field.Name);
                }
                else if (field.FieldType == typeof(byte))
                {
                    _entries.Add(new Entry(field.Name, RobotIOType.Byte, field.Offset, -1));
                }
                else
                {
                    throw new NotSupportedException(type.Name + "." + field.Name + " is a " + field.FieldType.Name
                        + "; the robot I/O structs hold only BOOL and BYTE.");
                }
            }
        }

        /// <summary>The struct's size in bytes.</summary>
        public int Size { get; }

        public bool IsBool(string name)
        {
            return name != null && _bools.Contains(name);
        }

        /// <summary>The points with their values in <paramref name="image"/>; all 0 when it is null.</summary>
        public IReadOnlyList<RobotIOPoint> Points(byte[] image)
        {
            var points = new List<RobotIOPoint>(_entries.Count);
            foreach (Entry entry in _entries)
                points.Add(new RobotIOPoint(entry.Name, entry.Type, entry.Value(image)));
            return points;
        }

        private static string Word(string name, string suffix)
        {
            return name.Substring(0, name.Length - suffix.Length);
        }

        private sealed class Entry
        {
            private readonly int _offset;
            private readonly int _lowOffset;

            public Entry(string name, RobotIOType type, int offset, int lowOffset)
            {
                Name = name;
                Type = type;
                _offset = offset;
                _lowOffset = lowOffset;
            }

            public string Name { get; }
            public RobotIOType Type { get; }

            public int Value(byte[] image)
            {
                int value = Byte(image, _offset);
                if (Type == RobotIOType.Word)
                    return (value << 8) | Byte(image, _lowOffset);
                if (Type == RobotIOType.Bool)
                    return value != 0 ? 1 : 0;
                return value;
            }

            private static int Byte(byte[] image, int offset)
            {
                return image != null && offset >= 0 && offset < image.Length ? image[offset] : 0;
            }
        }
    }
}
