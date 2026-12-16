using System.Collections.Generic;

namespace Teal.Library.Contracts
{
    public interface ICylinder
    {
        string Name { get; }
        string EnumName { get; }
        string ExtendName { get; }
        string RetractName { get; }
        List<string> ExtendSenses { get; }
        List<string> RetractSenses { get; }
        bool IsExtended { get; }
        bool IsRetracted { get; }
        bool IsSafeToExtend { get; }
        bool IsSafeToRetract { get; }

        /// <summary>Extends the cylinder.</summary>
        void Extend();

        /// <summary>Retracts the cylinder.</summary>
        void Retract();

        /// <summary>Withdraws any extend or retract request. True when the PLC took the write.</summary>
        bool Stop();
    }
}
