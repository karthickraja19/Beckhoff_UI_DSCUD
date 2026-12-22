using Master.SharedUtilities;
using Quartz;
using System;
using System.Configuration;
using System.Threading.Tasks;

namespace Master.Scheduler
{
    /// <summary>
    /// Deletes the rows of every [CustomLog_...] table older than App.config
    /// RetentionDaysForCustomLogData. Without a usable value there nothing is deleted.
    /// </summary>
    public class DeleteCustomLogDataJob : IJob
    {
        public Task Execute(IJobExecutionContext context)
        {
            int retentionDays;
            if (!int.TryParse(ConfigurationManager.AppSettings["RetentionDaysForCustomLogData"], out retentionDays) || retentionDays < 0)
            {
                Teal.Library.Log.Logger.WriteLog(Teal.Library.Log.LogType.Error, "Scheduler", "DeleteCustomLogData",
                    "RetentionDaysForCustomLogData in App.config is missing or not a number of days, so no custom log rows are deleted.", string.Empty);
                return Task.CompletedTask;
            }

            try
            {
                GlobalClass.DataAccess?.DeleteCustomLogDataBefore(DateTime.Now.AddDays(-retentionDays));
            }
            catch (Exception ex)
            {
                Teal.Library.Log.Logger.WriteLog(Teal.Library.Log.LogType.Error, "Scheduler", "DeleteCustomLogData",
                    "The old custom log rows could not be deleted: " + ex.Message, ex.ToString());
            }

            return Task.CompletedTask;
        }
    }
}
