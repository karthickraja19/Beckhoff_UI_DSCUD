using System.Collections.Generic;

namespace Nova.Abstractions.Data.Repositories
{
    /// <summary>Saves custom log rows, each log in its own table (Master.DB.Scripts\CustomLogTables.sql).</summary>
    public interface ICustomLogRepository
    {
        /// <summary>Inserts one row into [CustomLog_{logName}]: LogTime, then each value in the column of its name. Throws when it cannot be saved.</summary>
        void Insert(string logName, IReadOnlyDictionary<string, object> values);
    }
}
