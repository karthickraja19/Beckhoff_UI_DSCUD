using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{
    public class KinematicParameters
    {
        public double A0 { get; set; }

        public double C0 { get; set; }

        /// <summary>C axis centre Y, mm.</summary>
        public double YC0 { get; set; }

        /// <summary>Eccentricity of the target about the C axis at C = C0, mm.</summary>
        public double Rx { get; set; }

        public double Ry { get; set; }

        /// <summary>A axis pivot, mm.</summary>
        public double XA { get; set; }

        public double ZA { get; set; }

        /// <summary>A to C lever arm, mm.</summary>
        public double Lx { get; set; }

        public double Lz { get; set; }

        /// <summary>M_hand_eye, 3 x 4, as fitted by estimateAffine3D (step 2): -gantry = R * camera + t.</summary>
        public double[,] HandEye { get; set; }

        /// <summary>R_hand_eye = M_hand_eye[:, :3], the rotation steps 3 and 4 use.</summary>
        public double[,] Rotation { get; set; }

        /// <summary>RMS difference, degrees, between the A / C angles the camera saw and the ones the images were taken at.</summary>
        public double AngleMismatchDegrees { get; set; }

        /// <summary>The A and C angles seen in images 12 to 36 (step 3.1), degrees.</summary>
        public double[] AList { get; set; }

        public double[] CList { get; set; }

        public List<string> Warnings { get; } = new List<string>();
    }
}
