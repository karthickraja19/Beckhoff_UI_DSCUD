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

        /// <summary>M_hand_eye, 3 x 4: gantry = R * camera + t, as fitted (step 2).</summary>
        public double[,] HandEye { get; set; }

        /// <summary>The rotation steps 3 and 4 use: the fitted R_hand_eye, made a proper rotation and, when needed, turned 180 deg about the camera axis.</summary>
        public double[,] Rotation { get; set; }

        public bool HandEyeFlipped { get; set; }

        /// <summary>True when A and C were read as R = Ry(A) * Rz(C) instead of the SOP's Y / Z Euler angles of RQDecomp3x3.</summary>
        public bool AOuterAngles { get; set; }

        /// <summary>RMS difference, degrees, between the A / C angles the camera saw and the ones the images were taken at.</summary>
        public double AngleMismatchDegrees { get; set; }

        /// <summary>The A and C angles seen in images 10 to 34 (step 3.1), degrees.</summary>
        public double[] AList { get; set; }

        public double[] CList { get; set; }

        public List<string> Warnings { get; } = new List<string>();
    }
}
