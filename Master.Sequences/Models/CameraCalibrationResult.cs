using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{
    public class CameraCalibrationResult
    {
        public double Rms { get; set; }

        public double Fx { get; set; }

        public double Fy { get; set; }

        public double Cx { get; set; }

        public double Cy { get; set; }

        /// <summary>k1, k2, p1, p2, k3 (OpenCV's order).</summary>
        public double[] Distortion { get; set; }

        /// <summary>Per image: the plate's rotation vector (Rodrigues) and translation in the camera frame, mm.</summary>
        public double[][] Rvecs { get; set; }

        public double[][] Tvecs { get; set; }

        public double[,] CameraMatrix
        {
            get { return new[,] { { Fx, 0, Cx }, { 0, Fy, Cy }, { 0, 0, 1 } }; }
        }
    }
}
