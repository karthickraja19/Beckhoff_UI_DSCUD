namespace Teal.Library.Contracts
{
    public class VisionEventArgs : NetworkDeviceEventArgs
    {
        /// <summary>The result the vision sent back. The same string as Message.</summary>
        public string Result
        {
            get { return Message; }
            set { Message = value; }
        }

        /// <summary>
        /// Creates the event data for a vision, with the result it sent back.
        /// </summary>
        public VisionEventArgs(string visionName, string result = "")
            : base(visionName, NetworkDeviceType.Vision, result)
        {
        }
    }
}
