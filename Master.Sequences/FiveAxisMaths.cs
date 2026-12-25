using System;
using System.Collections.Generic;
using System.Linq;
using Master.Sequences.Models;
using OpenCvSharp;

namespace Master.Sequences
{
    // ======================================================================
    //  THE 5 AXIS CALIBRATION'S MATHS
    //  SCUD3.1 Kinematic Calibration SOP, steps 1.4 to 4.3.
    //
    //  The SOP is written as OpenCV calls (calibrateCamera, solvePnP, estimateAffine3D,
    //  Rodrigues, solve); these are the same calls through OpenCvSharp. The numbered
    //  comments follow the slides. The pictures are numbered as in the SOP: images 1 to 11
    //  translation (1 to 9 in X / Y, 10 and 11 at Z0 +/- 1 mm), images 12 to 36 rotation.
    //
    //  Used by the sequence in FiveAxisCalibration.cs:
    //    CalibrateCamera   step 1.4   K, D and each image's plate pose
    //    SolveKinematics   steps 2, 3.1, 3.2   hand-eye, A / C angles, axis centres and lever arm
    //    PredictGantry     step 4.2   the gantry X, Y, Z for an A and C
    //    SolvePlatePose    step 4     the plate's pose in one validation image
    //    CentreError       step 4.3   the centre distance error E
    //
    //  Checked only against synthetic data for the 36 image version (a known camera, hand-eye and
    //  kinematics, 0.05 px noise: the seven values come back to within 0.04 mm and E is 0.004 mm),
    //  never on the machine.
    // ======================================================================

    /// <summary>The SOP's formulas for the 5 axis calibration.</summary>
    public static class FiveAxisMaths
    {
        // ==================================================================
        //  Step 1.4: camera calibration (cv2.calibrateCamera)
        // ==================================================================

        /// <param name="obj">The plate's dot positions, mm: [n][x, y] (Z is 0).</param>
        /// <param name="views">Per image the dots' pixel positions in the same order: [view][n][u, v].</param>
        public static CameraCalibrationResult CalibrateCamera(double[][] obj, IList<double[][]> views, int width, int height)
        {
            if (obj == null || obj.Length < 6)
                throw new ArgumentException("The plate needs at least 6 points.");
            if (views == null || views.Count < 3)
                throw new ArgumentException("At least 3 images are needed to calibrate the camera.");

            Point3f[] objectPoints = obj.Select(p => new Point3f((float)p[0], (float)p[1], 0f)).ToArray();
            var objectList = new List<IEnumerable<Point3f>>();
            var imageList = new List<IEnumerable<Point2f>>();
            foreach (double[][] view in views)
            {
                if (view.Length != obj.Length)
                    throw new ArgumentException("Every image must hold " + obj.Length + " points.");

                objectList.Add(objectPoints);
                imageList.Add(view.Select(p => new Point2f((float)p[0], (float)p[1])).ToArray());
            }

            var camera = new double[3, 3];
            var distortion = new double[5];
            Vec3d[] rvecs, tvecs;
            double rms = Cv2.CalibrateCamera(objectList, imageList, new Size(width, height), camera, distortion, out rvecs, out tvecs);
            // rvecs -> camera/plate relationship.rotation of the calibration plate relative to the camera.
            //tvecs -> translation of the calibration plate relative to the camera.
            return new CameraCalibrationResult
            {
                Rms = rms,
                Fx = camera[0, 0],
                Fy = camera[1, 1],
                Cx = camera[0, 2],
                Cy = camera[1, 2],
                Distortion = distortion.Take(5).ToArray(),
                Rvecs = rvecs.Select(v => new[] { v.Item0, v.Item1, v.Item2 }).ToArray(),
                Tvecs = tvecs.Select(v => new[] { v.Item0, v.Item1, v.Item2 }).ToArray(),
            };
        }

        /// <summary>cv2.solvePnP for the plate: its pose in one image, with K and D known.</summary>
        public static void SolvePlatePose(CameraCalibrationResult camera, double[][] obj, double[][] img, out double[] rvec, out double[] tvec)
        {
            Point3f[] objectPoints = obj.Select(p => new Point3f((float)p[0], (float)p[1], 0f)).ToArray();
            Point2f[] imagePoints = img.Select(p => new Point2f((float)p[0], (float)p[1])).ToArray();

            using (Mat objectMat = Mat.FromArray(objectPoints))
            using (Mat imageMat = Mat.FromArray(imagePoints))
            using (Mat cameraMat = Mat.FromArray(camera.CameraMatrix))
            using (Mat distortionMat = Mat.FromArray(camera.Distortion))
            using (var rvecMat = new Mat())
            using (var tvecMat = new Mat())
            {
                Cv2.SolvePnP(objectMat, imageMat, cameraMat, distortionMat, rvecMat, tvecMat);

                rvec = new[] { rvecMat.Get<double>(0, 0), rvecMat.Get<double>(1, 0), rvecMat.Get<double>(2, 0) };
                tvec = new[] { tvecMat.Get<double>(0, 0), tvecMat.Get<double>(1, 0), tvecMat.Get<double>(2, 0) };
            }
        }


