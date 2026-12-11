using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{
    public class FiveAxisResult
    {
        public int Station { get; set; }

        public DateTime FinishedUtc { get; set; }

        public double Z0 { get; set; }

        public double A0 { get; set; }

        public double C0 { get; set; }

        // Step 1.4
        public double CameraRms { get; set; }

        public double Fx { get; set; }

        public double Fy { get; set; }

        public double Cx { get; set; }

        public double Cy { get; set; }

        /// <summary>k1, k2, p1, p2, k3.</summary>
        public double[] Distortion { get; set; }

        // Step 2: M_hand_eye = [R | t], 3 x 4
        public double[][] HandEye { get; set; }

        // Step 3.2
        public double YC0 { get; set; }

        public double Rx { get; set; }

        public double Ry { get; set; }

        public double XA { get; set; }

        public double ZA { get; set; }

        public double Lx { get; set; }

        public double Lz { get; set; }

        // Step 4
        public List<FiveAxisValidationPoint> Validation { get; set; } = new List<FiveAxisValidationPoint>();

        public double ErrorMax { get; set; }

        public double ErrorAverage { get; set; }

        /// <summary>Things the operator should know about the numbers (a large camera RMS, an A / C angle mismatch).</summary>
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
