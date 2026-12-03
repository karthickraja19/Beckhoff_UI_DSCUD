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

        // ---- The plate and the camera (SOP step 1.1 and 1.4)
        /// <summary>The spacing d between neighbouring dots of the 7 x 7 plate, mm. Required.</summary>
        public double PlateSpacingMm { get; set; }

        /// <summary>The camera image size, pixels (cv2.calibrateCamera's imageSize). Required.</summary>
        public int ImageWidth { get; set; }

        public int ImageHeight { get; set; }

        // ---- Reference position (SOP: Z0, A0, C0 of images 1 to 9)
        /// <summary>Null = the position the axes are at when Start is pressed.</summary>
        public double Z0 { get; set; }

        public double A0 { get; set; }

        public double C0 { get; set; }

        /// <summary>Wait after a move before the camera is triggered, ms.</summary>
        public int SettleMs { get; set; } = 500;

        /// <summary>One move may take this long, ms.</summary>
        public int MoveTimeoutMs { get; set; } = 60000;

        /// <summary>After a move every axis must be within this of its target (mm, deg). 0 = not checked.</summary>
        public double InPositionTolerance { get; set; } = 0.05;

        // ---- Axes. The SOP's X / Y / Z / A / C, as the HMI names the channel's axes (Data\CncRecipe.json:
        // X1, Y1, Z1, A, R) and as the CNC program names them in the G-code block (X1, Y1, Z1, B1, C1).
        public string AxisX { get; set; } = "X1";

        public string AxisY { get; set; } = "Y1";

        public string AxisZ { get; set; } = "Z1";

        public string AxisA { get; set; } = "A";

        public string AxisC { get; set; } = "R";

        public string GCodeX { get; set; } = "X1";

        public string GCodeY { get; set; } = "Y1";

        public string GCodeZ { get; set; } = "Z1";

        public string GCodeA { get; set; } = "B1";

        public string GCodeC { get; set; } = "C1";
    }
}
