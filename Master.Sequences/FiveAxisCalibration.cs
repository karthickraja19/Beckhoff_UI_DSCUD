using Master.Sequences.Models;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;
using OpenCvSharp.Flann;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using Teal.Library.Log;

namespace Master.Sequences
{
    // ======================================================================
    //  THE 5 AXIS (KINEMATIC) CALIBRATION
    //  SCUD3.1 Kinematic Calibration SOP (the 36 image version: images 1 to 11
    //  translation, images 12 to 36 rotation).
    //
    //  This is the one machine sequence the HMI runs itself; every other
    //  sequence is in the PLC. The whole calibration is three files:
    //
    //    FiveAxisCalibration.cs   (this file)  the buttons, the steps, the data and the log
    //    FiveAxisMaths.cs                      the SOP's formulas (OpenCV calls)
    //    FiveAxisVision.cs                     talking to the camera PC ("C5A,n")
    //
    //  This file, from top to bottom:
    //    1. FiveAxisCalibration   Start / Stop / Reset, then the sequence step by step
    //    2. IFiveAxisMotion       the moves the sequence asks for (carried out in
    //                             Nova.Wpf.App by TwincatFiveAxisMotion, over the PLC's CNC channel)
    //    3. The data              FiveAxisPose, FiveAxisSettings, FiveAxisValidationPoint, FiveAxisResult
    //    4. FiveAxisLog           writing to the log
    // ======================================================================

    /// <summary>
    /// The 5 axis calibration. The 5-Axis tab's Start button calls <see cref="Start"/>, Stop calls
    /// <see cref="Stop"/>, Reset calls <see cref="Reset"/>. The steps themselves are <see cref="Sequence"/>.
    /// </summary>
    public sealed class FiveAxisCalibration
    {
        private readonly IAxisService _axes;
        private readonly ICncAxisProvider _cncAxes;
        private readonly IFiveAxisMotion _motion;
        private readonly object _gate = new object();

        private CancellationTokenSource _cts;
        private Task _run = Task.CompletedTask;
        private int _station = 1;

        public FiveAxisCalibration(IAxisService axes, ICncAxisProvider cncAxes, IFiveAxisMotion motion)
        {
            _axes = axes;
            _cncAxes = cncAxes;
            _motion = motion;
        }

        /// <summary>Plate pitch, image size, vision address and so on; the 5-Axis tab sets it from Data\Calibration\FiveAxisSettings.json before each Start.</summary>
        public FiveAxisSettings Settings { get; set; } = new FiveAxisSettings();

        public bool IsRunning { get; private set; }

        /// <summary>"Running", "Completed.", "Stopped." or the error; empty until the first run and after <see cref="Reset"/>.</summary>
        public string Message { get; private set; } = string.Empty;

        public bool IsDone { get; private set; }

        public bool IsError { get; private set; }

        /// <summary>What the last completed run found; null until one completes and after <see cref="Reset"/>.</summary>
        public FiveAxisResult Result { get; private set; }

        /// <summary>Raised on any thread when <see cref="IsRunning"/> or <see cref="Message"/> changes.</summary>
        public event EventHandler Changed;

        /// <summary>Raised on the sequence's thread when a run has its result, before it is reported as done (the 5-Axis tab saves it).</summary>
        public event EventHandler<FiveAxisResult> ResultReady;


        // ==================================================================
        //  START button: runs the sequence on the station's tables
        // ==================================================================

        public void Start(FiveAxisTeach teach)
        {
            if (teach == null)
                throw new ArgumentNullException(nameof(teach));

            string problem = (Settings ?? new FiveAxisSettings()).Problem();
            if (problem.Length > 0)
                throw new InvalidOperationException(problem);

            if (_motion == null || !_motion.IsAvailable)
                throw new InvalidOperationException(_motion == null ? "No five axis motion is wired." : _motion.UnavailableReason);

            int motionStation = MotionStation(teach.Station);

            CancellationToken token;
            lock (_gate)
            {
                if (IsRunning)
                    throw new InvalidOperationException("The 5 axis calibration is already running.");

                _cts = new CancellationTokenSource();
                token = _cts.Token;
                _station = motionStation;
                IsRunning = true;
                IsDone = false;
                IsError = false;
                Result = null;
                Message = "Running";
            }

            Changed?.Invoke(this, EventArgs.Empty);
            FiveAxisSettings settings = Settings;
            _run = Task.Run(() => Run(teach, settings, token));
        }


