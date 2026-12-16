using System.Collections.Generic;

namespace Teal.Library.Contracts
{
    public class CylinderProperties
    {
        public string Name { get; set; }
        public string EnumName { get; set; }

        /// <summary>Index of the cylinder in the PLC's cylinder array (CylinderData[Id]).</summary>
        public int Id { get; set; }
        public string ExtendOutput { get; set; }
        public string RetractOutput { get; set; }
        public List<string> ExtendSenses { get; set; }
        public List<string> RetractSenses { get; set; }
    }
}