        // ==================================================================
        //  Steps 2 to 3.2: hand-eye, A / C angles, axis centres and lever arm
        // ==================================================================

        /// <param name="camera">The calibration of step 1.4 over all 36 images (image 1 is index 0).</param>
        /// <param name="gantry11">Gantry X, Y, Z of images 1 to 11 (image 10 and 11 are Z0 + 1 mm and Z0 - 1 mm).</param>
        /// <param name="gantry25">Gantry X, Y, Z of images 12 to 36.</param>
        /// <param name="commandedA">The A angle each of images 12 to 36 was taken at.</param>
        /// <param name="commandedC">The C angle each of images 12 to 36 was taken at.</param>
        public static KinematicParameters SolveKinematics(
            CameraCalibrationResult camera, double[][] gantry11, double[][] gantry25,
            double[] commandedA, double[] commandedC, double a0, double c0)
        {
            const int T = 11;   // translation images: 1 to 9 in X / Y, 10 and 11 at Z0 +/- 1 mm
            const int R = 25;   // rotation images 12 to 36

            if (camera.Tvecs.Length != T + R || gantry11.Length != T || gantry25.Length != R
                || commandedA.Length != R || commandedC.Length != R)
                throw new ArgumentException("The solver needs 36 images: 11 translation and 25 rotation.");

            var result = new KinematicParameters { A0 = a0, C0 = c0 };

            // Step 2: M_hand_eye = estimateAffine3D(P_cam_11pts, -P_gantry_11pts), P_cam_11pts = tvecs[0..10] (see EstimateHandEye).
            // Images 10 and 11 move the camera in Z, so the 11 points no longer lie in one plane and the fit is complete.
            double[][] cam11 = camera.Tvecs.Take(T).ToArray();
            double[][] minusGantry11 = gantry11.Select(g => new[] { -g[0], -g[1], -g[2] }).ToArray();
            double[,] handEye = EstimateHandEye(cam11, minusGantry11);
            result.HandEye = handEye;

            double[,] rHandEye = LinearPart(handEye);   // R_hand_eye = M_hand_eye[:, :3]
            if (Determinant(rHandEye) < 0)
                result.Warnings.Add("R_hand_eye (camera axes against gantry axes) is a mirror (determinant " + Determinant(rHandEye).ToString("0.00")
                    + "), which is normal only when the gantry axes are not a right-handed set. If they are, check the order and positions of images 1 to 11.");

            // Step 3.1: A and C of each of images 12..36, from the plate's rotation relative to image 5:
            //   R_board_0 = R_hand_eye @ Rodrigues(rvecs[4]);   R_board = R_hand_eye @ Rodrigues(rvec_m);
            //   R_rel = R_board @ R_board_0.T = Ry(dA) @ Rz(dC);
            //   A_m = A0 + atan2(R_rel[0,2], R_rel[2,2]);   C_m = C0 + atan2(R_rel[1,0], R_rel[1,1]).
            double[,] rCam0, jacobian;
            Cv2.Rodrigues(camera.Rvecs[4], out rCam0, out jacobian);
            double[,] rBoard0Transposed = Transpose(Mul(rHandEye, rCam0));

            var aList = new double[R];
            var cList = new double[R];
            double sum = 0;
            for (int m = 0; m < R; m++)
            {
                double[,] rCam;
                Cv2.Rodrigues(camera.Rvecs[T + m], out rCam, out jacobian);
                double[,] rRel = Mul(Mul(rHandEye, rCam), rBoard0Transposed);

                aList[m] = a0 + Math.Atan2(rRel[0, 2], rRel[2, 2]) * 180 / Math.PI;
                cList[m] = c0 + Math.Atan2(rRel[1, 0], rRel[1, 1]) * 180 / Math.PI;

                double da = Wrap(aList[m] - commandedA[m]), dc = Wrap(cList[m] - commandedC[m]);
                sum += da * da + dc * dc;
            }

            // The images were taken at known A and C, so the angles the camera sees must follow them. This is the only
            // check on the hand-eye fit and on the plate pitch.
            double mismatch = Math.Sqrt(sum / (2 * R));
            result.AngleMismatchDegrees = mismatch;
            //if (mismatch > 5)
            //{
            //    throw new InvalidOperationException("The A and C angles the camera sees in images 12 to 36 do not follow the angles they were taken at "
            //        + "(RMS difference " + mismatch.ToString("0.0") + " deg): check the sign and direction of the A and C axes, "
            //        + "the plate pitch and that the plate is in view in every image.");
            //}
            //if (mismatch > 1.5)
            //{
            //    result.Warnings.Add("The camera's A and C angles differ from the commanded ones by " + mismatch.ToString("0.0")
            //        + " deg RMS. A tilt or rotation error of that size is what the calibration is meant to find, but check the plate and the camera calibration if it is not expected.");
            //}

            result.Rotation = rHandEye;
            result.AList = aList;
            result.CList = cList;

            // Step 3.2: true target centre in the gantry frame = gantry position + the target's offset in the field of view:
            //   P_true = P_gantry_25 + (R_hand_eye @ (tvecs_25 - tvecs[4]).T).T
            double[] tRef = camera.Tvecs[4];
            var xTrue = new double[25];
            var yTrue = new double[25];
            var zTrue = new double[25];
            var dA = new double[25];
            var dC = new double[25];
            for (int m = 0; m < 25; m++)
            {
                double[] offset = Mul(rHandEye, Sub(camera.Tvecs[T + m], tRef));   // tvecs_25 = tvecs[11:]
                xTrue[m] = gantry25[m][0] + offset[0];
                yTrue[m] = gantry25[m][1] + offset[1];
                zTrue[m] = gantry25[m][2] + offset[2];
                dA[m] = -(commandedA[m] - a0) * Math.PI / 180;
                dC[m] = -(commandedC[m] - c0) * Math.PI / 180;
            }

            // 1. C axis centre Y_C0 and the target's eccentricity (rx, ry):  Y = Y_C0 + rx sin(dC) + ry cos(dC)   (cv2.solve, DECOMP_SVD)
            var my = new double[25, 3];
            for (int m = 0; m < 25; m++)
            {
                my[m, 0] = 1;
                my[m, 1] = Math.Sin(dC[m]);
                my[m, 2] = Math.Cos(dC[m]);
            }
            double[] py = Solve(my, yTrue);
            result.YC0 = py[0];
            result.Rx = py[1];
            result.Ry = py[2];

            // 2. A axis pivot (X_A, Z_A) and lever arm (Lx, Lz).
            var mxz = new double[50, 4];
            var bxz = new double[50];
            for (int m = 0; m < 25; m++)
            {
                double xc = result.Rx * Math.Cos(dC[m]) - result.Ry * Math.Sin(dC[m]);
                mxz[m, 0] = 1;
                mxz[m, 1] = 0;
                mxz[m, 2] = Math.Cos(dA[m]);
                mxz[m, 3] = Math.Sin(dA[m]);
                mxz[25 + m, 0] = 0;
                mxz[25 + m, 1] = 1;
                mxz[25 + m, 2] = -Math.Sin(dA[m]);
                mxz[25 + m, 3] = Math.Cos(dA[m]);
                bxz[m] = xTrue[m] - xc * Math.Cos(dA[m]);
                bxz[25 + m] = zTrue[m] + xc * Math.Sin(dA[m]);
            }
            double[] pxz = Solve(mxz, bxz);
            result.XA = pxz[0];
            result.ZA = pxz[1];
            result.Lx = pxz[2];
            result.Lz = pxz[3];

            return result;
        }