        // ==================================================================
        //  STOP button: stops the channel and every axis and ends the sequence
        // ==================================================================

        public void Stop()
        {
            lock (_gate)
            {
                if (!IsRunning)
                    return;

                _cts.Cancel();
            }

            StopAxes(reset: true);
        }

        /// <summary>Stops the sequence and waits for it, when the application closes.</summary>
        public void StopAndWait()
        {
            Stop();
            _run.Wait(TimeSpan.FromSeconds(5));
        }


        // ==================================================================
        //  RESET button: clears the last result
        // ==================================================================

        public void Reset()
        {
            lock (_gate)
            {
                if (IsRunning)
                    return;

                IsDone = false;
                IsError = false;
                Message = string.Empty;
                Result = null;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }


        // ==================================================================
        //  One run: the sequence, then what the screen shows afterwards
        // ==================================================================

        private async Task Run(FiveAxisTeach teach, FiveAxisSettings settings, CancellationToken token)
        {
            string message = "Completed.";
            bool error = false;
            FiveAxisResult result = null;
            try
            {
                result = await Sequence(teach, settings, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                message = "Completed. E max " + result.ErrorMax.ToString("0.###") + " mm, average " + result.ErrorAverage.ToString("0.###") + " mm.";
            }
            catch (Exception ex)
            {
                // The Stop button has stopped and reset the channel; a fault only stops it, so its error stays visible.
                StopAxes(reset: false);
                if (token.IsCancellationRequested)
                {
                    message = "Stopped.";
                }
                else
                {
                    message = ex.Message;
                    error = true;
                    FiveAxisLog.Error("Sequence", "The 5 axis calibration failed: " + ex.Message, ex.ToString());
                }
                result = null;
            }

            if (result != null)
            {
                try
                {
                    ResultReady?.Invoke(this, result);
                }
                catch (Exception ex)
                {
                    message = "Completed, but the result could not be saved: " + ex.Message;
                    FiveAxisLog.Error("Sequence", message, ex.ToString());
                }
            }

            lock (_gate)
            {
                IsRunning = false;
                IsError = error;
                IsDone = !error && !token.IsCancellationRequested;
                Message = message;
                Result = result;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }


        // ==================================================================
        //  THE SEQUENCE
        // ==================================================================
        //  teach.Station       1 to 4, the station picked on the screen (its tables and its result file);
        //                      MotionStation gives the station whose axes move
        //  teach.Translation   point1 .. point11   X, Y, Z         gantry positions of images 1 to 11
        //  teach.Rotation      point12 .. point36  X, Y, Z, A, C   poses of images 12 to 36
        //  s                   plate pitch, image size, vision address, feed ... (FiveAxisSettings.json)
        //  token               cancelled when the Stop button is pressed
        //  throw               ends the run; the message is shown on the screen
        //
        //  Images 1 to 11 are vision command Calib_9P_5X, images 12 to 36 Calib_Rotate_5X (see CaptureForTrans and
        //  CaptureForRotate). Moves are one absolute move per axis through the CNC channel (_motion).
        // ==================================================================

        /// <summary>
        /// The machine station (= CNC channel) whose axes a station on the screen moves: 1 and 3 = station 1, 2 and 4 = station 2.
        /// Two of the four are run with axes swapped between the channels. The swap is done by hand before Start; it is not checked here.
        /// </summary>
        private static int MotionStation(int station)
        {
            switch (station)
            {
                case 1:
                case 3:
                    return 1;
                case 2:
                case 4:
                    return 2;
                default:
                    throw new InvalidOperationException("The 5 axis calibration has stations 1 to 4 only, not " + station + ".");
            }
        }

        private async Task<FiveAxisResult> Sequence(FiveAxisTeach teach, FiveAxisSettings s, CancellationToken token)
        {
            // The station whose axes move: 1 for stations 1 and 3, 2 for stations 2 and 4.
            int station = MotionStation(teach.Station);

            // Step 1.1: the plate's dot positions, mm (P1 = (-3d, -3d) .. P49 = (+3d, +3d), Z = 0).
            double[][] plate = PlateDots(s.PlateSpacingMm);

            // The reference position of images 1 to 11: A0 and C0 = 0 unless FiveAxisSettings.json sets them
            // (TO CONFIRM: older notes say A0 = the mean A of the rotation table and C0 = its first row's C).
            // Z0 is no longer read from the machine: every translation point has its own Z (point5 is the
            // reference image, so its Z is Z0).
            if (teach.Translation == null || teach.Translation.Count < TranslationImages || teach.Rotation == null || teach.Rotation.Count < RotationImages)
                throw new InvalidOperationException("Station " + teach.Station + " needs " + TranslationImages + " translation points and " + RotationImages + " rotation points.");
            double a0 = s.A0 ?? 0;
            double c0 = s.C0 ?? 0;
            double z0 = teach.Translation[4].Z;
            Log("Station " + teach.Station + " (axes of station " + station + "): reference Z0 " + z0.ToString("0.###") + ", A0 " + a0.ToString("0.###") + ", C0 " + c0.ToString("0.###") + ".");

            double zUp = teach.Translation[9].Z, zDown = teach.Translation[10].Z;
            if (Math.Abs(zUp - z0) < 0.1 || Math.Abs(zDown - z0) < 0.1 || (zUp - z0) * (zDown - z0) >= 0)
                throw new InvalidOperationException("Station " + teach.Station + ": point10 must be Z0 + 1 mm and point11 Z0 - 1 mm (Z0 = point5's Z, now "
                    + z0.ToString("0.###") + "; point10 is " + zUp.ToString("0.###") + ", point11 " + zDown.ToString("0.###") + ").");

            var views = new List<double[][]>();                  // the dots' pixels of every image
            var gantry11 = new double[TranslationImages][];      // gantry X, Y, Z of images 1 to 11
            var gantry25 = new double[RotationImages][];         // gantry X, Y, Z of images 12 to 36
            var commandedA = new double[RotationImages];
            var commandedC = new double[RotationImages];

            FiveAxisResult result;
            using (var vision = new FiveAxisVision(s))
            {
                await vision.ConnectAsync(token).ConfigureAwait(false);

                // Step 1.2: A0 / C0 fixed, plate in view. Images 1 to 9 move the camera in X and Y, image 10 and 11 move it
                // up and down 1 mm in Z at X0 / Y0.
                for (int i = 0; i < TranslationImages; i++)
                {
                    FiveAxisTranslationPoint p = teach.Translation[i];
                    gantry11[i] = new[] { p.X, p.Y, p.Z };
                    var pose = new FiveAxisPose { X = p.X, Y = p.Y, Z = p.Z, B = a0, C = c0 };
                    //  CaptureForTrans use this for opt //  CaptureAt use this luster
                    if (s.VisionType == "Luster")
                    {
                        views.Add(await CaptureAt(station, i + 1, pose, vision, s, token).ConfigureAwait(false));
                    }
                    else
                    {
                        views.Add(await CaptureForTrans(station, i + 1, pose, vision, s, teach.Station, token).ConfigureAwait(false));
                    }

                }

                // Step 1.3: A (+/-20 deg) and C (-180 to +180 deg), X / Y / Z compensating to keep the plate in view: images 12 to 36.
                for (int m = 0; m < RotationImages; m++)
                {
                    FiveAxisRotationPoint p = teach.Rotation[m];
                    gantry25[m] = new[] { p.X, p.Y, p.Z };
                    commandedA[m] = p.A;
                    commandedC[m] = p.C;
                    var pose = new FiveAxisPose { X = p.X, Y = p.Y, Z = p.Z, B = p.A, C = p.C };
                    //  CaptureForRotate use this for opt //  CaptureAt use this luster
                    if (s.VisionType == "Luster")
                    {
                        views.Add(await CaptureAt(station, TranslationImages + 1 + m, pose, vision, s, token).ConfigureAwait(false));
                    }
                    else
                    {
                        views.Add(await CaptureForRotate(station, TranslationImages + 1 + m, pose, vision, s,teach.Station, token).ConfigureAwait(false));
                    }
                    
                }

                // Steps 1.4 to 3.2: pure calculation from the 36 pictures (FiveAxisMaths.cs).
                Report("Calculating the camera and the kinematics");
                token.ThrowIfCancellationRequested();
                CameraCalibrationResult camera = FiveAxisMaths.CalibrateCamera(plate, views, s.ImageWidth, s.ImageHeight);                     // 1.4: K, D, rvecs, tvecs
                KinematicParameters kinematics = FiveAxisMaths.SolveKinematics(camera, gantry11, gantry25, commandedA, commandedC, a0, c0); // 2, 3.1, 3.2
                Log("Camera RMS " + camera.Rms.ToString("0.000") + " px, fx " + camera.Fx.ToString("0.0") + ", fy " + camera.Fy.ToString("0.0")
                    + ". Y_C0 " + kinematics.YC0.ToString("0.###") + ", rx " + kinematics.Rx.ToString("0.###") + ", ry " + kinematics.Ry.ToString("0.###")
                    + ", X_A " + kinematics.XA.ToString("0.###") + ", Z_A " + kinematics.ZA.ToString("0.###")
                    + ", Lx " + kinematics.Lx.ToString("0.###") + ", Lz " + kinematics.Lz.ToString("0.###") + ".");

                result = new FiveAxisResult
                {
                    Station = teach.Station,
                    Z0 = z0,
                    A0 = a0,
                    C0 = c0,
                    CameraRms = camera.Rms,
                    Fx = camera.Fx,
                    Fy = camera.Fy,
                    Cx = camera.Cx,
                    Cy = camera.Cy,
                    Distortion = camera.Distortion,
                    HandEye = ToRows(kinematics.HandEye),
                    YC0 = kinematics.YC0,
                    Rx = kinematics.Rx,
                    Ry = kinematics.Ry,
                    XA = kinematics.XA,
                    ZA = kinematics.ZA,
                    Lx = kinematics.Lx,
                    Lz = kinematics.Lz,
                };
                result.Warnings.AddRange(kinematics.Warnings);
                if (camera.Rms > 1.0)
                    result.Warnings.Add("The camera's re-projection error is " + camera.Rms.ToString("0.00") + " px, which is high: check the plate pitch and that the dots are found in every image.");

                // Step 4: quick validation. Step 1.3's A and C again (images 12 to 36), X / Y / Z from the model (4.2), P25 measured against image 5 (4.3).
                for (int m = 0; m < RotationImages; m++)
                {
                    double[] predicted = FiveAxisMaths.PredictGantry(kinematics, commandedA[m], commandedC[m]);
                    var pose = new FiveAxisPose { X = predicted[0], Y = predicted[1], Z = predicted[2], B = commandedA[m], C = commandedC[m] };
                    string label = "Validation " + (m + 1) + "/" + RotationImages;
                    double[][] dots;
                    //  CaptureForVerification use this for opt //  CaptureAt use this luster
                    if (s.VisionType == "Luster")
                    {
                        dots = await CaptureAt(station, TranslationImages + 1 + m, pose, vision, s, token, label).ConfigureAwait(false);
                    }
                    else
                    {
                        dots = await CaptureForVerification(station, TranslationImages + 1 + m, pose, vision, s, teach.Station, token, label).ConfigureAwait(false);
                    }
                    
                    double[] rvec, tvec;
                    FiveAxisMaths.SolvePlatePose(camera, plate, dots, out rvec, out tvec);

                    result.Validation.Add(new FiveAxisValidationPoint
                    {
                        Name = teach.Rotation[m].Name,
                        A = commandedA[m],
                        C = commandedC[m],
                        XPredicted = predicted[0],
                        YPredicted = predicted[1],
                        ZPredicted = predicted[2],
                        ErrorMm = FiveAxisMaths.CentreError(kinematics, tvec, camera.Tvecs[4]),
                    });
                }
            }

            result.ErrorMax = result.Validation.Max(v => v.ErrorMm);
            result.ErrorAverage = result.Validation.Average(v => v.ErrorMm);
            result.FinishedUtc = DateTime.UtcNow;
            Log("Validation: E max " + result.ErrorMax.ToString("0.###") + " mm, E average " + result.ErrorAverage.ToString("0.###") + " mm.");

            // The SOP gives no limit for E, so the run is complete whatever it is; the screen and the log show it.
            return result;
        }

        // ==================================================================
        //  The steps the sequence is made of
        // ==================================================================

        // The pictures of the SOP: images 1 to 11 are the translation images (1 to 9 in X / Y, 10 and 11 at Z0 +/- 1 mm),
        // images 12 to 36 the 25 rotation images. 36 in all.
        private const int TranslationImages = 11;
        private const int RotationImages = 25;
        private const int TotalImages = TranslationImages + RotationImages;

        // The vision protocol ("5 axis communication protocol.xlsx"). The sheet does not say what the trigger number is;
        // 2 and 3 are the ones used for the translation and the rotation images.
        private const int NinePointTrigger = 2;
        private const int RotationTrigger = 3;
        private const int VerificationTrigger = 4;

        /// <summary>
        /// Images 1 to 11: moves to the pose, then "Calib_9P_5X,ServoX,ServoY,Position,Trigger" (Position = the image, 1 to 11).
        /// TO CONFIRM with the vision supplier: positions 10 and 11 (the Z +/- 1 mm images) are new and are sent the same way as 1 to 9.
        /// </summary>
        private async Task<double[][]> CaptureForTrans(


            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s,int actualStation, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/" + TotalImages;

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            FiveAxisPose at = _motion.ReadPose(station, s);
            string cmd = "Axis_9P_5X," + Num(at.X) + "," + Num(at.Y) + "," + Num(at.Z) + "," + Num(at.B) + "," + Num(at.C) + "," + image + "," + NinePointTrigger+ ","+ actualStation;
            VisionCapture capture = await vision.CaptureAsync(cmd, image, token).ConfigureAwait(false);
            Log(name + " at " + pose + ": " + capture.Points.Length + " points.");
            return capture.Points;
        }

        /// <summary>Images 12 to 36: moves to the pose, then "Calib_Rotate_5X,ServoX,ServoY,ServoA,Position,Trigger" (Position = the image less 11, 1 to 25).</summary>
        private async Task<double[][]> CaptureForRotate(
            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s,int actualStation, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/" + TotalImages;

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            FiveAxisPose at = _motion.ReadPose(station, s);
            int position = image - TranslationImages;
            // ServoA is the camera's rotation angle: the rotary axis the SOP calls A, which is the B axis here.
            string cmd = "Axis_R_5X," + Num(at.X) + "," + Num(at.Y) + "," +Num(at.Z) +"," + Num(at.B) + "," + Num(at.C) + "," + position + "," + RotationTrigger + "," + actualStation;
            VisionCapture capture = await vision.CaptureAsync(cmd, position, token).ConfigureAwait(false);
            Log(name + " at " + pose + ": " + capture.Points.Length + " points.");
            return capture.Points;
        }


        /// <summary>Images 12 to 36: moves to the pose, then "Calib_Rotate_5X,ServoX,ServoY,ServoA,Position,Trigger" (Position = the image less 11, 1 to 25).</summary>
        private async Task<double[][]> CaptureForVerification(
            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s, int actualStation, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/" + TotalImages;

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            FiveAxisPose at = _motion.ReadPose(station, s);
            int position = image - TranslationImages;
            // ServoA is the camera's rotation angle: the rotary axis the SOP calls A, which is the B axis here.
            string cmd = "Axis_R_5X_verification," + Num(at.X) + "," + Num(at.Y) + "," + Num(at.Z) + "," + Num(at.B) + "," + Num(at.C) + "," + position + "," + VerificationTrigger + "," + actualStation;
            VisionCapture capture = await vision.CaptureAsync(cmd, position, token).ConfigureAwait(false);
            Log(name + " at " + pose + ": " + capture.Points.Length + " points.");
            return capture.Points;
        }
        private async Task<double[][]> CaptureAt(
            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/" + TotalImages;

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            string cmd = "C5A," + image.ToString();
            VisionCapture capture = await vision.CaptureAsync(cmd,image, token).ConfigureAwait(false);
            Log(name + " at " + pose + ": " + capture.Points.Length + " points.");
            return capture.Points;
        }
        /// <summary>A number for a command: always a point, never a comma (the commands are comma separated).</summary>
        private static string Num(double value)
        {
            return value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The five axes to the pose (axes enabled, Auto mode, one absolute move per axis: see TwincatFiveAxisMotion), then the settle time.</summary>
        private async Task Go(int station, FiveAxisPose pose, FiveAxisSettings s, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            await _motion.MoveAsync(station, pose, s, token).ConfigureAwait(false);

            if (s.SettleMs > 0)
                await Task.Delay(s.SettleMs, token).ConfigureAwait(false);
        }

        /// <summary>Step 1.1: P1 .. P49 of the 7 x 7 plate, X along the rows and Y along the columns (the slide's table).</summary>
        private static double[][] PlateDots(double d)
        {
            var dots = new double[FiveAxisVision.PointCount][];
            for (int k = 0; k < dots.Length; k++)
                dots[k] = new[] { (k / 7 - 3) * d, (k % 7 - 3) * d };
            return dots;
        }

        private static double Range(IEnumerable<double> values)
        {
            double[] v = values.ToArray();
            return v.Max() - v.Min();
        }

        private static double[][] ToRows(double[,] m)
        {
            var rows = new double[m.GetLength(0)][];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new double[m.GetLength(1)];
                for (int j = 0; j < rows[i].Length; j++)
                    rows[i][j] = m[i, j];
            }
            return rows;
        }

        /// <summary>Shows what the sequence is doing (the 5-Axis tab's status line).</summary>
        private void Report(string text)
        {
            lock (_gate)
            {
                if (!IsRunning)
                    return;

                Message = text;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        private static void Log(string text)
        {
            FiveAxisLog.Info("Sequence", text);
        }

        /// <summary>Stops every servo and CNC axis and the CNC channel. An axis that cannot be stopped does not keep the others from stopping.</summary>
        private void StopAxes(bool reset)
        {
            var all = new List<IAxis>();
            if (_axes != null)
                all.AddRange(_axes.GetAllAxes());
            if (_cncAxes != null)
                all.AddRange(_cncAxes.Axes);

            var stops = all.Select(a => Task.Run(() => a.StopAsync())).ToList();
            if (_motion != null)
            {
                int station = _station;
                stops.Add(Task.Run(() => _motion.StopAsync(station, reset)));
            }

            try
            {
                Task.WaitAll(stops.ToArray(), TimeSpan.FromSeconds(3));
            }
            catch (Exception)
            {
                // An axis that cannot be stopped must not stop the others from being stopped.
            }
        }
    }


    // ======================================================================
    //  2. THE MOVES THE SEQUENCE ASKS FOR
    // ======================================================================

    /// <summary>
    /// The moves of the five axes: a pose is axes enabled, the station's CNC channel in Auto mode, then one absolute
    /// move per axis. Carried out in Nova.Wpf.App by TwincatFiveAxisMotion (ICncChannelService.MoveAxisToAsync),
    /// with the machine in Manual: this project cannot use Nova.Wpf.App itself, so it only lists here what it needs.
    /// </summary>
    public interface IFiveAxisMotion
    {
        /// <summary>False when the PLC interface for it is not mapped; <see cref="UnavailableReason"/> says what is missing.</summary>
        bool IsAvailable { get; }

        string UnavailableReason { get; }

        /// <summary>Where the five axes are now (mm and degrees).</summary>
        FiveAxisPose ReadPose(int station, FiveAxisSettings settings);

        /// <summary>
        /// Moves X, Y, Z, B and C to <paramref name="target"/>, one axis after the other, and returns when every axis
        /// is in position. Throws when it does not get there.
        /// </summary>
        Task MoveAsync(int station, FiveAxisPose target, FiveAxisSettings settings, CancellationToken token);

        /// <summary>
        /// Stops the channel's program (cycle stop). <paramref name="reset"/> also resets the channel, which the Stop
        /// button does but a fault does not: the operator needs to see the channel's error. Never throws.
        /// </summary>
        Task StopAsync(int station, bool reset);
    }

    // ======================================================================
    //  4. THE LOG
    // ======================================================================

    /// <summary>
    /// The 5 axis calibration's log lines. A log that cannot be written (the logger not set up, a full disk)
    /// must never end or hang a calibration, so nothing here throws.
    /// </summary>
    internal static class FiveAxisLog
    {
        public static void Info(string area, string text)
        {
            try
            {
                Logger.WriteLog(LogType.Info, "FiveAxis", area, text, string.Empty);
            }
            catch (Exception)
            {
            }
        }

        public static void Error(string area, string text, string detail)
        {
            try
            {
                Logger.WriteLog(LogType.Error, "FiveAxis", area, text, detail ?? string.Empty);
            }
            catch (Exception)
            {
            }
        }
    }
}
