using Master.SharedUtilities;
using Quartz;
using System;
using System.Configuration;
using System.Threading.Tasks;

namespace Master.Scheduler
{
    /// <summary>
    /// Deletes the glue weighing and glue health rows older than App.config
    /// RetentionDaysForGlueData (100 when missing). At least 7 days are kept: HIVE reads the
    /// last week's weighings for every unit. The newest calibration of each gantry and path stays.
    /// </summary>
    public class DeleteGlueDataJob : IJob
    {
        private const int DefaultDays = 100;
        private const int MinimumDays = 7;

        public Task Execute(IJobExecutionContext context)
        {
            int retentionDays;
            if (!int.TryParse(ConfigurationManager.AppSettings["RetentionDaysForGlueData"], out retentionDays))
                retentionDays = DefaultDays;

            GlobalClass.DataAccess?.DeleteGlueDataBefore(DateTime.Now.AddDays(-Math.Max(MinimumDays, retentionDays)));

            return Task.CompletedTask;
        }
    }
}
