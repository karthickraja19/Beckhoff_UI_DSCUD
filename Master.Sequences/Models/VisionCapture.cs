using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{

    public class VisionCapture
    {
        /// <summary>The image number (1 to 34) the answer is for.</summary>
        public int Index { get; set; }

        /// <summary>1 = positioning OK, 0 = NG.</summary>
        public bool Ok { get; set; }

        /// <summary>The dots' pixel positions P1 .. Pn: [n][u, v].</summary>
        public double[][] Points { get; set; } = new double[0][];
    }
}
