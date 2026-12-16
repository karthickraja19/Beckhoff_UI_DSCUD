using System;
using System.Collections.Generic;

namespace Teal.Library.Contracts
{
    public class InterlockResult
    {
        public bool CanProceed { get; set; }

        public List<String> Failures { get; set; }
    }
}
