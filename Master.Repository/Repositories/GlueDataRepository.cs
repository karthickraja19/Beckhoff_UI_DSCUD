using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nova.Abstractions.Data.Models;
using Nova.Abstractions.Data.Repositories;

namespace Master.Repository
{
    /// <summary>
    /// <see cref="IGlueDataRepository"/> over [GlueWeighingData], [GlueRegressionData] and
    /// [GlueHealthData] (Master.DB.Scripts\GlueData.sql), the same way
    /// <see cref="ProductionRecorder"/> works over [ProductionData].
    /// </summary>
    public sealed class GlueDataRepository : IGlueDataRepository
    {
        private readonly IDataAccess _dataAccess;

        public GlueDataRepository(IDataAccess dataAccess)
        {
            _dataAccess = dataAccess ?? throw new ArgumentNullException(nameof(dataAccess));
        }

        public Task AddWeighingAsync(GlueWeighingRecord weighing)
        {
            if (weighing == null)
                throw new ArgumentNullException(nameof(weighing));

            return Task.Run(() => _dataAccess.AddGlueWeighingData(new GlueWeighingData
            {
                WeighingTime = weighing.Time,
                Shift = weighing.Shift ?? string.Empty,
                Gantry = weighing.Gantry ?? string.Empty,
                Path = weighing.Path,
                Speed = weighing.DispenseSpeed,
                WeightMg = weighing.WeightMg,
                NominalMg = weighing.NominalMg,
                LowerLimitMg = weighing.LowerLimitMg,
                UpperLimitMg = weighing.UpperLimitMg,
                Result = weighing.IsPass,
            }));
        }

        public Task<IReadOnlyList<GlueWeighingRecord>> GetWeighingsAsync(DateTime start, DateTime end)
        {
            return Task.Run<IReadOnlyList<GlueWeighingRecord>>(() => _dataAccess.GetGlueWeighingData(start, end)
                .Select(row => new GlueWeighingRecord
                {
                    Time = row.WeighingTime,
                    Shift = row.Shift,
                    Gantry = row.Gantry,
                    Path = row.Path,
                    DispenseSpeed = row.Speed,
                    WeightMg = row.WeightMg,
                    NominalMg = row.NominalMg,
                    LowerLimitMg = row.LowerLimitMg,
                    UpperLimitMg = row.UpperLimitMg,
                })
                .ToList());
        }

        public Task AddRegressionAsync(GlueRegression regression)
        {
            if (regression == null)
                throw new ArgumentNullException(nameof(regression));

            return Task.Run(() => _dataAccess.AddGlueRegressionData(new GlueRegressionData
            {
                CalibratedAt = regression.CalibratedAt ?? DateTime.Now,
                Gantry = regression.Gantry ?? string.Empty,
                Path = regression.Path,
                W = regression.W,
                B = regression.B,
                R2 = double.IsNaN(regression.R2) ? (double?)null : regression.R2,
            }));
        }

        public Task<IReadOnlyList<GlueRegression>> GetLatestRegressionsAsync()
        {
            return Task.Run<IReadOnlyList<GlueRegression>>(() => _dataAccess.GetLatestGlueRegressionData()
                .Select(row => new GlueRegression
                {
                    Gantry = row.Gantry,
                    Path = row.Path,
                    W = row.W,
                    B = row.B,
                    R2 = row.R2 ?? double.NaN,
                    CalibratedAt = row.CalibratedAt,
                    InputName = "Dispensing speed (mm/s)",
                })
                .ToList());
        }

        public Task AddHealthAsync(DateTime time, GlueCartridgeStatus cartridge, NozzleHealthRecord nozzle)
        {
            if (cartridge == null)
                throw new ArgumentNullException(nameof(cartridge));

            return Task.Run(() => _dataAccess.AddGlueHealthData(new GlueHealthData
            {
                RecordTime = time,
                Gantry = cartridge.Gantry ?? string.Empty,
                GlueSn = cartridge.GlueSn,
                GlueChangedAt = cartridge.ChangedAt,
                ProducedQty = cartridge.ProducedQty,
                LongPurgeCycles = cartridge.LongPurgeCycles,
                ShortPurgeCycles = cartridge.ShortPurgeCycles,
                WeighingCycles = cartridge.WeighingCycles,
                RemainingPotLifeHours = cartridge.RemainingPotLifeHours,
                ValveSn = nozzle?.ValveSn,
                NozzleId = nozzle?.NozzleId,
                NozzleHoursLeft = nozzle?.Value,
                NozzleLifeHours = nozzle?.UpperLimit,
            }));
        }

        public Task<GlueHealthSnapshot> GetLatestHealthAsync()
        {
            return Task.Run(() =>
            {
                List<GlueHealthData> rows = _dataAccess.GetLatestGlueHealthData();
                if (rows.Count == 0)
                    return null;

                return new GlueHealthSnapshot
                {
                    SavedAt = rows.Max(r => r.RecordTime),
                    Cartridges = rows.Select(r => new GlueCartridgeStatus
                    {
                        Gantry = r.Gantry,
                        GlueSn = r.GlueSn,
                        ChangedAt = r.GlueChangedAt,
                        ProducedQty = r.ProducedQty,
                        LongPurgeCycles = r.LongPurgeCycles,
                        ShortPurgeCycles = r.ShortPurgeCycles,
                        WeighingCycles = r.WeighingCycles,
                        RemainingPotLifeHours = r.RemainingPotLifeHours,
                    }).ToList(),
                    Nozzles = rows.Where(r => r.NozzleHoursLeft.HasValue).Select(r => new NozzleHealthRecord
                    {
                        Gantry = r.Gantry,
                        ValveSn = r.ValveSn,
                        NozzleId = r.NozzleId,
                        Value = r.NozzleHoursLeft.Value,
                        LowerLimit = 0,
                        UpperLimit = r.NozzleLifeHours ?? 0,
                    }).ToList(),
                };
            });
        }
    }
}
