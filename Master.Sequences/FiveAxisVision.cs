using Master.Sequences.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Master.Sequences
{
    // ======================================================================
    //  THE 5 AXIS CALIBRATION'S VISION
    //
    //  Protocol: "5 axis communication protocol.xlsx" (OPT vision system, Ethernet).
    //    translation images (images 1 to 11)
    //                     the HMI sends        Calib_9P_5X,ServoX,ServoY,Position,Trigger          (Position 1 to 11; 10 and 11 are the
    //                                          Z0 +/- 1 mm images added to the SOP: TO CONFIRM with the vision supplier)
    //                     the vision answers   Calib_9P_5X,Position,OK|NG,P1X..P49X,P1Y..P49Y
    //    rotation images  the HMI sends        Calib_Rotate_5X,ServoX,ServoY,ServoA,Position,Trigger  (Position 1 to 25)
    //                     the vision answers   Calib_Rotate_5X,Position,OK|NG,P1X..P49X,P1Y..P49Y
    //    The 49 X values come first, then the 49 Y values: dot k is (PkX, PkY) = (u, v) in pixels.
    //
    //  This file, from top to bottom:
    //    1. Connect / take a picture / close   (what the sequence calls: CaptureAsync -> ExchangeAsync -> TryParse)
    //    2. Reading the answer
    //    3. The TCP connection                 (send and receive bytes)
    //    4. VisionCapture                      (one answer)
    // ======================================================================

    /// <summary>The camera PC the 5 axis calibration takes its 36 pictures with.</summary>
    public sealed class FiveAxisVision : IDisposable
    {
        /// <summary>The plate has 7 x 7 dots (P1 .. P49).</summary>
        public const int PointCount = 49;

        /// <summary>The protocol has no end mark: an answer without a line end is complete when nothing more comes for this long.</summary>
        private const int QuietMs = 300;

        private readonly FiveAxisSettings _settings;

        private TcpClient _client;
        private NetworkStream _stream;

        public FiveAxisVision(FiveAxisSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }


        // ==================================================================
        //  1. Connect / take a picture / close
        // ==================================================================

        public async Task ConnectAsync(CancellationToken token)
        {
            if (IsConnected)
                return;

            token.ThrowIfCancellationRequested();
            if (!await OpenConnectionAsync().ConfigureAwait(false))
                throw new InvalidOperationException("Cannot connect to the vision system at " + _settings.VisionIp + ":" + _settings.VisionPort + ".");
        }

        /// <summary>
        /// Sends <paramref name="cmd"/> (the protocol's command; its first word is the header the answer starts with) for
        /// <paramref name="position"/> and returns the dots found, as pixels (U = PkX, V = PkY).
        /// Asks again up to VisionRetries times when the answer is late, not readable, NG or has the wrong number of dots.
        /// </summary>
        public async Task<VisionCapture> CaptureAsync(string cmd, int position, CancellationToken token)
        {
            string header = cmd.Contains(",") ? cmd.Substring(0, cmd.IndexOf(',')) : cmd;
            string last = string.Empty;
            for (int attempt = 0; attempt <= Math.Max(0, _settings.VisionRetries); attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    VisionCapture capture = await ExchangeAsync(cmd, header, position, token).ConfigureAwait(false);

                    if (!capture.Ok)
                        last = "the vision system answered NG";
                    else if (capture.Points.Length != PointCount)
                        last = "found " + capture.Points.Length + " points, expected " + PointCount;
                    else
                        return capture;
                }
                catch (TimeoutException ex)
                {
                    last = ex.Message;
                }
                catch (FormatException ex)
                {
                    last = ex.Message;
                }

                FiveAxisLog.Error("Vision", header + " position " + position + " attempt " + (attempt + 1) + ": " + last, string.Empty);
            }

            throw new InvalidOperationException("The vision system gave no usable answer for " + header + " position " + position + ": " + last + ".");
        }

        public void Dispose()
        {
            _stream?.Close();
            _client?.Close();
            _client = null;
        }

        /// <summary>
        /// Sends the command and reads the answer with <see cref="TryParse"/> until it can be read and is finished: it ends
        /// with a line end, or nothing more has come for QuietMs (the protocol gives no end mark, and a number cut short
        /// still parses, so a readable answer is not taken the moment it parses). Throws TimeoutException when nothing came
        /// and FormatException when what came cannot be read; an NG or short answer is returned for CaptureAsync to judge.
        /// </summary>
        private async Task<VisionCapture> ExchangeAsync(string cmd, string header, int position, CancellationToken token)
        {
            if (!Send(cmd + _settings.VisionTerminator))
                throw new InvalidOperationException("The vision connection at " + _settings.VisionIp + ":" + _settings.VisionPort + " is closed.");

            var reply = new StringBuilder();
            var clock = Stopwatch.StartNew();
            long lastData = 0;

            while (true)
            {
                token.ThrowIfCancellationRequested();

                string chunk = Receive(65536);
                if (!string.IsNullOrEmpty(chunk))
                {
                    reply.Append(chunk);
                    lastData = clock.ElapsedMilliseconds;
                }

                if (reply.Length > 0)
                {
                    VisionCapture capture;
                    string problem;
                    string text = reply.ToString();
                    bool readable;
                    if (_settings.VisionType == "Luster")
                    {
                        readable = LusterTryParse(text, position, out capture, out problem);
                    }
                    else
                    {
                        readable = TryParse(text, header, position, out capture, out problem);
                    }
                    char lastChar = text[text.Length - 1];
                    bool lineEnd = lastChar == '\n' || lastChar == '\r' || lastChar == '\0';
                    bool quiet = clock.ElapsedMilliseconds - lastData > QuietMs;
                    bool late = clock.ElapsedMilliseconds >= _settings.VisionTimeoutMs;

                    if (readable && (lineEnd || quiet || late))
                        return capture;
                    if (quiet || late)
                        throw new FormatException(problem);
                }
                else if (clock.ElapsedMilliseconds >= _settings.VisionTimeoutMs)
                {
                    throw new TimeoutException("no answer within " + _settings.VisionTimeoutMs + " ms");
                }

                await Task.Delay(10, token).ConfigureAwait(false);
            }
        }

        internal static bool LusterTryParse(string reply, int expectedIndex, out VisionCapture capture, out string problem)
        {
            capture = null;
            problem = string.Empty;

            string text = (reply ?? string.Empty).Trim('\0', ' ', '\r', '\n', '\t');
            int at = text.IndexOf("C5A,", StringComparison.Ordinal);
            if (at < 0)
            {
                problem = "the answer does not start with C5A (\"" + Shorten(text) + "\")";
                return false;
            }
            text = text.Substring(at).Trim();

            string[] head = text.Split(new[] { ',' }, 4);
            int result, index;
            if (head.Length < 3
                || !int.TryParse(head[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result)
                || !int.TryParse(head[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
            {
                problem = "the answer has no result and image number (\"" + Shorten(text) + "\")";
                return false;
            }

            if (index != expectedIndex)
            {
                problem = "the answer is for image " + index + ", not " + expectedIndex;
                return false;
            }

            var points = new List<double[]>();
            string rest = head.Length == 4 ? head[3] : string.Empty;
            foreach (string pair in rest.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] uv = pair.Split(',');
                double u, v;
                if (uv.Length != 2
                    || !double.TryParse(uv[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out u)
                    || !double.TryParse(uv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    // The last pair of a half-received answer; the caller keeps waiting or reports the count.
                    break;
                }
                points.Add(new[] { u, v });
            }

            // Every pair ends with ";" (the protocol sheet's "U49,V49;"). One that does not may be cut short, and a cut
            // number still parses, so it is not trusted: the count then comes out short and the capture is asked for again.
            if (points.Count > 0 && !rest.TrimEnd().EndsWith(";", StringComparison.Ordinal))
                points.RemoveAt(points.Count - 1);

            capture = new VisionCapture { Index = index, Ok = result == 1, Points = points.ToArray() };
            return true;
        }
        // ==================================================================
        //  2. Reading the answer
        // ==================================================================


        internal static bool TryParse(
            string reply,
            string header,
            int expectedPosition,
            out VisionCapture capture,
            out string problem)
        {
            capture = null;
            problem = string.Empty;

            string text = (reply ?? string.Empty)
                .Trim('\0', ' ', '\r', '\n', '\t');

            int at = text.IndexOf(
                header + ",",
                StringComparison.OrdinalIgnoreCase);

            if (at < 0)
            {
                problem = "Expected header not found.";
                return false;
            }

            string[] word = text.Substring(at).Split(
                Separators,
                StringSplitOptions.RemoveEmptyEntries);

            // Header + XPosition + YPosition + Result + Index
            if (word.Length < 5)
            {
                problem = "Incomplete Vision response.";
                return false;
            }

            double xPosition;
            double yPosition;

            if (!double.TryParse(
                word[1], NumberStyles.Float,
                CultureInfo.InvariantCulture, out xPosition) ||
                !double.TryParse(
                word[2], NumberStyles.Float,
                CultureInfo.InvariantCulture, out yPosition))
            {
                problem = "Invalid XPosition or YPosition.";
                return false;
            }

            bool ok;

            if (word[3].Equals("OK",
                StringComparison.OrdinalIgnoreCase))
            {
                ok = true;
            }
            else if (word[3].Equals("NG",
                StringComparison.OrdinalIgnoreCase))
            {
                ok = false;
            }
            else
            {
                problem = "Result must be OK or NG.";
                return false;
            }

            int position;

            if (!int.TryParse(
                word[4], NumberStyles.Integer,
                CultureInfo.InvariantCulture, out position))
            {
                problem = "Invalid position index.";
                return false;
            }

            if (position != expectedPosition)
            {
                problem = "Expected position " + expectedPosition +
                          " but received " + position;
                return false;
            }

            var points = new List<double[]>();

            // Point data starts at index 5.
            if (ok)
            {
                if ((word.Length - 5) % 2 != 0)
                {
                    problem = "Incomplete X/Y coordinate pair.";
                    return false;
                }

                for (int i = 5; i < word.Length; i += 2)
                {
                    double x;
                    double y;

                    if (!double.TryParse(
                            word[i],
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out x) ||
                        !double.TryParse(
                            word[i + 1],
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out y))
                    {
                        problem = "Invalid coordinate at point " +
                                  (points.Count + 1);
                        return false;
                    }

                    points.Add(new[] { x, y });
                }
            }

            capture = new VisionCapture
            {
                Index = position,
                XPosition = xPosition,
                YPosition = yPosition,
                Ok = ok,
                Points = points.ToArray()
            };

            return true;
        }


        /// <summary>The words of an answer are separated by commas (the protocol), and by anything else that can end one.</summary>
        private static readonly char[] Separators = { ',', ';', ' ', '\t', '\r', '\n', '\0' };

        private static string Shorten(string text)
        {
            return text.Length <= 60 ? text : text.Substring(0, 60) + "...";
        }


        // ==================================================================
        //  3. The TCP connection
        // ==================================================================

        /// <summary>True while the connection is open (a connection the other side closed counts as closed).</summary>
        private bool IsConnected
        {
            get
            {
                try
                {
                    if (_client == null || _client.Client == null)
                        return false;

                    if (!_client.Connected)
                        return false;

                    // Readable with no data waiting = the other side has closed it.
                    bool socketReadable = _client.Client.Poll(0, SelectMode.SelectRead);
                    bool noDataWaiting = _client.Client.Available == 0;
                    if (socketReadable && noDataWaiting)
                        return false;

                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private async Task<bool> OpenConnectionAsync()
        {
            try
            {
                _client = new TcpClient();
                await _client.ConnectAsync(_settings.VisionIp, _settings.VisionPort).ConfigureAwait(false);
                _stream = _client.GetStream();
                FiveAxisLog.Info("Vision", "Connected to " + _settings.VisionIp + ":" + _settings.VisionPort + ".");
                return true;
            }
            catch (Exception ex)
            {
                FiveAxisLog.Error("Vision", "Cannot connect to " + _settings.VisionIp + ":" + _settings.VisionPort + ".", ex.ToString());
                return false;
            }
        }

        /// <summary>Throws away anything left from an earlier answer, then sends the text. False when the connection is closed.</summary>
        private bool Send(string message)
        {
            try
            {
                ClearBufferData();
                if (!IsConnected || _stream == null)
                    return false;

                byte[] data = Encoding.ASCII.GetBytes(message);
                _stream.Write(data, 0, data.Length);
                return true;
            }
            catch (Exception ex)
            {
                FiveAxisLog.Error("Vision", "Sending \"" + message + "\" failed.", ex.ToString());
                throw;
            }
        }

        /// <summary>What has arrived so far, or null when nothing has.</summary>
        private string Receive(int bufferSize)
        {
            try
            {
                if (!IsConnected || _stream == null || !_stream.DataAvailable)
                    return null;

                byte[] buffer = new byte[bufferSize];
                int bytesRead = _stream.Read(buffer, 0, buffer.Length);

                if (bytesRead > 0)
                    return Encoding.UTF8.GetString(buffer, 0, bytesRead);
                else
                    return null;
            }
            catch (Exception ex)
            {
                FiveAxisLog.Error("Vision", "Receiving failed.", ex.ToString());
                throw;
            }
        }

        private void ClearBufferData()
        {
            if (_stream == null)
                return;

            byte[] buffer = new byte[600001];
            while (_stream.DataAvailable)
                _stream.Read(buffer, 0, buffer.Length);
        }
    }
}
