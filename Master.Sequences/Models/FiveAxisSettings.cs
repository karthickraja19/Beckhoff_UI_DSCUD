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
        public double? Z0 { get; set; }

        /// <summary>Null = the mean A of the station's rotation table.</summary>
        public double? A0 { get; set; }

        /// <summary>Null = the C of the rotation table's first row.</summary>
        public double? C0 { get; set; }

        // ---- Motion: every pose is the Setting > CNC tab's Move (ICncChannelService.MoveInAutoAsync):
        // one G90 G01 block to all five axes, run by the station's CNC channel in Auto mode, with the
        // machine in Manual. The G-code axis names and the program file are the symbol map's (Cnc).

        /// <summary>Path feed of the moves, mm/min.</summary>
        public double FeedMmPerMin { get; set; } = 1000;

        /// <summary>Wait after a move before the camera is triggered, ms.</summary>
        public int SettleMs { get; set; } = 500;

        /// <summary>One move may take this long, ms.</summary>
        public int MoveTimeoutMs { get; set; } = 60000;

        /// <summary>After a move every axis must be within this of its target (mm, deg, program coordinates). 0 = the CNC tab's 0.05.</summary>
        public double InPositionTolerance { get; set; } = 0.05;

        // ---- Axes. The SOP's X / Y / Z / A / C as the HMI names the channel's axes (Data\CncRecipe.json:
        // X1, Y1, Z1, A, R); their numbers are the symbol map's Cnc.AxisIndex.
        public string AxisX { get; set; } = "X1";

        public string AxisY { get; set; } = "Y1";

        public string AxisZ { get; set; } = "Z1";

        public string AxisA { get; set; } = "A";

        public string AxisC { get; set; } = "R";

        /// <summary>Why the calibration cannot start, or an empty string when the settings are complete.</summary>
        public string Problem()
        {
            if (PlateSpacingMm <= 0)
                return "PlateSpacingMm (the dot spacing d of the calibration plate) is not set: enter it under Setup on the 5-Axis tab.";
            if (ImageWidth <= 0 || ImageHeight <= 0)
                return "ImageWidth and ImageHeight (the camera image size in pixels) are not set: enter them under Setup on the 5-Axis tab.";
            if (string.IsNullOrWhiteSpace(VisionIp) || VisionPort <= 0)
                return "VisionIp / VisionPort are not set.";
            if (FeedMmPerMin <= 0)
                return "FeedMmPerMin must be more than 0.";
            return string.Empty;
        }
    }
}
