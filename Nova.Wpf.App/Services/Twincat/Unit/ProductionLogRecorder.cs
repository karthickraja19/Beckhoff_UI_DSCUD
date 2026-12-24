using System;
using Nova.Abstractions.Data.Repositories;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Saves each row of the PLC's production custom log (<see cref="ProductionLogModel"/>) as one
    /// [ProductionData] row - the rows Home and the Data page read. It is the
    /// <c>rowHandler</c> of <see cref="PlcCustomLogBridge"/>; the CSV row is written as before.
    /// </summary>
    /// <remarks>
    /// The log row carries no time: the row is saved as finished when the HMI takes it, which
    /// the bridge does within milliseconds of the PLC logging it (or on start-up, for a row
    /// logged while the HMI was away), and started one cycle time earlier - the same as
    /// <see cref="PlcUnitDoneWatcher"/> does. Shift and date come from the shift of that time.
    /// </remarks>
    public sealed class ProductionLogRecorder
    {
        public const string LogKey = "DryRun";

        private readonly IProductionRecorder _recorder;

        public ProductionLogRecorder(IProductionRecorder recorder)
        {
            _recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        }

        /// <summary>Matches <see cref="PlcCustomLogBridge"/>'s row handler: other logs are ignored.</summary>
        public void OnRow(string key, object model)
        {
            if (!string.Equals(key, LogKey, StringComparison.OrdinalIgnoreCase) || !(model is DryRunLogModel row))
                return;

            string serial = (row.Barcode ?? string.Empty).Trim();
            double cycle = Math.Max(0, row.CycleTime);

            _recorder.RecordAsync(new ProductionUnitRecord
            {
                ProductCode = serial,
                IsPass = true,
                CycleTimeSeconds = cycle,
                ProductionTime = DateTime.Now.AddSeconds(-cycle),
                Iteration = 1,
                TossingCount = 0,
            }).GetAwaiter().GetResult();
        }
    }
}
