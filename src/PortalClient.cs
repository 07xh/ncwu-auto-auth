// NCWU 校园网自动认证
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CampusAuth
{
    class Adapter
    {
        public string Name, Desc, Ip, Mac, Gateway, Id;
        public bool Wireless;
        public int Index;
        public override string ToString() { return Name + "  " + Ip; }
    }

    class HttpResult
    {
        public int Code;
        public string Body = "";
        public string Headers = "";
        public string Error = "";
        public bool Ok;
    }

    class PortalState
    {
        public string State = "unknown";
        public string Marker = "";
        public string Uid = "";
        public string Detail = "";
        public int Code;
        public bool CaptiveRedirect;
    }

    static class Portal
    {
        public static readonly Encoding Gbk = Encoding.GetEncoding(936);

        const string SkipPattern =
            "FlClash|Mihomo|Meta Tunnel|Tailscale|Wintun|WireGuard|TAP-|vEthernet|Hyper-V|VMware|VirtualBox|Bluetooth|Wi-Fi Direct|Loopback|Npcap|ZeroTier";

        const string TunnelPattern =
            "FlClash|Mihomo|Meta Tunnel|Wintun|WireGuard|TAP-|Sing-Box|Clash";

        public static bool HasActiveTunnelAdapter()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (Regex.IsMatch(ni.Name + " " + ni.Description, TunnelPattern, RegexOptions.IgnoreCase))
                        return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public static HttpResult CheckDrcomStatus(HttpResult chkResult, string adapterIp)
        {
            var data = BrowserJson(chkResult);
            if (data == null) return null;
            string res = RecordValue(data, "result");
            string v46ip = RecordValue(data, "v46ip");
            string v4ip = RecordValue(data, "v4ip");
            string uid = RecordValue(data, "uid");
            if (res == "1")
            {
                string reportedIp = !String.IsNullOrEmpty(v46ip) ? v46ip : v4ip;
                if (!String.IsNullOrEmpty(adapterIp) && !String.IsNullOrEmpty(reportedIp) &&
                    !String.Equals(reportedIp, adapterIp, StringComparison.OrdinalIgnoreCase))
                    return null;
                return new HttpResult
                {
                    Ok = true,
                    Code = 200,
                    Body = "<!--Dr.COMWebLoginID_1.htm-->uid='" + uid + "'"
                };
            }
            if (res == "0")
            {
                return new HttpResult
                {
                    Ok = true,
                    Code = 200,
                    Body = "<!--Dr.COMWebLoginID_0.htm-->"
                };
            }
            return null;
        }

        public static string SsidFromNetsh(string output, string interfaceId)
        {
            Guid target;
            if (!Guid.TryParse(interfaceId,out target)) return "";
            bool matches = false;
            foreach(string line in (output ?? "").Split('\n'))
            {
                var guid = Regex.Match(line,@"^\s*GUID\s*:\s*([{}0-9A-Fa-f-]+)\s*$",RegexOptions.IgnoreCase);
                if(guid.Success)
                {
                    Guid found;
                    matches = Guid.TryParse(guid.Groups[1].Value,out found) && found == target;
                    continue;
                }
                if(matches)
                {
                    var ssid = Regex.Match(line,@"^\s*SSID\s*:\s*(.*?)\s*$",RegexOptions.IgnoreCase);
                    if(ssid.Success) return ssid.Groups[1].Value;
                }
            }
            return "";
        }

        public const string DefaultHost = "10.1.1.10";

        public static bool SupportsPortal(Cfg cfg)
        {
            return cfg.Get("portal.host",DefaultHost) == DefaultHost && cfg.GetInt("portal.port",80)==80;
        }

        internal const int MaxChildOutputChars = 65536;
        internal const int MaxHttpResponseBytes = 1024 * 1024;
        internal const int NetworkProbeDeadlineMs = 10000;
        internal const int CampusRedirectDeadlineMs = 5000;

        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct JobObjectBasicLimitInformation
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct JobObjectExtendedLimitInformation
        {
            public JobObjectBasicLimitInformation BasicLimitInformation;
            public IoCounters IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }

        sealed class ProcessJob : IDisposable
        {
            IntPtr handle;

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern IntPtr CreateJobObject(IntPtr attributes, string name);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool SetInformationJobObject(IntPtr job, int informationClass,
                ref JobObjectExtendedLimitInformation information, uint length);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
            [DllImport("kernel32.dll", SetLastError = true)]
            static extern bool CloseHandle(IntPtr handle);

            public static ProcessJob TryAttach(System.Diagnostics.Process process)
            {
                var job = new ProcessJob();
                try
                {
                    job.handle = CreateJobObject(IntPtr.Zero, null);
                    if (job.handle == IntPtr.Zero) return null;
                    var info = new JobObjectExtendedLimitInformation();
                    info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    if (!SetInformationJobObject(job.handle, 9, ref info,
                        (uint)Marshal.SizeOf(typeof(JobObjectExtendedLimitInformation))) ||
                        !AssignProcessToJobObject(job.handle, process.Handle))
                    {
                        job.Dispose();
                        return null;
                    }
                    return job;
                }
                catch (Exception)
                {
                    job.Dispose();
                    return null;
                }
            }

            public void Dispose()
            {
                IntPtr current = Interlocked.Exchange(ref handle, IntPtr.Zero);
                if (current == IntPtr.Zero) return;
                try { CloseHandle(current); } catch (Exception) { }
            }
        }

        internal sealed class ChildResult
        {
            public int Exit;
            public string StdOut;
            public string StdErr;
        }

        static Task<string> ReadChildStream(StreamReader reader, TaskCompletionSource<bool> outputLimit)
        {
            return Task.Factory.StartNew(delegate
            {
                var captured = new StringBuilder();
                var buffer = new char[4096];
                int count;
                while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    int remaining = MaxChildOutputChars - captured.Length;
                    int keep = Math.Min(count, Math.Max(0, remaining));
                    if (keep > 0) captured.Append(buffer, 0, keep);
                    if (keep < count) outputLimit.TrySetResult(true);
                }
                return captured.ToString();
            }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
        }

        static void KillChild(System.Diagnostics.Process process, ProcessJob job)
        {
            if (job != null) job.Dispose();
            try
            {
                if (!process.HasExited)
                {
                    string taskkill = Path.Combine(Environment.SystemDirectory, "taskkill.exe");
                    var info = new System.Diagnostics.ProcessStartInfo(taskkill,
                        "/PID " + process.Id.ToString(CultureInfo.InvariantCulture) + " /T /F");
                    info.UseShellExecute = false;
                    info.CreateNoWindow = true;
                    using (var killer = System.Diagnostics.Process.Start(info))
                        if (killer != null && !killer.WaitForExit(1500)) killer.Kill();
                }
            }
            catch (Exception) { }
            try { if (!process.HasExited) process.Kill(); } catch (Exception) { }
        }

        internal static ChildResult RunChild(string exe, string args, int timeoutMs,
                                             CancellationToken cancellationToken = default(CancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
                return new ChildResult { Exit = -4, StdOut = "", StdErr = "" };
            var info = new System.Diagnostics.ProcessStartInfo(exe, args);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using (var p = System.Diagnostics.Process.Start(info))
            {
                if (p == null) return new ChildResult { Exit = -3, StdOut = "", StdErr = "" };
                var outputLimit = new TaskCompletionSource<bool>();
                var cancelled = new TaskCompletionSource<bool>();
                var output = ReadChildStream(p.StandardOutput, outputLimit);
                var error = ReadChildStream(p.StandardError, outputLimit);
                var exited = Task.Factory.StartNew(delegate { p.WaitForExit(); }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                using (var job = ProcessJob.TryAttach(p))
                using (cancellationToken.Register(delegate
                {
                    cancelled.TrySetResult(true);
                    KillChild(p, job);
                }))
                {
                    int winner = Task.WaitAny(new Task[] { exited, outputLimit.Task, cancelled.Task }, Math.Max(1, timeoutMs));
                    bool wasCancelled = cancellationToken.IsCancellationRequested || cancelled.Task.IsCompleted;
                    bool timedOut = winner < 0 && !wasCancelled;
                    if (timedOut || outputLimit.Task.IsCompleted || wasCancelled) KillChild(p, job);

                    bool processExited = p.WaitForExit(2000);
                    if (!processExited)
                    {
                        KillChild(p, job);
                        processExited = p.WaitForExit(2000);
                    }

                    bool readersDone = false;
                    try { readersDone = Task.WaitAll(new Task[] { output, error }, 2000); }
                    catch (AggregateException) { readersDone = true; }
                    if (!readersDone)
                    {
                        try { p.StandardOutput.Close(); p.StandardError.Close(); } catch (Exception) { }
                        try { readersDone = Task.WaitAll(new Task[] { output, error }, 1000); }
                        catch (AggregateException) { readersDone = true; }
                    }

                    string stdout = output.Status == TaskStatus.RanToCompletion ? output.Result : "";
                    string stderr = error.Status == TaskStatus.RanToCompletion ? error.Result : "";
                    if (wasCancelled) return new ChildResult { Exit = -4, StdOut = stdout, StdErr = stderr };
                    if (outputLimit.Task.IsCompleted) return new ChildResult { Exit = -2, StdOut = stdout, StdErr = stderr };
                    if (timedOut || !processExited) return new ChildResult { Exit = -1, StdOut = stdout, StdErr = stderr };
                    if (!readersDone || output.IsFaulted || error.IsFaulted)
                        return new ChildResult { Exit = -3, StdOut = stdout, StdErr = stderr };
                    return new ChildResult { Exit = p.ExitCode, StdOut = stdout, StdErr = stderr };
                }
            }
        }

        static string LiveSsid(Adapter adapter, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!adapter.Wireless) return "";
            try
            {
                var r = RunChild(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "wlan show interfaces", 2500, cancellationToken);
                return r.Exit == 0 ? SsidFromNetsh(r.StdOut, adapter.Id) : "";
            }
            catch (Exception) { return ""; }
        }

        public static bool NetworkAllowsAutomaticAuthentication(bool wireless, string name, string wiredName, string ssid, string campusSsid)
        {
            return wireless ? !String.IsNullOrEmpty(campusSsid) && String.Equals(ssid,campusSsid,StringComparison.Ordinal)
                : !String.IsNullOrEmpty(wiredName) && String.Equals(name,wiredName,StringComparison.OrdinalIgnoreCase);
        }

        public static bool AllowedCampusAdapter(Cfg cfg, Adapter a, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (a == null) return false;
            cancellationToken.ThrowIfCancellationRequested();
            return NetworkAllowsAutomaticAuthentication(a.Wireless, a.Name, cfg.Get("interface", ""),
                LiveSsid(a, cancellationToken), cfg.Get("wireless.ssid", "Ncwu"));
        }

        public static bool CanShareHotspot(PortalState state)
        {
            return state != null && state.State == "online";
        }


        public static int PreferredIndex(List<Adapter> adapters, string preferred)
        {
            if (adapters.Count == 0) return -1;
            if (!String.IsNullOrEmpty(preferred))
                for (int i = 0; i < adapters.Count; i++)
                    if (String.Equals(adapters[i].Name, preferred, StringComparison.OrdinalIgnoreCase))
                        return i;
            return 0;
        }

        public static List<Adapter> GetAdapters()
        {
            var list = new List<Adapter>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (Regex.IsMatch(ni.Name + " " + ni.Description, SkipPattern, RegexOptions.IgnoreCase)) continue;

                IPInterfaceProperties props;
                int index;
                try { props = ni.GetIPProperties(); index = props.GetIPv4Properties().Index; } catch { continue; }

                string ip = null;
                foreach (var ua in props.UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !ua.Address.ToString().StartsWith("169.254.",StringComparison.Ordinal)) { ip = ua.Address.ToString(); break; }
                if (ip == null) continue;

                string gw = null;
                foreach (var g in props.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0")
                    { gw = g.Address.ToString(); break; }

                if(String.IsNullOrEmpty(gw)) continue;
                string mac = "";
                try
                {
                    var pa = ni.GetPhysicalAddress();
                    if (pa != null)
                    {
                        string h = pa.ToString();
                        if (h.Length == 12) mac = Regex.Replace(h, "..", "$0-").TrimEnd('-').ToLowerInvariant();
                    }
                }
                catch { }

                var a = new Adapter();
                a.Id = ni.Id; a.Wireless = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; a.Index = index; a.Name = ni.Name; a.Desc = ni.Description; a.Ip = ip; a.Mac = mac; a.Gateway = gw;
                list.Add(a);
            }
            list.Sort((left,right)=>left.Wireless.CompareTo(right.Wireless));
            return list;
        }

        static readonly object httpGate = new object();

        public static HttpResult Http(string url, string method, byte[] body, string localIp,
                                      int timeoutMs, bool follow, string referer,
                                      CancellationToken cancellationToken = default(CancellationToken))
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(Math.Max(1, timeoutMs));
                CancellationToken token = deadline.Token;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                bool entered = false;
                while (!entered)
                {
                    if (token.IsCancellationRequested)
                        return new HttpResult { Error = cancellationToken.IsCancellationRequested ? "Cancelled" : "Timeout", Ok = false };
                    int remaining = timeoutMs - (int)timer.ElapsedMilliseconds;
                    if (remaining <= 0)
                        return new HttpResult { Error = "Timeout", Ok = false };
                    entered = System.Threading.Monitor.TryEnter(httpGate, Math.Min(100, remaining));
                }

                try
                {
                    int remaining = Math.Max(1, timeoutMs - (int)timer.ElapsedMilliseconds);
                    var result = HttpLocked(url, method, body, localIp, remaining, follow, referer, token);
                    if (token.IsCancellationRequested && !cancellationToken.IsCancellationRequested && !result.Ok && result.Error == "Cancelled")
                        result.Error = "Timeout";
                    return result;
                }
                catch (OperationCanceledException)
                {
                    return new HttpResult { Error = cancellationToken.IsCancellationRequested ? "Cancelled" : "Timeout", Ok = false };
                }
                finally { System.Threading.Monitor.Exit(httpGate); }
            }
        }

        internal static string ReadBoundedBody(Stream input, int maxBytes)
        {
            if (input == null) return "";
            if (maxBytes < 0) throw new ArgumentOutOfRangeException("maxBytes");
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[8192];
                int total = 0;
                while (true)
                {
                    int remaining = maxBytes - total;
                    int requested = remaining >= chunk.Length ? chunk.Length : remaining + 1;
                    int count = input.Read(chunk, 0, requested);
                    if (count <= 0) break;
                    if (count > remaining) throw new InvalidDataException("ResponseTooLarge");
                    buffer.Write(chunk, 0, count);
                    total += count;
                }
                return Gbk.GetString(buffer.ToArray());
            }
        }

        static void ReadHttpResponse(HttpWebResponse response, HttpResult result)
        {
            result.Code = (int)response.StatusCode;
            result.Headers = response.Headers.ToString();
            if (response.ContentLength > MaxHttpResponseBytes)
                throw new InvalidDataException("ResponseTooLarge");
            using (Stream stream = response.GetResponseStream())
                result.Body = stream == null ? "" : ReadBoundedBody(stream, MaxHttpResponseBytes);
            result.Ok = true;
        }

        static string HttpError(Exception error)
        {
            return error is InvalidDataException ? "ResponseTooLarge" : error.GetType().Name;
        }

        static HttpResult HttpLocked(string url, string method, byte[] body, string localIp,
                                     int timeoutMs, bool follow, string referer,
                                     CancellationToken cancellationToken)
        {
            ServicePoint point = null;
            var result = new HttpResult();
            HttpWebRequest request = null;
            try
            {
                request = (HttpWebRequest)WebRequest.Create(url);
                using (cancellationToken.Register(delegate
                {
                    try { request.Abort(); } catch (Exception) { }
                }))
                {
                    request.Proxy = null;
                    request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    request.KeepAlive = false;
                    request.ConnectionGroupName = localIp ?? String.Empty;
                    point = request.ServicePoint;
                    point.BindIPEndPointDelegate = null;
                    request.Method = method;
                    request.Timeout = timeoutMs;
                    request.ReadWriteTimeout = timeoutMs;
                    request.AllowAutoRedirect = follow;
                    request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                    if (referer != null) request.Referer = referer;

                    if (localIp != null)
                    {
                        IPAddress bind;
                        if (IPAddress.TryParse(localIp, out bind))
                        {
                            request.ServicePoint.BindIPEndPointDelegate =
                                delegate(ServicePoint sp, IPEndPoint remote, int retry)
                                {
                                    return new IPEndPoint(bind, 0);
                                };
                        }
                    }

                    if (body != null)
                    {
                        request.ContentType = "application/x-www-form-urlencoded";
                        request.ContentLength = body.Length;
                        using (Stream stream = request.GetRequestStream())
                            stream.Write(body, 0, body.Length);
                    }

                    using (var response = (HttpWebResponse)request.GetResponse())
                        ReadHttpResponse(response, result);
                }
            }
            catch (WebException error)
            {
                var response = error.Response as HttpWebResponse;
                if (response != null)
                {
                    try
                    {
                        using (response) ReadHttpResponse(response, result);
                    }
                    catch (Exception readError)
                    {
                        result.Error = HttpError(readError);
                        result.Ok = false;
                    }
                }
                else
                {
                    result.Error = cancellationToken.IsCancellationRequested ? "Cancelled" : error.Status.ToString();
                    result.Ok = false;
                }
            }
            catch (Exception error)
            {
                result.Error = HttpError(error);
                result.Ok = false;
            }
            finally
            {
                if (point != null) point.BindIPEndPointDelegate = null;
            }
            return result;
        }

        static byte[] ReadBoundedStreamBytes(Stream input, int maxBytes, int expectedLength)
        {
            if (expectedLength > maxBytes) throw new InvalidDataException("ResponseTooLarge");
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[8192];
                int total = 0;
                while (true)
                {
                    int remaining = maxBytes - total;
                    int toRead = expectedLength >= 0 ? Math.Min(expectedLength - total, chunk.Length) : (remaining >= chunk.Length ? chunk.Length : remaining + 1);
                    if (toRead <= 0) break;
                    int count = input.Read(chunk, 0, toRead);
                    if (count <= 0) break;
                    if (total + count > maxBytes) throw new InvalidDataException("ResponseTooLarge");
                    buffer.Write(chunk, 0, count);
                    total += count;
                    if (expectedLength >= 0 && total >= expectedLength) break;
                }
                return buffer.ToArray();
            }
        }

        static byte[] DecodeChunkedBytes(byte[] raw, int maxBytes)
        {
            using (var output = new MemoryStream())
            {
                int pos = 0;
                while (pos < raw.Length)
                {
                    int lineEnd = -1;
                    for (int i = pos; i + 1 < raw.Length; i++)
                        if (raw[i] == '\r' && raw[i + 1] == '\n') { lineEnd = i; break; }
                    if (lineEnd < 0) throw new InvalidDataException("InvalidChunkedEncoding");
                    string sizeText = Encoding.ASCII.GetString(raw, pos, lineEnd - pos);
                    int semi = sizeText.IndexOf(';');
                    if (semi >= 0) sizeText = sizeText.Substring(0, semi);
                    int size;
                    if (!int.TryParse(sizeText.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size < 0)
                        throw new InvalidDataException("InvalidChunkedEncoding");
                    pos = lineEnd + 2;
                    if (size == 0) break;
                    if (output.Length + size > maxBytes) throw new InvalidDataException("ResponseTooLarge");
                    if (pos + size + 2 > raw.Length) throw new InvalidDataException("InvalidChunkedEncoding");
                    output.Write(raw, pos, size);
                    pos += size + 2;
                }
                return output.ToArray();
            }
        }

        internal static HttpResult HttpOnAdapter(string url, string method, byte[] body, Adapter adapter,
                                                 int timeoutMs, string referer,
                                                 CancellationToken cancellationToken = default(CancellationToken))
        {
            Uri uri;
            IPAddress remoteIp, localIp;
            if (adapter == null || !Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                uri.Scheme != Uri.UriSchemeHttp || !IPAddress.TryParse(uri.Host, out remoteIp) ||
                remoteIp.AddressFamily != AddressFamily.InterNetwork ||
                !IPAddress.TryParse(adapter.Ip ?? "", out localIp) ||
                localIp.AddressFamily != AddressFamily.InterNetwork)
            {
                return Http(url, method, body, adapter == null ? null : adapter.Ip, timeoutMs, false, referer, cancellationToken);
            }

            var result = new HttpResult();
            int effectiveTimeout = Math.Max(1, timeoutMs);
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(effectiveTimeout);
                CancellationToken token = deadline.Token;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    token.ThrowIfCancellationRequested();
                    using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                    using (token.Register(delegate { try { socket.Close(); } catch (Exception) { } }))
                    {
                        if (adapter.Index > 0)
                            socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)IpUnicastIf, IPAddress.HostToNetworkOrder(adapter.Index));
                        socket.Bind(new IPEndPoint(localIp, 0));
                        var pending = socket.BeginConnect(remoteIp, uri.Port, null, null);
                        using (var wait = pending.AsyncWaitHandle)
                        {
                            int connectBudget = Math.Max(1, effectiveTimeout - (int)clock.ElapsedMilliseconds);
                            int signalled = WaitHandle.WaitAny(new WaitHandle[] { wait, token.WaitHandle }, connectBudget);
                            if (signalled != 0)
                            {
                                result.Error = cancellationToken.IsCancellationRequested ? "Cancelled" : "Timeout";
                                return result;
                            }
                        }
                        token.ThrowIfCancellationRequested();
                        socket.EndConnect(pending);

                        using (var stream = new NetworkStream(socket))
                        {
                            int writeBudget = Math.Max(1, effectiveTimeout - (int)clock.ElapsedMilliseconds);
                            stream.WriteTimeout = writeBudget;
                            string hostHeader = uri.IsDefaultPort ? uri.Host : uri.Host + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
                            var req = new StringBuilder();
                            req.Append(method).Append(' ').Append(uri.PathAndQuery).Append(" HTTP/1.1\r\n");
                            req.Append("Host: ").Append(hostHeader).Append("\r\n");
                            req.Append("User-Agent: Mozilla/5.0 (Windows NT 10.0; Win64; x64)\r\n");
                            req.Append("Accept-Encoding: gzip, deflate\r\n");
                            req.Append("Connection: close\r\n");
                            if (!String.IsNullOrEmpty(referer)) req.Append("Referer: ").Append(referer).Append("\r\n");
                            if (body != null)
                            {
                                req.Append("Content-Type: application/x-www-form-urlencoded\r\n");
                                req.Append("Content-Length: ").Append(body.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                            }
                            req.Append("\r\n");
                            byte[] headerBytes = Encoding.ASCII.GetBytes(req.ToString());
                            stream.Write(headerBytes, 0, headerBytes.Length);
                            if (body != null && body.Length > 0) stream.Write(body, 0, body.Length);

                            using (var raw = new MemoryStream())
                            {
                                var buf = new byte[8192];
                                int headerEnd = -1;
                                while (true)
                                {
                                    token.ThrowIfCancellationRequested();
                                    int remainingMs = effectiveTimeout - (int)clock.ElapsedMilliseconds;
                                    if (remainingMs <= 0) { result.Error = "Timeout"; return result; }
                                    stream.ReadTimeout = Math.Min(1000, remainingMs);
                                    int read = stream.Read(buf, 0, buf.Length);
                                    if (read <= 0) break;
                                    if (raw.Length + read > MaxHttpResponseBytes + 65536)
                                        throw new InvalidDataException("ResponseTooLarge");
                                    raw.Write(buf, 0, read);
                                    if (headerEnd < 0)
                                    {
                                        byte[] data = raw.GetBuffer();
                                        int len = (int)raw.Length;
                                        for (int i = 0; i + 3 < len; i++)
                                        {
                                            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
                                            {
                                                headerEnd = i + 4;
                                                break;
                                            }
                                        }
                                        if (headerEnd < 0 && len > 32768)
                                            throw new InvalidDataException("ResponseTooLarge");
                                    }
                                }

                                if (headerEnd < 0) { result.Error = "InvalidHttpResponse"; return result; }
                                byte[] all = raw.ToArray();
                                string headerBlock = Encoding.ASCII.GetString(all, 0, headerEnd - 4);
                                int firstLineEnd = headerBlock.IndexOf("\r\n", StringComparison.Ordinal);
                                string statusLine = firstLineEnd >= 0 ? headerBlock.Substring(0, firstLineEnd) : headerBlock;
                                var statusMatch = Regex.Match(statusLine, @"^HTTP/1\.[01]\s+(\d{3})\b");
                                if (!statusMatch.Success) { result.Error = "InvalidHttpResponse"; return result; }
                                result.Code = int.Parse(statusMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                                result.Headers = firstLineEnd >= 0 ? headerBlock.Substring(firstLineEnd + 2) : "";

                                bool chunked = Regex.IsMatch(result.Headers, @"(?im)^Transfer-Encoding:\s*[^\r\n]*chunked");
                                var clMatch = Regex.Match(result.Headers, @"(?im)^Content-Length:\s*(\d+)");
                                int contentLength = -1;
                                if (clMatch.Success)
                                {
                                    long parsedLen;
                                    if (!long.TryParse(clMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out parsedLen) ||
                                        parsedLen > MaxHttpResponseBytes)
                                        throw new InvalidDataException("ResponseTooLarge");
                                    contentLength = (int)parsedLen;
                                }

                                int bodyLen = all.Length - headerEnd;
                                if (!chunked && bodyLen > MaxHttpResponseBytes) throw new InvalidDataException("ResponseTooLarge");
                                byte[] payload = new byte[bodyLen];
                                Buffer.BlockCopy(all, headerEnd, payload, 0, bodyLen);
                                if (chunked) payload = DecodeChunkedBytes(payload, MaxHttpResponseBytes);
                                else if (contentLength >= 0 && payload.Length > contentLength)
                                {
                                    byte[] trimmed = new byte[contentLength];
                                    Buffer.BlockCopy(payload, 0, trimmed, 0, contentLength);
                                    payload = trimmed;
                                }

                                var ceMatch = Regex.Match(result.Headers, @"(?im)^Content-Encoding:\s*([^\r\n]+)");
                                if (ceMatch.Success)
                                {
                                    string enc = ceMatch.Groups[1].Value.Trim().ToLowerInvariant();
                                    if (enc == "gzip")
                                    {
                                        using (var ms = new MemoryStream(payload))
                                        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
                                            payload = ReadBoundedStreamBytes(gz, MaxHttpResponseBytes, -1);
                                    }
                                    else if (enc == "deflate")
                                    {
                                        using (var ms = new MemoryStream(payload))
                                        using (var df = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
                                            payload = ReadBoundedStreamBytes(df, MaxHttpResponseBytes, -1);
                                    }
                                }

                                result.Body = Gbk.GetString(payload);
                                result.Ok = true;
                                return result;
                            }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    result.Error = cancellationToken.IsCancellationRequested ? "Cancelled" : "Timeout";
                    result.Ok = false;
                    return result;
                }
                catch (Exception error)
                {
                    if (token.IsCancellationRequested)
                        result.Error = cancellationToken.IsCancellationRequested ? "Cancelled" : "Timeout";
                    else
                        result.Error = HttpError(error);
                    result.Ok = false;
                    return result;
                }
            }
        }

        public static string Marker(string body)
        {
            if (body == null) return null;
            var m = Regex.Match(body, @"Dr\.COMWebLoginID_(\d)\.htm");
            return m.Success ? m.Groups[1].Value : null;
        }

        const int IpUnicastIf = 31;

        static bool ProbeHttps(Adapter a, string address, string host, CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (a.Index <= 0) return false;
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                using (cancellationToken.Register(delegate { try { socket.Close(); } catch (Exception) { } }))
                {
                    socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)IpUnicastIf, IPAddress.HostToNetworkOrder(a.Index));
                    socket.Bind(new IPEndPoint(IPAddress.Parse(a.Ip), 0));
                    var pending = socket.BeginConnect(IPAddress.Parse(address), 443, null, null);
                    using (var wait = pending.AsyncWaitHandle)
                    {
                        int signalled = WaitHandle.WaitAny(new WaitHandle[] { wait, cancellationToken.WaitHandle }, 2500);
                        if (signalled != 0) return false;
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    socket.EndConnect(pending);
                    using (var stream = new NetworkStream(socket))
                    {
                        stream.ReadTimeout = 2500;
                        stream.WriteTimeout = 2500;
                        using (var ssl = new System.Net.Security.SslStream(stream, false))
                        {
                            ssl.AuthenticateAsClient(host, null, System.Security.Authentication.SslProtocols.Tls12, false);
                            cancellationToken.ThrowIfCancellationRequested();
                            return ssl.IsAuthenticated;
                        }
                    }
                }
            }
            catch (Exception) { return false; }
        }

        public static bool CheckPublic(Adapter a, CancellationToken cancellationToken = default(CancellationToken))
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(5000);
                CancellationToken token = deadline.Token;
                var primary = Task.Factory.StartNew(() => ProbeHttps(a, "223.5.5.5", "dns.alidns.com", token), CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                var secondary = Task.Factory.StartNew(() => ProbeHttps(a, "1.12.12.12", "doh.pub", token), CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                Task<bool>[] probes = { primary, secondary };
                try
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        int first = Task.WaitAny(probes, 100);
                        if (first < 0) continue;
                        if (probes[first].Result)
                        {
                            deadline.Cancel();
                            try { Task.WaitAll(probes, 500); } catch (AggregateException) { }
                            return true;
                        }
                        int other = 1 - first;
                        if (probes[other].IsCompleted) return probes[other].Result;
                    }
                }
                catch (OperationCanceledException)
                {
                    deadline.Cancel();
                    try { Task.WaitAll(probes, 500); } catch (AggregateException) { }
                    throw;
                }
            }
        }

        public static bool PortalAuthenticated(PortalState state)
        {
            return state.Marker == "1" || state.Marker == "3";
        }

        public static PortalState ClassifyState(HttpResult r, bool publicOk)
        {
            var st = new PortalState();
            st.Code = r.Code;
            if (r.Ok && r.Code == 200)
            {
                st.Marker = Marker(r.Body) ?? "";
                var u = Regex.Match(r.Body, "uid='([^']*)'");
                st.Uid = u.Success ? u.Groups[1].Value : "";
                if (PortalAuthenticated(st))
                {
                    st.State = publicOk ? "online" : "limited";
                    st.Detail = publicOk ? "门户已认证，外网探测通过" : "门户已认证，外网探测未通过";
                    return st;
                }
                if (st.Marker == "0" || st.Marker == "2")
                {
                    st.State = "offline";
                    st.Detail = st.Marker == "0" ? "登录页：未认证" : "失败页：未认证";
                    return st;
                }
            }
            st.State = publicOk ? "internet_only" : "unknown";
            st.Detail = publicOk ? "外网探测通过，校园认证状态未确认"
                : (r.Ok ? "门户返回未知页面，外网探测未通过" : "门户不可达，外网探测未通过");
            return st;
        }

        public static bool IsCampusRedirect(string value, string portalHost, string wiredIp)
        {
            Uri endpoint;
            if (!Uri.TryCreate(value, UriKind.Absolute, out endpoint) ||
                endpoint.Scheme != Uri.UriSchemeHttp || endpoint.Port != 80 ||
                !String.Equals(endpoint.Host, portalHost, StringComparison.OrdinalIgnoreCase) ||
                endpoint.UserInfo.Length != 0 || endpoint.AbsolutePath != "/a79.htm") return false;
            int matches = 0;
            foreach (string part in endpoint.Query.TrimStart('?').Split('&'))
            {
                string[] fields = part.Split(new char[] { '=' }, 2);
                if (fields.Length == 2 && fields[0] == "userip")
                {
                    if (fields[1] != wiredIp) return false;
                    matches++;
                }
            }
            return matches == 1;
        }

        public static string CampusRedirect(string portalHost, Adapter a, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (a == null || a.Index <= 0) return null;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(CampusRedirectDeadlineMs);
                CancellationToken token = deadline.Token;
                try
                {
                    token.ThrowIfCancellationRequested();
                    using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                    using (token.Register(delegate { try { socket.Close(); } catch (Exception) { } }))
                    {
                        socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)IpUnicastIf, IPAddress.HostToNetworkOrder(a.Index));
                        socket.Bind(new IPEndPoint(IPAddress.Parse(a.Ip), 0));
                        var pending = socket.BeginConnect(IPAddress.Parse("1.1.1.1"), 80, null, null);
                        using (var wait = pending.AsyncWaitHandle)
                        {
                            int signalled = WaitHandle.WaitAny(new WaitHandle[] { wait, token.WaitHandle }, 2000);
                            if (signalled != 0) return null;
                        }
                        token.ThrowIfCancellationRequested();
                        socket.EndConnect(pending);
                        using (var stream = new NetworkStream(socket))
                        {
                            var clock = System.Diagnostics.Stopwatch.StartNew();
                            stream.WriteTimeout = 1000;
                            var request = Encoding.ASCII.GetBytes("GET / HTTP/1.0\r\nHost: 1.1.1.1\r\nConnection: close\r\n\r\n");
                            stream.Write(request, 0, request.Length);
                            var header = new StringBuilder();
                            for (int i = 0; i < 8192; i++)
                            {
                                token.ThrowIfCancellationRequested();
                                int remaining = CampusRedirectDeadlineMs - (int)clock.ElapsedMilliseconds;
                                if (remaining <= 0) return null;
                                stream.ReadTimeout = Math.Min(500, remaining);
                                int b = stream.ReadByte();
                                if (b < 0) break;
                                header.Append((char)b);
                                int n = header.Length;
                                if (n >= 4 && header[n - 4] == '\r' && header[n - 3] == '\n' &&
                                    header[n - 2] == '\r' && header[n - 1] == '\n') break;
                            }
                            token.ThrowIfCancellationRequested();
                            string h = header.ToString();
                            if (!Regex.IsMatch(h, @"^HTTP/1\.[01] 30[12378]\b")) return null;
                            var match = Regex.Match(h, @"(?im)^Location:[ \t]*([^\r\n]+)");
                            string location = match.Success ? match.Groups[1].Value.Trim() : "";
                            return IsCampusRedirect(location, portalHost, a.Ip) ? location : null;
                        }
                    }
                }
                catch (OperationCanceledException) { return null; }
                catch (Exception) { return null; }
            }
        }

        static string ProfileField(string page, string field)
        {
            var matches = Regex.Matches(page ?? "", @"\b" + Regex.Escape(field) + @"\s*=\s*(?:'([^']*)'|""([^""]*)""|([0-9]+))");
            if (matches.Count != 1) return null;
            var m = matches[0];
            for (int k = 1; k <= 3; k++) if (m.Groups[k].Success) return m.Groups[k].Value;
            return null;
        }

        public static Uri BrowserLoginEndpoint(string page, string host)
        {
            IPAddress gateway;
            if (!IPAddress.TryParse(host, out gateway) || gateway.ToString() != "10.1.1.10") return null;
            var target = ProfileField(page, "authloginIP");
            if (target == null || (target != "" && target != host)) return null;
            if (ProfileField(page, "authloginport") != "801" ||
                ProfileField(page, "authloginpath") != "/eportal/?c=ACSetting&a=Login" ||
                ProfileField(page, "authloginparam") != "url=drappall" ||
                ProfileField(page, "authuserfield") != "DDDDD" ||
                ProfileField(page, "authpassfield") != "upass" ||
                ProfileField(page, "authexenable") != "0" || ProfileField(page, "authtype") != "1") return null;
            return new Uri("http://" + host + ":801/eportal/?c=ACSetting&a=Login&url=drappall");
        }


        static string Attr(string tag, string attribute)
        {
            var m = Regex.Match(tag, @"(?i)\b" + Regex.Escape(attribute) + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))");
            for (int i=1;i<=3;i++) if (m.Groups[i].Success) return m.Groups[i].Value;
            return null;
        }

        public static bool AllowsAutomaticTemplate(string template, string carrier)
        {
            if (String.IsNullOrWhiteSpace(template) || template.Length > 262144) return false;
            if (Regex.IsMatch(template, @"(?is)<\s*(?:textarea|button)\b")) return false;

            int userCount = 0, passCount = 0, selectorCount = 0, carrierCount = 0;
            foreach (Match match in Regex.Matches(template, @"(?is)<input\b[^>]*>"))
            {
                string tag = match.Value;
                string name = (Attr(tag, "name") ?? "").ToLowerInvariant();
                string type = (Attr(tag, "type") ?? "").ToLowerInvariant();
                if (name == "ddddd" && type == "text") userCount++;
                else if (name == "upass" && type == "password") passCount++;
                else if (name == "captcha")
                {
                    bool hiddenType = type == "hidden";
                    bool hiddenStyle = Regex.IsMatch(Attr(tag, "style") ?? "",
                        @"(?i)(?:^|;)\s*display\s*:\s*none(?:\s*!important)?\s*(?:;|$)");
                    if (!hiddenType && !hiddenStyle) return false;
                }
                else return false;
            }

            foreach (Match match in Regex.Matches(template, @"(?is)<select\b[^>]*>"))
            {
                if (!String.Equals(Attr(match.Value, "name"), "ISP_select", StringComparison.OrdinalIgnoreCase))
                    return false;
                selectorCount++;
            }

            foreach (Match match in Regex.Matches(template, @"(?is)<select\b[^>]*>(.*?)</select>"))
            {
                string open = Regex.Match(match.Value, @"(?is)^<select\b[^>]*>").Value;
                if (!String.Equals(Attr(open, "name"), "ISP_select", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (Match option in Regex.Matches(match.Groups[1].Value, @"(?is)<option\b[^>]*>"))
                    if (String.Equals(Attr(option.Value, "value"), carrier, StringComparison.Ordinal)) carrierCount++;
            }

            return userCount == 1 && passCount == 1 && selectorCount == 1 && carrierCount == 1;
        }

        static string QueryValue(Uri u, string key)
        {
            string found = null;
            foreach (string part in u.Query.TrimStart('?').Split('&'))
            {
                string[] kv = part.Split(new char[]{'='},2);
                if (kv.Length == 2 && kv[0] == key)
                {
                    if (found != null) return null;
                    found = Uri.UnescapeDataString(kv[1]);
                }
            }
            return found;
        }

        static string EncodeQuery(params string[] parameters)
        {
            var list = new List<string>();
            for (int i=0;i+1<parameters.Length;i+=2)
                list.Add(Uri.EscapeDataString(parameters[i])+"="+Uri.EscapeDataString(parameters[i+1] ?? ""));
            return String.Join("&",list.ToArray());
        }

        public static Dictionary<string,object> BrowserJson(HttpResult r)
        {
            if (r == null || !r.Ok || r.Code != 200 || String.IsNullOrEmpty(r.Body) || r.Body.Length > 131072) return null;
            string body = r.Body.Trim();
            const string prefix = "campus_cb(";
            if (body.StartsWith(prefix, StringComparison.Ordinal))
            {
                if (!(body.EndsWith(")") || body.EndsWith(");"))) return null;
                body = body.Substring(prefix.Length, body.Length - prefix.Length - (body.EndsWith(");") ? 2 : 1)).Trim();
            }
            if (!body.StartsWith("{") || !body.EndsWith("}")) return null;

            string[] critical = { "data", "program_index", "page_index", "login_method", "en_md5", "password_cut", "result", "code" };
            foreach (string key in critical)
                if (Regex.Matches(body, "\"" + Regex.Escape(key) + "\"\\s*:").Count > 1) return null;

            try
            {
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 131072;
                serializer.RecursionLimit = 32;
                return serializer.Deserialize<Dictionary<string, object>>(body);
            }
            catch (Exception) { return null; }
        }

        static string RecordValue(Dictionary<string,object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key,out value) ? Convert.ToString(value,CultureInfo.InvariantCulture) : "";
        }

        public static string ModernLogin(Cfg cfg, Adapter a, out bool verified, bool submit,
            CancellationToken cancellationToken = default(CancellationToken), LoginProgress progress = null)
        {
            verified = false;
            progress = progress ?? new LoginProgress();
            const string host = DefaultHost;
            const string baseUrl = "http://10.1.1.10:801/eportal/";
            cancellationToken.ThrowIfCancellationRequested();
            if (!SupportsPortal(cfg) || !AllowedCampusAdapter(cfg, a, cancellationToken))
                return "未确认选中的校园网卡或校园 Wi-Fi，未提交";
            if (!cfg.GetBool("portal.allowInsecureHttp", false))
                return "学校旧版门户使用 HTTP，默认禁止明文提交密码；确认网络可信后，可在配置中明确启用风险选项。";
            string landing = CampusRedirect(host, a, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (landing == null) return progress.Transient();
            var page = HttpOnAdapter(landing, "GET", null, a, 4500, null, cancellationToken);
            if (!page.Ok || page.Code >= 500) return progress.Transient();
            if (page.Code != 200 || BrowserLoginEndpoint(page.Body, host) == null)
                return "未确认学校认证页版本，请用浏览器";
            var uri = new Uri(landing);
            string controller = QueryValue(uri, "wlanacip");
            string acName = QueryValue(uri, "wlanacname") ?? "";
            string mac = QueryValue(uri, "wlanusermac");
            IPAddress addr;
            if (String.IsNullOrEmpty(controller) || !IPAddress.TryParse(controller, out addr) ||
                controller != (a.Wireless ? cfg.Get("wireless.acIp", cfg.Get("portal.acIp", "")) : cfg.Get("portal.acIp", "")) ||
                !Regex.IsMatch(mac ?? "", @"^[0-9A-Fa-f:-]{12,17}$") ||
                !String.Equals(Regex.Replace(mac, "[:-]", ""), Regex.Replace(a.Mac, "[:-]", ""), StringComparison.OrdinalIgnoreCase))
                return "门户与本机网卡信息不一致，未提交";
            string account = cfg.Get("account", "");
            string carrier = cfg.Get("carrier", "");
            if (account.Contains("@"))
            {
                var split = account.LastIndexOf('@');
                carrier = account.Substring(split);
                account = account.Substring(0, split);
            }
            if (!Regex.IsMatch(account, @"^[A-Za-z0-9_.-]{1,80}$") || !Regex.IsMatch(carrier, @"^(?:|@[A-Za-z0-9_.-]{1,20})$"))
                return "账号或运营商配置无法验证，未提交";
            string configQuery = EncodeQuery("program_index", "", "wlan_vlan_id", "0", "wlan_user_ip",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(a.Ip)), "wlan_user_ipv6", "", "wlan_user_ssid", "",
                "wlan_user_areaid", "", "wlan_ac_ip", Convert.ToBase64String(Encoding.UTF8.GetBytes(controller)),
                "wlan_ap_mac", "", "gw_id", "", "callback", "campus_cb");
            var configReply = HttpOnAdapter(baseUrl + "portal/page/loadConfig?" + configQuery, "GET", null,
                a, 5000, landing, cancellationToken);
            if (!configReply.Ok || configReply.Code >= 500) return progress.Transient();
            var response = BrowserJson(configReply);
            object d;
            if (response == null || !response.TryGetValue("data", out d)) return "无法读取认证配置，请用浏览器";
            var data = d as Dictionary<string, object>;
            string program = RecordValue(data, "program_index"), index = RecordValue(data, "page_index");
            if (RecordValue(data, "login_method") != "1" || RecordValue(data, "en_md5") != "0" ||
                RecordValue(data, "password_cut") != "0" ||
                !Regex.IsMatch(program, @"^[A-Za-z0-9_-]{1,40}$") ||
                !Regex.IsMatch(index, @"^[A-Za-z0-9_-]{1,40}$"))
                return "认证方式需要浏览器确认，未提交";
            var template = HttpOnAdapter(baseUrl + "extern/" + program + "/" + index + "/pc.js", "GET", null,
                a, 5000, landing, cancellationToken);
            if (!template.Ok || template.Code >= 500) return progress.Transient();
            if (template.Code != 200 || !AllowsAutomaticTemplate(template.Body, carrier))
                return "认证页含额外验证或不支持的表单结构，请用浏览器";
            if (!submit) return "已验证网页配置和表单，未提交";
            cancellationToken.ThrowIfCancellationRequested();
            if (!AllowedCampusAdapter(cfg, a, cancellationToken) || CampusRedirect(host, a, cancellationToken) == null)
                return progress.Transient();
            cancellationToken.ThrowIfCancellationRequested();
            string password = DecryptPassword(cfg);
            if (String.IsNullOrEmpty(password)) return "未保存 DPAPI 加密密码，请重新输入并保存";
            // Preserve the current legacy GET contract until the portal's POST/HTTPS support is verified. HTTP does not protect this query.
            string qs = EncodeQuery("login_method", "1", "user_account", account + carrier, "user_password", password,
                "wlan_user_ip", a.Ip, "wlan_user_ipv6", "", "wlan_user_mac", mac, "wlan_ac_ip", controller,
                "wlan_ac_name", acName, "jsVersion", "4.2", "terminal_type", "1", "lang", "zh-cn",
                "callback", "campus_cb");
            cancellationToken.ThrowIfCancellationRequested();
            if (progress.Current != null && !progress.Current()) return progress.Transient();
            progress.Submitted = true;
            var reply = BrowserJson(HttpOnAdapter(baseUrl + "portal/login?" + qs, "GET", null, a, 10000,
                landing, cancellationToken));
            string accepted = RecordValue(reply, "result");
            if (accepted != "1" && accepted != "ok")
            {
                string code = RecordValue(reply, "code");
                return Regex.IsMatch(code, @"^[0-9]{1,5}$")
                    ? "门户未确认登录（代码 " + code + "），请用浏览器"
                    : "门户未确认登录，请用浏览器";
            }
            if (cancellationToken.WaitHandle.WaitOne(1200)) cancellationToken.ThrowIfCancellationRequested();
            progress.VerifiedState = GetState(cfg, a, cancellationToken);
            verified = CanShareHotspot(progress.VerifiedState);
            return verified ? "新版登录成功，校园网外网已验证" : "门户返回成功，但尚未确认校园认证及外网状态";
        }

        public static bool CanAutoAttempt(PortalState st, bool alreadyAttempted)
        {
            return st != null && !alreadyAttempted && st.State == "offline" && st.CaptiveRedirect;
        }

        static T SafeProbe<T>(Func<CancellationToken, T> probe, CancellationToken token, T fallback)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                return probe(token);
            }
            catch (Exception) { return fallback; }
        }

        public static PortalState CollectNetworkState(
            Func<CancellationToken, string> findRedirect,
            Func<CancellationToken, HttpResult> readPortal,
            Func<CancellationToken, bool> readInternet,
            int deadlineMs = NetworkProbeDeadlineMs,
            CancellationToken externalToken = default(CancellationToken),
            Func<bool> detectTunnel = null)
        {
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(externalToken))
            {
                CancellationToken token = cancellation.Token;
                var redirect = Task.Factory.StartNew(() => SafeProbe(findRedirect, token, (string)null),
                    CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                var portal = Task.Factory.StartNew(() => SafeProbe(readPortal, token,
                    new HttpResult { Ok = false, Error = "ProbeFailed" }),
                    CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                var internet = Task.Factory.StartNew(() => SafeProbe(readInternet, token, false),
                    CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
                Task[] probes = { redirect, portal, internet };
                var clock = System.Diagnostics.Stopwatch.StartNew();

                while (!Task.WaitAll(probes, 100))
                {
                    if (externalToken.IsCancellationRequested)
                    {
                        cancellation.Cancel();
                        try { Task.WaitAll(probes, 1500); } catch (AggregateException) { }
                        throw new OperationCanceledException(externalToken);
                    }
                    if (clock.ElapsedMilliseconds >= Math.Max(1, deadlineMs))
                    {
                        cancellation.Cancel();
                        try { Task.WaitAll(probes, 1500); } catch (AggregateException) { }
                        return new PortalState
                        {
                            State = "unknown",
                            Detail = "网络探测超时，已取消未完成请求；未尝试登录"
                        };
                    }
                }
                externalToken.ThrowIfCancellationRequested();

                if (redirect.Result != null)
                    return new PortalState
                    {
                        State = "offline",
                        Marker = "0",
                        CaptiveRedirect = true,
                        Detail = "公网请求被送回校园网认证页，尚未放行"
                    };

                var result = ClassifyState(portal.Result, internet.Result);
                if (internet.Result && result.State == "offline")
                    return new PortalState { State = "internet_only", Detail = "这块网卡外网可用，但门户认证与探测结果不一致" };
                if (internet.Result && !portal.Result.Ok && result.State == "internet_only")
                {
                    bool tunActive = detectTunnel != null ? detectTunnel() : HasActiveTunnelAdapter();
                    if (tunActive)
                        result.Detail = "检测到 TUN 代理可能接管外网探测，当前物理网卡到校园门户未通";
                }
                if (!internet.Result && !portal.Result.Ok)
                    result.Detail = "当前网卡到校园门户和外网均未通过；未尝试登录";
                return result;
            }
        }

        static HttpResult ReadPortalWithFallback(string host, Adapter a, CancellationToken token)
        {
            var home = HttpOnAdapter("http://" + host + "/", "GET", null, a, 3500, null, token);
            if (home.Ok && home.Code == 200 && Marker(home.Body) != null)
                return home;
            if (!home.Ok) return home;
            var chk = HttpOnAdapter("http://" + host + "/drcom/chkstatus?callback=campus_cb", "GET", null, a, 2500, null, token);
            var normalized = CheckDrcomStatus(chk, a == null ? null : a.Ip);
            return normalized ?? home;
        }

        public static PortalState GetState(Cfg cfg, Adapter a, CancellationToken cancellationToken = default(CancellationToken))
        {
            const string host = DefaultHost;
            if (!SupportsPortal(cfg))
                return new PortalState { Detail = "不是本工具支持的 NCWU 校园网门户，未发出探测" };
            return CollectNetworkState(
                token => CampusRedirect(host, a, token),
                token => ReadPortalWithFallback(host, a, token),
                token => CheckPublic(a, token),
                NetworkProbeDeadlineMs,
                cancellationToken);
        }

        // 密码：GUI 写 passwordEncC(Base64)，命令行写 passwordEnc(十六进制)，两种都认
        public static string DecryptPassword(Cfg cfg)
        {
            string c = cfg.Get("passwordEncC", "");
            if (c.Length > 0)
            {
                try
                {
                    byte[] raw = Convert.FromBase64String(c);
                    byte[] plain = ProtectedData.Unprotect(raw, null, DataProtectionScope.CurrentUser);
                    return Encoding.Unicode.GetString(plain);
                }
                catch { return ""; }
            }

            string ps = cfg.Get("passwordEnc", "");
            if (ps.Length > 0)
            {
                try
                {
                    byte[] bytes = HexToBytes(ps);
                    byte[] plain;
                    try
                    {
                        // PowerShell 的十六进制整块就是合法 DPAPI blob，直接解；剥前缀反而报 data is invalid
                        plain = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
                    }
                    catch
                    {
                        if (bytes.Length <= 20) throw;
                        byte[] t = new byte[bytes.Length - 20];
                        Array.Copy(bytes, 20, t, 0, t.Length);
                        plain = ProtectedData.Unprotect(t, null, DataProtectionScope.CurrentUser);
                    }
                    return Encoding.Unicode.GetString(plain);
                }
                catch { return ""; }
            }
            return "";
        }

        public static bool HasLegacyPlaintextPassword(Cfg cfg)
        {
            object value = cfg.GetRaw("password");
            return value is string && !String.IsNullOrEmpty((string)value);
        }

        public static bool EncryptPassword(Cfg cfg, string pwd)
        {
            try
            {
                byte[] b = ProtectedData.Protect(Encoding.Unicode.GetBytes(pwd), null, DataProtectionScope.CurrentUser);
                cfg.Set("passwordEncC", Convert.ToBase64String(b));
                cfg.Set("passwordEnc", "");
                cfg.Set("password", "");
                return true;
            }
            catch { return false; }
        }

        static byte[] HexToBytes(string hex)
        {
            if (String.IsNullOrEmpty(hex) || hex.Length % 2 != 0 || !Regex.IsMatch(hex, @"^[0-9a-fA-F]+$"))
                throw new FormatException("Invalid DPAPI hex blob");
            int n = hex.Length / 2;
            byte[] b = new byte[n];
            for (int i = 0; i < n; i++) b[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber);
            return b;
        }
    }

    // ---------------------------------------------------------------- 界面
}
