using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{
    public class FiveAxisValidationPoint
    {
        public string Name { get; set; }

        public double A { get; set; }

        public double C { get; set; }

        public double XPredicted { get; set; }

        public double YPredicted { get; set; }

        public double ZPredicted { get; set; }

        /// <summary>The centre distance error E, mm (step 4.3).</summary>
        public double ErrorMm { get; set; }
    }
}
