using System;

namespace Master.Repository
{
    /// <summary>One row of [GlueWeighingData]: one automatic glue weighing.</summary>
    public class GlueWeighingData
    {
        public DateTime WeighingTime { get; set; }
        public string Shift { get; set; }
        public string Gantry { get; set; }
        public int Path { get; set; }
        public double Speed { get; set; }
        public double WeightMg { get; set; }
        public double NominalMg { get; set; }
        public double LowerLimitMg { get; set; }
        public double UpperLimitMg { get; set; }
        public bool Result { get; set; }
    }

    /// <summary>One row of [GlueRegressionData]: one glue calibration of a gantry and path.</summary>
    public class GlueRegressionData
    {
        public DateTime CalibratedAt { get; set; }
        public string Gantry { get; set; }
        public int Path { get; set; }
        public double W { get; set; }
        public double B { get; set; }

        /// <summary>Null when the PLC does not report R².</summary>
        public double? R2 { get; set; }
    }

    /// <summary>One row of [GlueHealthData]: one gantry's cartridge and nozzle figures at a time.</summary>
    public class GlueHealthData
    {
        public DateTime RecordTime { get; set; }
        public string Gantry { get; set; }
        public string GlueSn { get; set; }
        public DateTime? GlueChangedAt { get; set; }
        public int ProducedQty { get; set; }
        public int LongPurgeCycles { get; set; }
        public int ShortPurgeCycles { get; set; }
        public int WeighingCycles { get; set; }
        public double? RemainingPotLifeHours { get; set; }

        /// <summary>The nozzle columns are null when the nozzle hours were not known.</summary>
        public string ValveSn { get; set; }
        public string NozzleId { get; set; }
        public double? NozzleHoursLeft { get; set; }
        public double? NozzleLifeHours { get; set; }
    }
}