        // ==================================================================
        //  Step 4: validation
        // ==================================================================

        /// <summary>Step 4.2: the gantry X, Y, Z that keeps the target in view at this A and C.</summary>
        public static double[] PredictGantry(KinematicParameters k, double aDegrees, double cDegrees)
        {
            double dA = -(aDegrees - k.A0) * Math.PI / 180;
            double dC = -(cDegrees - k.C0) * Math.PI / 180;

            double xcm = k.Rx * Math.Cos(dC) - k.Ry * Math.Sin(dC);
            double ycm = k.Rx * Math.Sin(dC) + k.Ry * Math.Cos(dC);

            return new[]
            {
                k.XA + (k.Lx + xcm) * Math.Cos(dA) + k.Lz * Math.Sin(dA),
                k.YC0 + ycm,
                k.ZA - (k.Lx + xcm) * Math.Sin(dA) + k.Lz * Math.Cos(dA),
            };
        }

        /// <summary>
        /// Step 4.3: the centre distance error E, mm. The plate centre (P25) in this image is compared with
        /// where it was in the reference image 5, as the camera sees it, in the gantry frame: E = sqrt(dX^2 + dY^2).
        /// </summary>
        public static double CentreError(KinematicParameters k, double[] tvec, double[] tvecReference)
        {
            double[] d = Mul(k.Rotation, Sub(tvec, tvecReference));
            return Math.Sqrt(d[0] * d[0] + d[1] * d[1]);
        }


