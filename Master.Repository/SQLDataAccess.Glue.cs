using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;

namespace Master.Repository
{
    /// <summary>The glue tables of the Data page's Glue and Health tabs (Master.DB.Scripts\GlueData.sql).</summary>
    public partial class SQLDataAccess
    {
        // ==================================================================
        // Glue: [GlueWeighingData], [GlueRegressionData], [GlueHealthData]
        // (Master.DB.Scripts\GlueData.sql). Errors are thrown to the caller.
        // ==================================================================

        private static object DbValue(object value)
        {
            return value ?? DBNull.Value;
        }

        public void AddGlueWeighingData(GlueWeighingData weighing)
        {
            string query = @"INSERT INTO [TEAL_Master].[dbo].[GlueWeighingData]
           ([WeighingTime], [Shift], [Gantry], [Path], [Speed], [WeightMg], [NominalMg], [LowerLimitMg], [UpperLimitMg], [Result])
                VALUES
           (@WeighingTime, @Shift, @Gantry, @Path, @Speed, @WeightMg, @NominalMg, @LowerLimitMg, @UpperLimitMg, @Result)";

            using (SqlConnection connection = new SqlConnection(_connectionString))
            using (SqlCommand command = new SqlCommand(query, connection))
            {
                command.Parameters.Add("@WeighingTime", SqlDbType.DateTime2).Value = weighing.WeighingTime;
                command.Parameters.Add("@Shift", SqlDbType.NVarChar, 50).Value = weighing.Shift ?? string.Empty;
                command.Parameters.Add("@Gantry", SqlDbType.NVarChar, 50).Value = weighing.Gantry ?? string.Empty;
                command.Parameters.Add("@Path", SqlDbType.Int).Value = weighing.Path;
                command.Parameters.Add("@Speed", SqlDbType.Float).Value = weighing.Speed;
                command.Parameters.Add("@WeightMg", SqlDbType.Float).Value = weighing.WeightMg;
                command.Parameters.Add("@NominalMg", SqlDbType.Float).Value = weighing.NominalMg;
                command.Parameters.Add("@LowerLimitMg", SqlDbType.Float).Value = weighing.LowerLimitMg;
                command.Parameters.Add("@UpperLimitMg", SqlDbType.Float).Value = weighing.UpperLimitMg;
                command.Parameters.Add("@Result", SqlDbType.Bit).Value = weighing.Result;

                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        public List<GlueWeighingData> GetGlueWeighingData(DateTime start, DateTime end)
        {
            var list = new List<GlueWeighingData>();
            string query = @"SELECT [WeighingTime], [Shift], [Gantry], [Path], [Speed], [WeightMg], [NominalMg], [LowerLimitMg], [UpperLimitMg], [Result]
                             FROM [TEAL_Master].[dbo].[GlueWeighingData]
                             WHERE [WeighingTime] >= @Start AND [WeighingTime] < @End
                             ORDER BY [WeighingTime], [Id]";

            using (SqlConnection conn = new SqlConnection(_connectionString))
            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                cmd.Parameters.Add("@Start", SqlDbType.DateTime2).Value = start;
                cmd.Parameters.Add("@End", SqlDbType.DateTime2).Value = end;
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new GlueWeighingData
                        {
                            WeighingTime = reader.GetDateTime(0),
                            Shift = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Gantry = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            Path = reader.GetInt32(3),
                            Speed = reader.GetDouble(4),
                            WeightMg = reader.GetDouble(5),
                            NominalMg = reader.GetDouble(6),
                            LowerLimitMg = reader.GetDouble(7),
                            UpperLimitMg = reader.GetDouble(8),
                            Result = reader.GetBoolean(9),
                        });
                    }
                }
            }

