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
    //  Protocol: Five-Axis Calibration.xlsx, sheet Protocol (CCD1, Ethernet, server, port 8000).
    //    The HMI sends        C5A,index                               (index = image 1 to 34)
    //    The vision answers   C5A,1/0,index,U1,V1;U2,V2;...;U49,V49;  (1 = positioning OK, 0 = NG)
    //
    //  This file, from top to bottom:
    //    1. Connect / take a picture / close   (what the sequence calls)
    //    2. Reading the answer
    //    3. The TCP connection                 (send and receive bytes)
    //    4. VisionCapture                      (one answer)
    // ======================================================================

    /// <summary>The camera PC the 5 axis calibration takes its 34 pictures with.</summary>
    public sealed class FiveAxisVision : IDisposable
    {
        /// <summary>The plate has 7 x 7 dots (P1 .. P49).</summary>
        public const int PointCount = 49;

        /// <summary>An NG answer has no points to count: it is complete when nothing more comes for this long.</summary>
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

        /// <summary>Asks for image <paramref name="index"/> (1 to 34) and returns the dots found. Asks again up to VisionRetries times.</summary>
        public async Task<VisionCapture> CaptureAsync(int index, CancellationToken token)
        {
            string last = string.Empty;
            for (int attempt = 0; attempt <= Math.Max(0, _settings.VisionRetries); attempt++)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    string reply = await ExchangeAsync(index, token).ConfigureAwait(false);

                    VisionCapture capture;
                    string problem;
                    if (!TryParse(reply, index, out capture, out problem))
                        last = problem;
                    else if (!capture.Ok)
                        last = "positioning NG (result 0)";
                    else if (capture.Points.Length != PointCount)
                        last = "found " + capture.Points.Length + " points, expected " + PointCount;
                    else
                        return capture;
                }
                catch (TimeoutException ex)
                {
                    last = ex.Message;
                }

                FiveAxisLog.Error("Vision", "Image " + index + " attempt " + (attempt + 1) + ": " + last, string.Empty);
            }

            throw new InvalidOperationException("The vision system gave no usable answer for image " + index + ": " + last + ".");
        }

        public void Dispose()
        {
            _stream?.Close();
            _client?.Close();
            _client = null;
        }

        /// <summary>Sends "C5A,index" and collects the answer until it is complete, has gone quiet, or the time is up.</summary>
        private async Task<string> ExchangeAsync(int index, CancellationToken token)
        {
            if (!Send("C5A," + index.ToString(CultureInfo.InvariantCulture) + (_settings.VisionTerminator ?? string.Empty)))
                throw new InvalidOperationException("The vision connection at " + _settings.VisionIp + ":" + _settings.VisionPort + " is closed.");

            var reply = new StringBuilder();
            var clock = Stopwatch.StartNew();
            long lastData = 0;

            while (clock.ElapsedMilliseconds < _settings.VisionTimeoutMs)
            {
                token.ThrowIfCancellationRequested();

                string chunk = Receive(65536);
                if (!string.IsNullOrEmpty(chunk))
                {
                    reply.Append(chunk);
                    lastData = clock.ElapsedMilliseconds;
                    if (IsComplete(reply.ToString(), index))
                        return reply.ToString();
                }
                else if (reply.Length > 0 && clock.ElapsedMilliseconds - lastData > QuietMs)
                {
                    // An NG answer has no points to count: it is complete when nothing more comes.
                    return reply.ToString();
                }

                await Task.Delay(10, token).ConfigureAwait(false);
            }

            if (reply.Length > 0)
                return reply.ToString();

            throw new TimeoutException("no answer within " + _settings.VisionTimeoutMs + " ms");
        }


        // ==================================================================
        //  2. Reading the answer
        // ==================================================================

        /// <summary>A positioning-OK answer is complete with its 49th point.</summary>
        private static bool IsComplete(string reply,int index)
        {
            VisionCapture capture;
            string problem;
            return TryParse(reply, index, out capture, out problem)
                && capture.Ok && capture.Points.Length >= PointCount;
        }

        /// <summary>Reads "C5A,result,index,u,v;u,v;...". <paramref name="problem"/> says what is wrong when it returns false.</summary>
        internal static bool TryParse(string reply, int expectedIndex, out VisionCapture capture, out string problem)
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

        private string SendAndReceive(string message, int timeoutMs = 4000, int pollIntervalMs = 100)
        {
            try
            {
                ClearBufferData();

                if (!Send(message))
                {
                    return "Failed to send command";
                }

                Stopwatch stopwatch = Stopwatch.StartNew();

                while (stopwatch.ElapsedMilliseconds < timeoutMs)
                {
                    string response = Receive(600001);

                    if (!string.IsNullOrWhiteSpace(response) &&
                        response != "No Data Recieved")
                    {
                        return response;
                    }

                    Thread.Sleep(pollIntervalMs);
                }

                return "Timeout";
            }
            catch (Exception ex)
            {
                FiveAxisLog.Error("Vision", "SendAndReceive failed.", ex.ToString());
                throw;
            }
        }
    }
}
