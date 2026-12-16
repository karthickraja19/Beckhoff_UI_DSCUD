namespace Teal.Library.Contracts
{
    /// <summary>What a robot I/O point holds.</summary>
    public enum RobotIOType
    {
        Bool,
        Byte,

        /// <summary>A WORD the robot sends as two BYTEs (..._BYTE1 high, ..._BYTE2 low), merged into one.</summary>
        Word
    }

    /// <summary>
    /// One point of a robot's I/O image, with the PLC member's name (a merged word is named
    /// without its _BYTE1 / _BYTE2).
    /// </summary>
    public sealed class RobotIOPoint
    {
        public RobotIOPoint(string name, RobotIOType type, int value)
        {
            Name = name;
            Type = type;
            Value = value;
        }

        public string Name { get; }
        public RobotIOType Type { get; }

        /// <summary>0 or 1 for a Bool; the number for a Byte or Word.</summary>
        public int Value { get; }

        public bool IsOn
        {
            get { return Value != 0; }
        }
    }
}
