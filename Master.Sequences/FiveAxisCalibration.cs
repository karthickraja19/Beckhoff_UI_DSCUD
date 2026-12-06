using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Master.Sequences.Models;
using Nova.Abstractions.Hardware;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Master.Sequences
{
    // ======================================================================
    //  THE 5 AXIS (KINEMATIC) CALIBRATION
    //  SCUD3.1 Kinematic Calibration SOP, slides 4 to 12.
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

            CancellationToken token;
            lock (_gate)
            {
                if (IsRunning)
                    throw new InvalidOperationException("The 5 axis calibration is already running.");

                _cts = new CancellationTokenSource();
                token = _cts.Token;
                _station = teach.Station;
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
        //  teach.Station       1 or 2, the station picked on the screen
        //  teach.Translation   point1 .. point9    X, Y            gantry positions of images 1 to 9
        //  teach.Rotation      point10 .. point34  X, Y, Z, A, C   poses of images 10 to 34
        //  s                   plate pitch, image size, vision address, feed ... (FiveAxisSettings.json)
        //  token               cancelled when the Stop button is pressed
        //  throw               ends the run; the message is shown on the screen
        //
        //  Images 1 to 9 are vision command Calib_9P_5X, images 10 to 34 Calib_Rotate_5X (see CaptureForTrans and
        //  CaptureForRotate). Moves are one absolute move per axis through the CNC channel (_motion).
        // ==================================================================

        private async Task<FiveAxisResult> Sequence(FiveAxisTeach teach, FiveAxisSettings s, CancellationToken token)
        {
            int station = teach.Station;

            // Step 1.1: the plate's dot positions, mm (P1 = (-3d, -3d) .. P49 = (+3d, +3d), Z = 0).
            double[][] plate = PlateDots(s.PlateSpacingMm);

            // The reference position the images 1 to 9 are taken at: A0 and C0 = 0 and Z0 where the axis is now,
            // unless FiveAxisSettings.json sets them. (TO CONFIRM: older notes say A0 = the mean A of the rotation
            // table and C0 = its first row's C; the code has used 0.)
            if (teach.Translation == null || teach.Translation.Count < 9 || teach.Rotation == null || teach.Rotation.Count < 25)
                throw new InvalidOperationException("Station " + station + " needs 9 translation points and 25 rotation points.");
            double a0 = s.A0 ?? 0;
            double c0 = s.C0 ?? 0;
            double z0 = s.Z0 ?? _motion.ReadPose(station, s).Z;
            Log("Station " + station + ": reference Z0 " + z0.ToString("0.###") + ", A0 " + a0.ToString("0.###") + ", C0 " + c0.ToString("0.###") + ".");

            var views = new List<double[][]>();          // the dots' pixels of every image
            var gantry9 = new double[9][];                // gantry X, Y, Z of images 1 to 9
            var gantry25 = new double[25][];              // gantry X, Y, Z of images 10 to 34
            var commandedA = new double[25];
            var commandedC = new double[25];

            FiveAxisResult result;
            using (var vision = new FiveAxisVision(s))
            {
                await vision.ConnectAsync(token).ConfigureAwait(false);

                // Step 1.2: the camera moves in X and Y only, plate in view, A0 / C0 / Z0 fixed: images 1 to 9.
                for (int i = 0; i < 9; i++)
                {
                    FiveAxisTranslationPoint p = teach.Translation[i];
                    gantry9[i] = new[] { p.X, p.Y, z0 };
                    var pose = new FiveAxisPose { X = p.X, Y = p.Y, Z = z0, B = a0, C = c0 };
                    views.Add(await CaptureForTrans(station, i + 1, pose, vision, s, token).ConfigureAwait(false));
                }

                // Step 1.3: A (+/-20 deg) and C (0 to 288 deg), X / Y / Z compensating to keep the plate in view: images 10 to 34.
                for (int m = 0; m < 25; m++)
                {
                    FiveAxisRotationPoint p = teach.Rotation[m];
                    gantry25[m] = new[] { p.X, p.Y, p.Z };
                    commandedA[m] = p.A;
                    commandedC[m] = p.C;
                    var pose = new FiveAxisPose { X = p.X, Y = p.Y, Z = p.Z, B = p.A, C = p.C };
                    views.Add(await CaptureForRotate(station, 10 + m, pose, vision, s, token).ConfigureAwait(false));
                }

                // Steps 1.4 to 3.2: pure calculation from the 34 pictures (FiveAxisMaths.cs).
                Report("Calculating the camera and the kinematics");
                token.ThrowIfCancellationRequested();
                CameraCalibrationResult camera = FiveAxisMaths.CalibrateCamera(plate, views, s.ImageWidth, s.ImageHeight);                    // 1.4: K, D, rvecs, tvecs
                KinematicParameters kinematics = FiveAxisMaths.SolveKinematics(camera, gantry9, gantry25, commandedA, commandedC, a0, c0); // 2, 3.1, 3.2
                Log("Camera RMS " + camera.Rms.ToString("0.000") + " px, fx " + camera.Fx.ToString("0.0") + ", fy " + camera.Fy.ToString("0.0")
                    + ". Y_C0 " + kinematics.YC0.ToString("0.###") + ", rx " + kinematics.Rx.ToString("0.###") + ", ry " + kinematics.Ry.ToString("0.###")
                    + ", X_A " + kinematics.XA.ToString("0.###") + ", Z_A " + kinematics.ZA.ToString("0.###")
                    + ", Lx " + kinematics.Lx.ToString("0.###") + ", Lz " + kinematics.Lz.ToString("0.###") + ".");

                result = new FiveAxisResult
                {
                    Station = station,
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

                // Step 4: quick validation. Step 1.3's A and C again, X / Y / Z from the model (4.2), P25 measured against image 5 (4.3).
                for (int m = 0; m < 25; m++)
                {
                    double[] predicted = FiveAxisMaths.PredictGantry(kinematics, commandedA[m], commandedC[m]);
                    var pose = new FiveAxisPose { X = predicted[0], Y = predicted[1], Z = predicted[2], B = commandedA[m], C = commandedC[m] };
                    double[][] dots = await CaptureForRotate(station, 10 + m, pose, vision, s, token, "Validation " + (m + 1) + "/25").ConfigureAwait(false);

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

        // The vision protocol ("5 axis communication protocol.xlsx"). The sheet does not say what the trigger number is;
        // 2 and 3 are the ones used for the 9 point and the rotation images.
        private const int NinePointTrigger = 2;
        private const int RotationTrigger = 3;

        /// <summary>Images 1 to 9: moves to the pose, then "Calib_9P_5X,ServoX,ServoY,Position,Trigger" (Position = the image, 1 to 9).</summary>
        private async Task<double[][]> CaptureForTrans(
            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/34";

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            FiveAxisPose at = _motion.ReadPose(station, s);
            string cmd = "Calib_9P_5X," + Num(at.X) + "," + Num(at.Y) + "," + image + "," + NinePointTrigger;
            VisionCapture capture = await vision.CaptureAsync(cmd, image, token).ConfigureAwait(false);
            Log(name + " at " + pose + ": " + capture.Points.Length + " points.");
            return capture.Points;
        }

        /// <summary>Images 10 to 34: moves to the pose, then "Calib_Rotate_5X,ServoX,ServoY,ServoA,Position,Trigger" (Position = the image less 9, 1 to 25).</summary>
        private async Task<double[][]> CaptureForRotate(
            int station, int image, FiveAxisPose pose, FiveAxisVision vision, FiveAxisSettings s, CancellationToken token, string label = null)
        {
            string name = label ?? "Image " + image + "/34";

            Report(name + ": moving");
            await Go(station, pose, s, token).ConfigureAwait(false);

            Report(name + ": taking the picture");
            FiveAxisPose at = _motion.ReadPose(station, s);
            int position = image - 9;
            // ServoA is the camera's rotation angle: the rotary axis the SOP calls A, which is the B axis here.
            string cmd = "Calib_Rotate_5X," + Num(at.X) + "," + Num(at.Y) + "," + Num(at.B) + "," + position + "," + RotationTrigger;
            VisionCapture capture = await vision.CaptureAsync(cmd, position, token).ConfigureAwait(false);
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
    /// move per axis. Carried out in Nova.Wpf.App by TwincatFiveAxisMotion (ICncChannelService.MoveAxisAsync),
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