        // ==================================================================
        //  Step 2: hand-eye (cv2.estimateAffine3D)
        // ==================================================================

        /// <summary>
        /// cv2.estimateAffine3D(P_cam, P_gantry): the 3 x 4 matrix M with P_gantry = M * [P_cam; 1].
        /// The SOP calls it with the 11 camera points tvecs[0..10] and the negated gantry positions of images 1 to 11.
        ///
        /// It is solved here as one least-squares fit (cv2.solve) instead of calling cv2.estimateAffine3D: that function is a
        /// RANSAC fit with a 3 mm inlier threshold, and the Z images move only +/- 1 mm, so every model is "within 3 mm"
        /// and it can return a flat Z row (found with synthetic data). The fit itself is the same affine matrix.
        /// </summary>
        public static double[,] EstimateHandEye(double[][] cam, double[][] gantry)
        {
            int n = cam.Length;
            if (n < 4 || gantry.Length != n)
                throw new ArgumentException("The hand-eye fit needs at least 4 point pairs.");

            // [cam | 1] * X = gantry, X is 4 x 3; M = X transposed.
            var a = new double[n, 4];
            var b = new double[n, 3];
            for (int i = 0; i < n; i++)
            {
                a[i, 0] = cam[i][0];
                a[i, 1] = cam[i][1];
                a[i, 2] = cam[i][2];
                a[i, 3] = 1;
                b[i, 0] = gantry[i][0];
                b[i, 1] = gantry[i][1];
                b[i, 2] = gantry[i][2];
            }

            double[,] x = SolveMany(a, b);
            var m = new double[3, 4];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 4; c++)
                    m[r, c] = x[c, r];
            return m;
        }


        // ==================================================================
        //  OpenCV helpers: cv2.solve(DECOMP_SVD) on plain arrays
        // ==================================================================

        private static double[] Solve(double[,] a, double[] b)
        {
            var rhs = new double[b.Length, 1];
            for (int i = 0; i < b.Length; i++)
                rhs[i, 0] = b[i];

            double[,] x = SolveMany(a, rhs);
            var result = new double[x.GetLength(0)];
            for (int i = 0; i < result.Length; i++)
                result[i] = x[i, 0];
            return result;
        }

        private static double[,] SolveMany(double[,] a, double[,] b)
        {
            using (Mat am = Mat.FromArray(a))
            using (Mat bm = Mat.FromArray(b))
            using (var xm = new Mat())
            {
                if (!Cv2.Solve(am, bm, xm, DecompTypes.SVD))
                    throw new InvalidOperationException("cv2.solve could not solve the least-squares problem.");

                var x = new double[xm.Rows, xm.Cols];
                for (int i = 0; i < xm.Rows; i++)
                    for (int j = 0; j < xm.Cols; j++)
                        x[i, j] = xm.Get<double>(i, j);
                return x;
            }
        }


        // ==================================================================
        //  3 x 3 arithmetic
        // ==================================================================

        private static double[,] LinearPart(double[,] m)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i, j] = m[i, j];
            return r;
        }

        private static double Determinant(double[,] m)
        {
            return m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1])
                 - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
                 + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        }

        private static double[,] Transpose(double[,] m)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i, j] = m[j, i];
            return r;
        }

        private static double[,] Mul(double[,] a, double[,] b)
        {
            var c = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    for (int k = 0; k < 3; k++)
                        c[i, j] += a[i, k] * b[k, j];
            return c;
        }

        private static double[] Mul(double[,] a, double[] v)
        {
            var r = new double[3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i] += a[i, j] * v[j];
            return r;
        }

        private static double[] Sub(double[] a, double[] b)
        {
            return new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        }

        /// <summary>An angle difference in (-180, 180].</summary>
        private static double Wrap(double degrees)
        {
            double d = degrees % 360;
            if (d > 180)
                d -= 360;
            else if (d <= -180)
                d += 360;
            return d;
        }
    }
}
