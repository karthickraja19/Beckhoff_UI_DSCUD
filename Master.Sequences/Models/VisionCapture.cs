using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{

    public class VisionCapture
    {
        public int Index { get; set; }
        public double XPosition { get; set; }
        public double YPosition { get; set; }
        public bool Ok { get; set; }
        public double[][] Points { get; set; }
    }
}
