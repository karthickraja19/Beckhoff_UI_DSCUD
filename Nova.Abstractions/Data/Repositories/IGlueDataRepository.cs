using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Nova.Abstractions.Data.Models;

namespace Nova.Abstractions.Data.Repositories
{
    /// <summary>
    /// The Data page's Glue and Health figures in TEAL_Master: [GlueWeighingData] (one row per
    /// weighing), [GlueRegressionData] (one row per calibration) and [GlueHealthData] (one row
    /// per gantry each time its counters change, at most one a minute). Every call faults when
    /// the database cannot be reached or the table is missing (Master.DB.Scripts\GlueData.sql).
    /// </summary>
    public interface IGlueDataRepository
    {
        Task AddWeighingAsync(GlueWeighingRecord weighing);

        /// <summary>The weighings from start up to end, oldest first.</summary>
        Task<IReadOnlyList<GlueWeighingRecord>> GetWeighingsAsync(DateTime start, DateTime end);

        /// <summary>Saves one calibration; its CalibratedAt is the row's time (now when null).</summary>
        Task AddRegressionAsync(GlueRegression regression);

        /// <summary>The newest calibration of each gantry and path.</summary>
        Task<IReadOnlyList<GlueRegression>> GetLatestRegressionsAsync();

        /// <summary>One gantry's cartridge and, when known, nozzle figures at <paramref name="time"/>.</summary>
        Task AddHealthAsync(DateTime time, GlueCartridgeStatus cartridge, NozzleHealthRecord nozzle);

        /// <summary>The newest row of each gantry; null when there is none.</summary>
        Task<GlueHealthSnapshot> GetLatestHealthAsync();
    }
}
