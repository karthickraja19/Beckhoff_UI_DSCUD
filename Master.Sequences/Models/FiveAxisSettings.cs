using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Master.Sequences.Models
{
    public class FiveAxisSettings
    {
        // ---- Vision (Five-Axis Calibration.xlsx, sheet Protocol: CCD1, Ethernet, server, port 8000)
        public string VisionIp { get; set; } = "127.0.0.1";

        public int VisionPort { get; set; } = 8000;

        /// <summary>Appended to every command ("C5A,1"); the protocol sheet names none, so empty.</summary>
        public string VisionTerminator { get; set; } = string.Empty;

        /// <summary>How long one capture may take, from the command to the last point.</summary>
        public int VisionTimeoutMs { get; set; } = 15000;

        /// <summary>A capture whose result is 0 (positioning NG) or that times out is asked for again this many more times.</summary>
        public int VisionRetries { get; set; } = 2;

        /// <summary>"Luster" = C5A protocol (CaptureAt + LusterTryParse); anything else = the old OPT protocol.</summary>
        public string VisionType { get; set; } = "Luster";

        // ---- The plate and the camera (SOP step 1.1 and 1.4)
        /// <summary>The spacing d between neighbouring dots of the 7 x 7 plate, mm. Required.</summary>
        public double PlateSpacingMm { get; set; }

        /// <summary>The camera image size, pixels (cv2.calibrateCamera's imageSize). Required.</summary>
        public int ImageWidth { get; set; }

        public int ImageHeight { get; set; }

        // ---- Reference position (SOP: A0, C0 of images 1 to 11). Z0 is no longer a setting: it is point5's Z in the translation table.
        /// <summary>Null = 0 (TO CONFIRM: older notes said the mean A of the station's rotation table).</summary>
        public double? A0 { get; set; }

        /// <summary>Null = 0 (TO CONFIRM: older notes said the C of the rotation table's first row).</summary>
        public double? C0 { get; set; }

        // ---- Motion: every pose is five single-axis absolute moves (ICncChannelService.MoveAxisToAsync, the
        // Setting > CNC tab's Axes move), one axis after the other, with the machine in Manual: axes enabled
        // and the channel in Auto mode first. Velocity, acceleration and deceleration are in the same
        // units as the boxes of the CNC tab's Axes view.

        /// <summary>Velocity of every axis move. Required (above 0): there is no safe default for the machine's units.</summary>
        public double AxisVelocity { get; set; }

        /// <summary>0 = the axis's own default.</summary>
        public double AxisAcceleration { get; set; }

        /// <summary>0 = the axis's own default.</summary>
        public double AxisDeceleration { get; set; }

        /// <summary>Not used since the moves go through FB_CncSD, which takes no jerk from the HMI. Kept so that older files still read.</summary>
        public double AxisJerk { get; set; }

        /// <summary>Wait after a move before the camera is triggered, ms.</summary>
        public int SettleMs { get; set; } = 500;

        /// <summary>One move may take this long, ms.</summary>
        public int MoveTimeoutMs { get; set; } = 60000;

        /// <summary>After a move every axis must be within this of its target (mm, deg, program coordinates). 0 = the CNC tab's 0.05.</summary>
        public double InPositionTolerance { get; set; } = 0.05;

        // ---- Axes: the five axes of the channel, X, Y, Z, B and C. A name is the HMI's (X1, Y1, Z1, A, R:
        // Cnc.AxisIndex) or the CNC's G-code name (X, Y, Z, B, C: Cnc.GCodeAxis). The SOP's A axis is the B axis here.
        public string AxisX { get; set; } = "X1";

        public string AxisY { get; set; } = "Y1";

        public string AxisZ { get; set; } = "Z1";

        public string AxisB { get; set; } = "B";

        public string AxisC { get; set; } = "C";

        /// <summary>Why the calibration cannot start, or an empty string when the settings are complete.</summary>
        public string Problem()
        {
            if (PlateSpacingMm <= 0)
                return "PlateSpacingMm (the dot spacing d of the calibration plate) is not set: enter it under Setup on the 5-Axis tab.";
            if (ImageWidth <= 0 || ImageHeight <= 0)
                return "ImageWidth and ImageHeight (the camera image size in pixels) are not set: enter them under Setup on the 5-Axis tab.";
            if (string.IsNullOrWhiteSpace(VisionIp) || VisionPort <= 0)
                return "VisionIp / VisionPort are not set.";
            if (AxisVelocity <= 0)
                return "AxisVelocity (the velocity of the axis moves) is not set: enter it in Data\\Calibration\\FiveAxisSettings.json.";
            if (AxisAcceleration < 0 || AxisDeceleration < 0 || AxisJerk < 0)
                return "AxisAcceleration, AxisDeceleration and AxisJerk must be 0 or more.";
            return string.Empty;
        }
    }
}
