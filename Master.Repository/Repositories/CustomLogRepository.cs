using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Nova.Abstractions.Data.Repositories;

namespace Master.Repository
{
    /// <summary>
    /// <see cref="ICustomLogRepository"/> over the [CustomLog_...] tables. It only inserts: the tables
    /// are made by hand with Master.DB.Scripts\CustomLogTables.sql.
    /// </summary>
    public sealed class CustomLogRepository : ICustomLogRepository
    {
        public const string TablePrefix = "CustomLog_";

        private readonly string _connectionString;

        public CustomLogRepository(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        public void Insert(string logName, IReadOnlyDictionary<string, object> values)
        {
            string columns = string.Concat(values.Keys.Select(name => ", " + Quote(name)));
            string parameters = string.Concat(values.Keys.Select((name, i) => ", @p" + i));
            string query = "INSERT INTO [dbo]." + Quote(TablePrefix + logName)
                + " ([LogTime]" + columns + ") VALUES (@LogTime" + parameters + ")";

            using (SqlConnection connection = new SqlConnection(_connectionString))
            using (SqlCommand command = new SqlCommand(query, connection))
            {
                command.Parameters.Add("@LogTime", SqlDbType.DateTime2).Value = DateTime.Now;
                int i = 0;
                foreach (object value in values.Values)
                    command.Parameters.AddWithValue("@p" + i++, ToSql(value));

                connection.Open();
                command.ExecuteNonQuery();
            }
        }

        /// <summary>SQL Server has no unsigned numbers but tinyint, no NaN and no infinity.</summary>
        private static object ToSql(object value)
        {
            switch (value)
            {
                case null: return DBNull.Value;
                case double d when double.IsNaN(d) || double.IsInfinity(d): return DBNull.Value;
                case float f when float.IsNaN(f) || float.IsInfinity(f): return DBNull.Value;
                case sbyte b: return (short)b;
                case ushort s: return (int)s;
                case uint n: return (long)n;
                case ulong l: return (decimal)l;
                default: return value;
            }
        }

        private static string Quote(string name)
        {
            return "[" + name.Replace("]", "]]") + "]";
        }
    }
}
