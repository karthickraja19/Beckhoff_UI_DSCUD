using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Nova.Abstractions.Services;

namespace Nova.Core.Services
{
    /// <summary>
    /// The CM's RMS over HTTP, as the RMS Implementation SOP (2026-06-23) logs it:
    /// <code>
    /// POST http://{host}/api/Machine/GetRmsActive   {"terminalName":"ITBG_E02-1FT-01B_1_STATION120"}
    /// {"Result":true,"Message":"Success","Data":{"Side":"L","Version":"1.0.1","FileHash":"40f0...","Url":"http://..."}}
    /// {"Result":false,"Message":"NG;terminalName is required","Data":null}
    /// </code>
    /// The file itself is a GET of Url.
    /// </summary>
    public sealed class HttpRmsTransport : IRmsTransport, IDisposable
    {
        private const string ActivePath = "/api/Machine/GetRmsActive";

        /// <summary>START waits for this answer, so a dead network must not hold it for long.</summary>
        private static readonly TimeSpan InfoTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(60);

        private readonly Func<string> _serverUrl;
        private readonly string _terminalName;
        private readonly IRmsLog _log;

        // Each request has its own timeout below.
        private readonly HttpClient _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        /// <param name="serverUrl">The MES host, or the full GetRmsActive address; blank = no RMS.</param>
        /// <param name="terminalName">The Station ID RMS knows this machine by (App.config TerminalName).</param>
        public HttpRmsTransport(Func<string> serverUrl, string terminalName, IRmsLog log)
        {
            _serverUrl = serverUrl ?? throw new ArgumentNullException(nameof(serverUrl));
            _terminalName = (terminalName ?? string.Empty).Trim();
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_serverUrl());

        public async Task<RmsMetadata> FetchMetadataAsync(CancellationToken cancellationToken = default)
        {
            string url = ActiveUrl(_serverUrl());
            string request = new JObject { ["terminalName"] = _terminalName }.ToString(Formatting.None);
            _log.Write("GetRmsActive " + url + " request: " + request);

            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                cancel.CancelAfter(InfoTimeout);
                using (var content = new StringContent(request, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = await _http.PostAsync(url, content, cancel.Token).ConfigureAwait(false))
                {
                    string answer = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    _log.Write("GetRmsActive answer (" + (int)response.StatusCode + "): " + answer);

                    if (!response.IsSuccessStatusCode)
                        throw new RmsReplyException("HTTP " + (int)response.StatusCode);

                    return Read(answer, url);
                }
            }
        }

        public async Task DownloadArchiveAsync(RmsMetadata metadata, string destinationZipPath, CancellationToken cancellationToken = default)
        {
            _log.Write("Download " + metadata.DownloadUrl);

            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                cancel.CancelAfter(DownloadTimeout);
                using (HttpResponseMessage response = await _http.GetAsync(metadata.DownloadUrl, cancel.Token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new RmsReplyException("HTTP " + (int)response.StatusCode);

                    using (FileStream file = File.Create(destinationZipPath))
                        await response.Content.CopyToAsync(file).ConfigureAwait(false);
                }
            }

            _log.Write("Download finished: " + destinationZipPath);
        }

        public void Dispose()
        {
            _http.Dispose();
        }

        /// <summary>A bare host has the SOP's path added, as MesUrl does with its own.</summary>
        private static string ActiveUrl(string configured)
        {
            string url = configured.Trim().TrimEnd('/');
            return url.IndexOf("/api/", StringComparison.OrdinalIgnoreCase) >= 0 ? url : url + ActivePath;
        }

        private static RmsMetadata Read(string answer, string requestUrl)
        {
            JObject reply;
            try
            {
                // Dates stay as written: a version such as "2026-12-01" is not to be turned into one.
                using (var reader = new JsonTextReader(new StringReader(answer ?? string.Empty)) { DateParseHandling = DateParseHandling.None })
                    reply = JObject.Load(reader);
            }
            catch (JsonException)
            {
                throw new RmsReplyException("the answer is not JSON");
            }

            var data = reply.GetValue("Data", StringComparison.OrdinalIgnoreCase) as JObject;
            if (!string.Equals(Text(reply, "Result"), "true", StringComparison.OrdinalIgnoreCase) || data == null)
            {
                string message = Text(reply, "Message");
                throw new RmsReplyException(message.Length > 0 ? message : "no Data in the answer");
            }

            string hash = Text(data, "FileHash");
            Uri file;
            if (hash.Length == 0 || !Uri.TryCreate(new Uri(requestUrl), Text(data, "Url"), out file))
                throw new RmsReplyException("FileHash or Url is missing");

            return new RmsMetadata
            {
                Version = Text(data, "Version"),
                Hash = hash,
                DownloadUrl = file.AbsoluteUri,
                MinClientVersion = Text(data, "MinClientVersion"),
            };
        }

        private static string Text(JObject from, string key)
        {
            JToken value = from.GetValue(key, StringComparison.OrdinalIgnoreCase);
            return value == null || value.Type == JTokenType.Null ? string.Empty : value.ToString().Trim();
        }
    }
}
