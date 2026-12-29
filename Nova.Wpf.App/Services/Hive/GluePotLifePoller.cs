using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nova.Abstractions.Services;
using Teal.Library.Log;

namespace Nova.Wpf.App.Services
{
    /// <summary>
    /// S2.4.4.4 section 2.2 (Pot Life Expiry Warning): once the HMI has started, MES is asked every
    /// minute, glue by glue, how long each open cartridge has left - <c>GET_GLUE_TIME_LEFT</c> with
    /// the gantry's glue SN as serial_Number (page 4). The answer
    /// <c>{"Result":true,"RetMsg":"胶水剩余有效时间47.12H"}</c> is 47.12 hours; <c>Result:false</c>
    /// ("NG,胶水未上线或已下线": the glue is not on line) leaves the pot life unknown.
    /// </summary>
    /// <remarks>
    /// <see cref="HoursLeft"/> counts the last answer down by the time since it came, and gives
    /// nothing once no answer has come for <see cref="StaleAfter"/> or the gantry's glue SN changed:
    /// an old figure is never shown as if it were current. The Health tab, the glue warnings and
    /// the pot-life downtime read it through the dispenser service's cartridges. No MesUrl, no query.
    /// </remarks>
    public sealed class GluePotLifePoller : IDisposable
    {
        public const string Command = "GET_GLUE_TIME_LEFT";

        private static readonly TimeSpan PollEvery = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

        // "47.12H", "47.12 H", "47.12h": the number in front of the H; else the only number there is.
        private static readonly Regex HoursPattern = new Regex(@"(-?\d+(?:\.\d+)?)\s*[Hh]", RegexOptions.Compiled);
        private static readonly Regex NumberPattern = new Regex(@"-?\d+(?:\.\d+)?", RegexOptions.Compiled);

        private readonly IMesClient _mes;
        private readonly IConsumableStore _consumables;
        private readonly ConcurrentDictionary<string, Reading> _readings =
            new ConcurrentDictionary<string, Reading>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _lastProblem =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Timer _timer;
        private int _polling;

        public GluePotLifePoller(IMesClient mes, IConsumableStore consumables)
        {
            _mes = mes;
            _consumables = consumables;
        }

        public void Start()
        {
            if (_timer != null || _mes == null || !_mes.IsConfigured || _consumables == null)
                return;

            _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, PollEvery);
        }

        public void Dispose()
        {
            _timer?.Dispose();
            _timer = null;
        }

        /// <summary>
        /// The gantry's remaining pot life in hours, counted down from MES's last answer for this
        /// glue SN; null when MES has not answered for it lately or said the glue is not on line.
        /// </summary>
        public double? HoursLeft(string gantry, string glueSn)
        {
            Reading reading;
            if (string.IsNullOrWhiteSpace(gantry) || string.IsNullOrWhiteSpace(glueSn)
                || !_readings.TryGetValue(gantry.Trim(), out reading)
                || !string.Equals(reading.GlueSn, glueSn.Trim(), StringComparison.Ordinal)
                || !reading.Hours.HasValue)
                return null;

            TimeSpan age = DateTime.Now - reading.At;
            if (age > StaleAfter)
                return null;

            return reading.Hours.Value - Math.Max(0, age.TotalHours);
        }

        private void Poll()
        {
            if (Interlocked.Exchange(ref _polling, 1) == 1)
                return;

            try
            {
                // One after another, as the spec says ("依次").
                foreach (GantryConsumables gantry in (_consumables.Gantries ?? new GantryConsumables[0]).ToList())
                {
                    if (gantry == null || string.IsNullOrWhiteSpace(gantry.Gantry))
                        continue;

                    string glueSn = (gantry.GlueSn ?? string.Empty).Trim();
                    if (glueSn.Length == 0)
                    {
                        Reading removed;
                        _readings.TryRemove(gantry.Gantry.Trim(), out removed);
                        continue;
                    }

                    AskAsync(gantry.Gantry.Trim(), glueSn).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex)
            {
                Problem("poll", "The pot life query to MES failed: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        private async Task AskAsync(string gantry, string glueSn)
        {
            MesResult result = await _mes.GetCmdResultAsync(Command, glueSn).ConfigureAwait(false);

            if (!result.Reached)
            {
                // Keep the last answer: it counts down and goes stale on its own.
                Problem(gantry, Command + " for the " + gantry + " glue " + glueSn + " got no answer: " + result.Message);
                return;
            }

            double hours;
            if (result.Ok && TryParseHours(result.Message, out hours))
            {
                _readings[gantry] = new Reading(glueSn, hours, DateTime.Now);
                string cleared;
                _lastProblem.TryRemove(gantry, out cleared);
                return;
            }

            // Result false (the glue is not on line), or an answer without a number: unknown.
            _readings[gantry] = new Reading(glueSn, null, DateTime.Now);
            Problem(gantry, Command + " for the " + gantry + " glue " + glueSn + ": " + (result.Message ?? "no message")
                + (result.Ok ? " (no hours in the answer)" : string.Empty));
        }

        /// <summary>"胶水剩余有效时间47.12H" -> 47.12.</summary>
        public static bool TryParseHours(string message, out double hours)
        {
            hours = 0;
            if (string.IsNullOrWhiteSpace(message))
                return false;

            Match match = HoursPattern.Match(message);
            if (!match.Success)
            {
                MatchCollection numbers = NumberPattern.Matches(message);
                if (numbers.Count != 1)
                    return false;

                return double.TryParse(numbers[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out hours);
            }

            return double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out hours);
        }

        /// <summary>Logged once per gantry until it changes, so an MES outage does not fill the log every minute.</summary>
        private void Problem(string key, string message)
        {
            string last;
            if (_lastProblem.TryGetValue(key, out last) && last == message)
                return;

            _lastProblem[key] = message;
            Logger.WriteLog(LogType.Error, "Glue", "PotLife", message, string.Empty);
        }

        private sealed class Reading
        {
            public Reading(string glueSn, double? hours, DateTime at)
            {
                GlueSn = glueSn;
                Hours = hours;
                At = at;
            }

            public string GlueSn { get; }

            public double? Hours { get; }

            public DateTime At { get; }
        }
    }
}
