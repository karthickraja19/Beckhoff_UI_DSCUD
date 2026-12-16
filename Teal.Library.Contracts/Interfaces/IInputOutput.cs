namespace Teal.Library.Contracts
{
    public interface IInputOutput
    {
        int InputCount { get; }
        int OutputCount { get; }

        /// <summary>Reads a digital input.</summary>
        bool ReadDI(int inputBit);

        /// <summary>Reads back the state of a digital output.</summary>
        bool ReadDO(int outputBit);

        /// <summary>Turns a digital output on or off.</summary>
        bool WriteDO(int outputBit,bool value);
        bool[] ReadAllInput();
        bool[] ReadAllOutput();
    }
}
