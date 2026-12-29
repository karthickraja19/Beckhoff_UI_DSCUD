using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Services;

namespace Nova.Wpf.App.Services
{
    /// <summary>
    /// The Maintenance Checker's Download and Upload buttons (DFM v5.6 pp.32-35, PD-01) over
    /// the MES GetCmdResult API. DFM v5.6 gives the flow but not the MES commands, so the
    /// contract below is the one the Audio Machine Simulator answers; the command names come
    /// from App.config (MesChecklistDownloadCmd, MesChecklistUploadCmd) so they can be changed
    /// to MES's own once MES publishes them.
    /// <list type="bullet">
    /// <item>Download: pCmd GET_MAINTAIN_CHECKLIST, serial_Number Daily / Weekly / Monthly.
    /// RetMsg is a JSON array of the checklist rows, named as <see cref="ChecklistItemEntry"/>.</item>
    /// <item>Upload: pCmd UPLOAD_MAINTAIN_CHECKLIST, serial_Number the submission id, empNo the
    /// card swiped for the upload (p.35), testData INTERVAL=..$SCHEDULED=..$SUBMITTED=.., results
    /// a JSON array of {Id, Value, IsCompleted, Notes}. RetMsg ACK_ID=.. when MES took it.</item>
    /// </list>
    /// </summary>
    public sealed class MesMaintenanceChecklistTransport : IMaintenanceChecklistTransport
    {
        public const string DefaultDownloadCommand = "GET_MAINTAIN_CHECKLIST";
        public const string DefaultUploadCommand = "UPLOAD_MAINTAIN_CHECKLIST";

        private readonly IMesClient _mes;
        private readonly string _downloadCommand;
        private readonly string _uploadCommand;

        /// <param name="downloadCommand">The pCmd for Download; blank = GET_MAINTAIN_CHECKLIST.</param>
        /// <param name="uploadCommand">The pCmd for Upload; blank = UPLOAD_MAINTAIN_CHECKLIST.</param>
        public MesMaintenanceChecklistTransport(IMesClient mes, string downloadCommand = null, string uploadCommand = null)
        {
            _mes = mes;
            _downloadCommand = string.IsNullOrWhiteSpace(downloadCommand) ? DefaultDownloadCommand : downloadCommand.Trim();
            _uploadCommand = string.IsNullOrWhiteSpace(uploadCommand) ? DefaultUploadCommand : uploadCommand.Trim();
        }

        /// <summary>False until MesUrl is set: the tab then says the transport is not configured.</summary>
        public bool IsConfigured
        {
            get { return _mes != null && _mes.IsConfigured; }
        }

        /// <exception cref="InvalidOperationException">MES not reached, refused, or answered something unreadable; the message says which.</exception>
        public async Task<IReadOnlyList<ChecklistItemEntry>> DownloadChecklistAsync(ChecklistInterval interval, CancellationToken cancellationToken = default)
        {
            MesResult answer = await _mes.GetCmdResultAsync(_downloadCommand, interval.ToString()).ConfigureAwait(false);
            if (!answer.Reached)
                throw new InvalidOperationException(answer.Message);
            if (!answer.Ok)
                throw new InvalidOperationException("MES refused the download: " + answer.Message);

            JArray rows;
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(answer.Message ?? string.Empty)) { DateParseHandling = DateParseHandling.DateTime })
                    rows = JArray.Load(reader);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("MES's checklist is not a JSON list of items: " + ex.Message);
            }

            var items = new List<ChecklistItemEntry>(rows.Count);
            foreach (JObject row in rows.OfType<JObject>())
            {
                ChecklistItemEntry item = row.ToObject<ChecklistItemEntry>();
                if (item == null || string.IsNullOrWhiteSpace(item.Id))
                    continue;

                // A row that does not say its interval belongs to the one asked for.
                if (!Enum.IsDefined(typeof(ChecklistInterval), item.Interval))
                    item.Interval = interval;

                // Results are filled in on the machine, never taken from MES.
                item.Value = string.Empty;
                item.IsCompleted = false;
                item.Notes = string.Empty;
                items.Add(item);
            }

            return items;
        }

        public async Task<(bool Accepted, string AcknowledgementId, string Message)> UploadChecklistAsync(ChecklistSubmissionRecord record, CancellationToken cancellationToken = default)
        {
            if (record == null)
                throw new ArgumentNullException(nameof(record));

            var results = new JArray(record.Items.Select(i => new JObject
            {
                ["Id"] = i.Id ?? string.Empty,
                ["Value"] = i.Value ?? string.Empty,
                ["IsCompleted"] = i.IsCompleted,
                ["Notes"] = i.Notes ?? string.Empty,
            }));

            string testData = "INTERVAL=" + record.Interval
                + "$SCHEDULED=" + record.ScheduledForDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + "$SUBMITTED=" + record.SubmittedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            MesResult answer = await _mes.GetCmdResultAsync(
                _uploadCommand,
                record.SubmissionId,
                testData,
                results.ToString(Formatting.None),
                record.OperatorUid ?? string.Empty).ConfigureAwait(false);

            if (!answer.Reached)
                return (false, string.Empty, answer.Message);
            if (!answer.Ok)
                return (false, string.Empty, "MES refused the checklist: " + answer.Message);

            return (true, Field(answer.Message, "ACK_ID"), "Checklist uploaded to MES. " + answer.Message);
        }

        private static string Field(string message, string name)
        {
            foreach (string part in (message ?? string.Empty).Split(',', ';', '$'))
            {
                int equals = part.IndexOf('=');
                if (equals > 0 && string.Equals(part.Substring(0, equals).Trim(), name, StringComparison.OrdinalIgnoreCase))
                    return part.Substring(equals + 1).Trim();
            }

            return string.Empty;
        }
    }
}
