using System;
using System.Collections.Generic;

namespace Teal.Library.Contracts
{
    public class InterlockEventArgs : EventArgs
    {
        public string Name { get; set; }
        public List<String> Failures { get; set; }

        /// <summary>
        /// Creates the event data for a move that an interlock blocked, with the reasons.
        /// </summary>
        public InterlockEventArgs(string name, List<String> failures)
        {
            Name = name;
            Failures = failures;
        }
    }
}