            return list;
        }

        public void AddGlueRegressionData(GlueRegressionData regression)
        {
            string query = @"INSERT INTO [TEAL_Master].[dbo].[GlueRegressionData]
           ([CalibratedAt], [Gantry], [Path], [W], [B], [R2])
                VALUES
           (@CalibratedAt, @Gantry, @Path, @W, @B, @R2)";

            using (SqlConnection connection = new SqlConnection(_connectionString))
            using (SqlCommand command = new SqlCommand(query, connection))
            {
                command.Parameters.Add("@CalibratedAt", SqlDbType.DateTime2).Value = regression.CalibratedAt;
                command.Parameters.Add("@Gantry", SqlDbType.NVarChar, 50).Value = regression.Gantry ?? string.Empty;
                command.Parameters.Add("@Path", SqlDbType.Int).Value = regression.Path;
                command.Parameters.Add("@W", SqlDbType.Float).Value = regression.W;
                command.Parameters.Add("@B", SqlDbType.Float).Value = regression.B;
                command.Parameters.Add("@R2", SqlDbType.Float).Value = DbValue(regression.R2);

                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        public List<GlueRegressionData> GetLatestGlueRegressionData()
        {
            var list = new List<GlueRegressionData>();
            string query = @"SELECT [CalibratedAt], [Gantry], [Path], [W], [B], [R2]
                             FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY [Gantry], [Path] ORDER BY [CalibratedAt] DESC, [Id] DESC) AS [Rank]
                                   FROM [TEAL_Master].[dbo].[GlueRegressionData]) AS [Latest]
                             WHERE [Rank] = 1
                             ORDER BY [Gantry], [Path]";

            using (SqlConnection conn = new SqlConnection(_connectionString))
            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new GlueRegressionData
                        {
                            CalibratedAt = reader.GetDateTime(0),
                            Gantry = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            Path = reader.GetInt32(2),
                            W = reader.GetDouble(3),
                            B = reader.GetDouble(4),
                            R2 = reader.IsDBNull(5) ? (double?)null : reader.GetDouble(5),
                        });
                    }
                }
            }

            return list;
        }

        public void AddGlueHealthData(GlueHealthData health)
        {
            string query = @"INSERT INTO [TEAL_Master].[dbo].[GlueHealthData]
           ([RecordTime], [Gantry], [GlueSn], [GlueChangedAt], [ProducedQty], [LongPurgeCycles], [ShortPurgeCycles], [WeighingCycles],
            [RemainingPotLifeHours], [ValveSn], [NozzleId], [NozzleHoursLeft], [NozzleLifeHours])
                VALUES
           (@RecordTime, @Gantry, @GlueSn, @GlueChangedAt, @ProducedQty, @LongPurgeCycles, @ShortPurgeCycles, @WeighingCycles,
            @RemainingPotLifeHours, @ValveSn, @NozzleId, @NozzleHoursLeft, @NozzleLifeHours)";

            using (SqlConnection connection = new SqlConnection(_connectionString))
            using (SqlCommand command = new SqlCommand(query, connection))
            {
                command.Parameters.Add("@RecordTime", SqlDbType.DateTime2).Value = health.RecordTime;
                command.Parameters.Add("@Gantry", SqlDbType.NVarChar, 50).Value = health.Gantry ?? string.Empty;
                command.Parameters.Add("@GlueSn", SqlDbType.NVarChar, 100).Value = DbValue(health.GlueSn);
                command.Parameters.Add("@GlueChangedAt", SqlDbType.DateTime2).Value = DbValue(health.GlueChangedAt);
                command.Parameters.Add("@ProducedQty", SqlDbType.Int).Value = health.ProducedQty;
                command.Parameters.Add("@LongPurgeCycles", SqlDbType.Int).Value = health.LongPurgeCycles;
                command.Parameters.Add("@ShortPurgeCycles", SqlDbType.Int).Value = health.ShortPurgeCycles;
                command.Parameters.Add("@WeighingCycles", SqlDbType.Int).Value = health.WeighingCycles;
                command.Parameters.Add("@RemainingPotLifeHours", SqlDbType.Float).Value = DbValue(health.RemainingPotLifeHours);
                command.Parameters.Add("@ValveSn", SqlDbType.NVarChar, 100).Value = DbValue(health.ValveSn);
                command.Parameters.Add("@NozzleId", SqlDbType.NVarChar, 100).Value = DbValue(health.NozzleId);
                command.Parameters.Add("@NozzleHoursLeft", SqlDbType.Float).Value = DbValue(health.NozzleHoursLeft);
                command.Parameters.Add("@NozzleLifeHours", SqlDbType.Float).Value = DbValue(health.NozzleLifeHours);

                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        public List<GlueHealthData> GetLatestGlueHealthData()
        {
            var list = new List<GlueHealthData>();
            string query = @"SELECT [RecordTime], [Gantry], [GlueSn], [GlueChangedAt], [ProducedQty], [LongPurgeCycles], [ShortPurgeCycles], [WeighingCycles],
                                    [RemainingPotLifeHours], [ValveSn], [NozzleId], [NozzleHoursLeft], [NozzleLifeHours]
                             FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY [Gantry] ORDER BY [RecordTime] DESC, [Id] DESC) AS [Rank]
                                   FROM [TEAL_Master].[dbo].[GlueHealthData]) AS [Latest]
                             WHERE [Rank] = 1
                             ORDER BY [Gantry]";

            using (SqlConnection conn = new SqlConnection(_connectionString))
            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                conn.Open();
                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        list.Add(new GlueHealthData
                        {
                            RecordTime = reader.GetDateTime(0),
                            Gantry = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            GlueSn = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            GlueChangedAt = reader.IsDBNull(3) ? (DateTime?)null : reader.GetDateTime(3),
                            ProducedQty = reader.GetInt32(4),
                            LongPurgeCycles = reader.GetInt32(5),
                            ShortPurgeCycles = reader.GetInt32(6),
                            WeighingCycles = reader.GetInt32(7),
                            RemainingPotLifeHours = reader.IsDBNull(8) ? (double?)null : reader.GetDouble(8),
                            ValveSn = reader.IsDBNull(9) ? string.Empty : reader.GetString(9),
                            NozzleId = reader.IsDBNull(10) ? string.Empty : reader.GetString(10),
                            NozzleHoursLeft = reader.IsDBNull(11) ? (double?)null : reader.GetDouble(11),
                            NozzleLifeHours = reader.IsDBNull(12) ? (double?)null : reader.GetDouble(12),
                        });
                    }
                }
            }

            return list;
        }

        public void DeleteGlueDataBefore(DateTime retentionDate)
        {
            string query = @"DELETE FROM [TEAL_Master].[dbo].[GlueWeighingData] WHERE [WeighingTime] < @RetentionDate;
                             DELETE FROM [TEAL_Master].[dbo].[GlueHealthData] WHERE [RecordTime] < @RetentionDate;
                             DELETE [Old] FROM [TEAL_Master].[dbo].[GlueRegressionData] AS [Old]
                             WHERE [Old].[CalibratedAt] < @RetentionDate
                               AND EXISTS (SELECT 1 FROM [TEAL_Master].[dbo].[GlueRegressionData] AS [Newer]
                                           WHERE [Newer].[Gantry] = [Old].[Gantry] AND [Newer].[Path] = [Old].[Path]
                                             AND ([Newer].[CalibratedAt] > [Old].[CalibratedAt]
                                                  OR ([Newer].[CalibratedAt] = [Old].[CalibratedAt] AND [Newer].[Id] > [Old].[Id])));";

            using (SqlConnection conn = new SqlConnection(_connectionString))
            using (SqlCommand cmd = new SqlCommand(query, conn))
            {
                cmd.Parameters.Add("@RetentionDate", SqlDbType.DateTime2).Value = retentionDate.Date;

                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }
    }
}
