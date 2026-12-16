namespace Teal.Library.Contracts
{
    public interface ICard
    {
        string ConnectionId { get; }
        string DBName { get; }
        int PortNo { get; }
        bool IsConnected { get; }

        /// <summary>Connects to the card. Returns true when it is running.</summary>
        bool ConnectCard();

        /// <summary>Disconnects from the card.</summary>
        bool DisconnectCard();
        T Read<T>(string value);
        bool Write<T>(string value, T writeValue);
        bool ReadDI(int inputBit);
        bool ReadDO(int outputBit);

        bool WriteDO(int outputBit, bool value);
    }
}
