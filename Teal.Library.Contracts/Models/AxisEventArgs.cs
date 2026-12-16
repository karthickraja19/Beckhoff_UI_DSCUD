using System;

namespace Teal.Library.Contracts
{
    public class AxisEventArgs : EventArgs
    {
        public string AxisName { get; }
        public DateTime Timestamp { get; }

        /// <summary>
        /// Creates the event data for an axis, stamped with the current time.
        /// </summary>
        public AxisEventArgs(string axisName)
        {
            AxisName = axisName;
            Timestamp = DateTime.UtcNow;
        }
    }
}
