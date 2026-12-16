namespace Teal.Library.Contracts
{
    public interface IVacuum
    {
        string Name { get; }
        string EnumName { get; }
        string VacuumSense { get; }
        string VacuumOutput { get; }
        string BlowOutput { get; }

        /// <summary>Vacuum feedback sensor - whether vacuum was actually achieved.</summary>
        bool IsVacuumOn { get; set; }


        /// <summary>Turns the blow-off on.</summary>
        void BlowOn();

        /// <summary>Turns both vacuum and blow-off off.</summary>
        void Off();

        /// <summary>Turns the vacuum on.</summary>
        void VacuumOn();
    }
}
