namespace Teal.Library.Contracts
{
    public class VacuumProperties
    {
        public string EnumName { get; set; }
        public string Name { get; set; }

        /// <summary>Index of the vacuum in the PLC's vacuum array (vacuumdata[Id]).</summary>
        public int Id { get; set; }
        public string VacuumSense { get; set; }
        public string VacuumOutput { get; set; }
        public string BlowOutput { get; set; }

    }
}
