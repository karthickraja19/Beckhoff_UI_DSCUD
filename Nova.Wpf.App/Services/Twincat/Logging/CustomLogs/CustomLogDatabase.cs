using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Nova.Abstractions.Data.Repositories;

namespace Nova.Wpf.App.Services.Twincat
{
    /// <summary>
    /// Saves each custom log row in the database; the model decides where:
    /// <list type="bullet">
    /// <item><see cref="ProductionLogModel"/>: [ProductionData], which Home and the Data page read;</item>
    /// <item>every other model: its log's own table [CustomLog_{key}], each field in the column of its name.</item>
    /// </list>
    /// A new model needs its table (Master.DB.Scripts\CustomLogTables.sql) and nothing here. One that
    /// must be saved in some other way gets a case in <see cref="Save"/>.
    /// </summary>
    public sealed class CustomLogDatabase
    {
        public const string ProductionKey = "Production";

        private readonly IProductionRecorder _production;
        private readonly ICustomLogRepository _logs;

        public CustomLogDatabase(IProductionRecorder production, ICustomLogRepository logs)
        {
            _production = production ?? throw new ArgumentNullException(nameof(production));
            _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        }

        /// <summary>Saves one row. Throws when it cannot be saved.</summary>
        /// <param name="key">The log's key in <c>CustomLogs.All</c>.</param>
        public void Save(string key, object model)
        {
            switch (model)
            {
                case ProductionLogModel unit:
                    SaveProduction(unit);
                    break;

                case DryRunLogModel unit:
                    SaveProductionForDryrun(unit);
                    break;

                default:
                    _logs.Insert(key, FieldsOf(model));
                    break;
            }
        }

        /// <summary>
        /// The log row carries no time: the unit finished now and started one cycle time earlier.
        /// The recorder adds the shift and date.
        /// </summary>
        private void SaveProduction(ProductionLogModel row)
        {
            double cycle = row.CycleTime > 0 ? row.CycleTime : 0;   // NaN counts as none
            _production.RecordAsync(new ProductionUnitRecord
            {
                ProductCode = (row.ProductCode ?? string.Empty).Trim(),
                IsPass = row.ProductionStatus,
                CycleTimeSeconds = cycle,
                ProductionTime = DateTime.Now.AddSeconds(-cycle),
                Iteration = row.Iteration > 0 ? row.Iteration : 1,
                TossingCount = row.Tossing ? 1 : 0,
            }).GetAwaiter().GetResult();
        }
        private void SaveProductionForDryrun(DryRunLogModel row)
        {
            double cycle = row.CycleTime > 0 ? row.CycleTime : 0;   // NaN counts as none
            _production.RecordAsync(new ProductionUnitRecord
            {
                ProductCode = (row.Barcode ?? string.Empty).Trim(),
                IsPass = true,
                CycleTimeSeconds = cycle,
                ProductionTime = DateTime.Now.AddSeconds(-cycle),
                Iteration = 1,
                TossingCount = 0,
            }).GetAwaiter().GetResult();
        }

        /// <summary>The model's public fields, whatever they are: name and value.</summary>
        private static Dictionary<string, object> FieldsOf(object model)
        {
            return model.GetType()
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .ToDictionary(field => field.Name, field => field.GetValue(model));
        }
    }
}
