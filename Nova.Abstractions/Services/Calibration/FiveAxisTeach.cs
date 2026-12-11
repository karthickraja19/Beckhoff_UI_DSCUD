using System.Collections.Generic;

namespace Nova.Abstractions.Services
{
    // The 5 axis calibration's taught positions, as Master.Sequences\FiveAxisCalibration gets them.
    // The 5-Axis tab (Nova.Wpf.App\Calibrations\FiveAxis) reads them from its files and hands them over.

    /// <summary>One row of the 5 axis translation table: "point1" .. "point11" and their X / Y / Z.</summary>
    public class FiveAxisTranslationPoint
    {
        public string Name { get; set; } = string.Empty;

        public double X { get; set; }

        public double Y { get; set; }

        /// <summary>Z0 for points 1 to 9, Z0 + 1 mm for point 10, Z0 - 1 mm for point 11 (SOP step 1.2).</summary>
        public double Z { get; set; }
    }

    /// <summary>One row of the 5 axis rotation table: "point12" .. "point36" and their A / C / X / Y / Z.</summary>
    public class FiveAxisRotationPoint
    {
        public string Name { get; set; } = string.Empty;

        public double A { get; set; }

        public double C { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Z { get; set; }
    }

    /// <summary>Both 5 axis tables of one station, as the sequence gets them.</summary>
    public class FiveAxisTeach
    {
        public int Station { get; set; }

        /// <summary>point1 .. point11</summary>
        public List<FiveAxisTranslationPoint> Translation { get; set; } = new List<FiveAxisTranslationPoint>();

        /// <summary>point12 .. point36</summary>
        public List<FiveAxisRotationPoint> Rotation { get; set; } = new List<FiveAxisRotationPoint>();
    }
}
