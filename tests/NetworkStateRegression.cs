using System;
using System.Threading;
using System.Threading.Tasks;

namespace CampusAuth
{
    class NetworkStateRegression
    {
        static int Main()
        {
            try
            {
                Func<string,bool> valid = raw => Portal.ValidProbeResponse(
                    new System.IO.MemoryStream(System.Text.Encoding.ASCII.GetBytes(raw)));
                if (!valid("HTTP/1.1 200 OK\r\ncontent-type: application/dns-message\r\n\r\n") ||
                    valid("HTTP/1.1 302 Found\r\nContent-Type: application/dns-message\r\n\r\n") ||
                    valid("HTTP/1.1 200 OK\r\nContent-Type: text/html\r\n\r\n") ||
                    valid("HTTP/1.1 200 OK\r\nContent-Type: application/dns-message\r\n"))
                    throw new Exception("invalid HTTPS probe classification");
                string[] sequence = { "offline", "online", "limited", "online", "online" };
                int reads = 0;
                var stable = Portal.VerifyRelease(() => new PortalState { State = sequence[reads++] },
                    ms => {}, CancellationToken.None);
                if (reads != 5 || !Portal.CanShareHotspot(stable)) throw new Exception("unstable release");
                reads = 0;
                var limited = Portal.VerifyRelease(() => { reads++; return new PortalState { State = "limited" }; },
                    ms => {}, CancellationToken.None);
                if (reads != 5 || Portal.CanShareHotspot(limited)) throw new Exception("unbounded verification");
                using (var stop = new CancellationTokenSource())
                {
                    try
                    {
                        Portal.VerifyRelease(() => limited, ms => stop.Cancel(), stop.Token);
                        throw new Exception("ignored cancellation");
                    }
                    catch (OperationCanceledException) { }
                }
                var start = new ManualResetEvent(false);
                var state = Portal.CollectNetworkState(
                    token => { if (!start.WaitOne(1000)) throw new Exception("redirect probe was not parallel"); return null; },
                    token => { if (!start.WaitOne(1000)) throw new Exception("portal probe was not parallel"); return new HttpResult { Ok = true, Code = 200, Body = "Dr.COMWebLoginID_0.htm" }; },
                    token => { start.Set(); return true; });
                if (state.State != "internet_only") throw new Exception("confirmed Internet must not be called offline without an actual captive redirect");

                var captured = Portal.CollectNetworkState(
                    token => "http://10.1.1.10/a79.htm",
                    token => new HttpResult { Ok = true, Body = "Dr.COMWebLoginID_1.htm" },
                    token => true);
                if (captured.State != "offline" || !Portal.CanAutoAttempt(captured, false))
                    throw new Exception("verified redirect must win over other probes");

                var blocked = Portal.CollectNetworkState(
                    token => null,
                    token => new HttpResult { Ok = false },
                    token => false);
                if (blocked.State != "unknown" || Portal.CanAutoAttempt(blocked, false))
                    throw new Exception("unreachable portal must not submit password");

                var badHttp = Portal.ClassifyState(new HttpResult { Ok = true, Code = 403, Body = "Dr.COMWebLoginID_1.htm" }, true);
                if (badHttp.State != "internet_only") throw new Exception("non-200 portal response must not confirm authentication");

                using (var external = new CancellationTokenSource())
                {
                    var cancelTask = Task.Factory.StartNew(() => Portal.CollectNetworkState(
                        token => { token.WaitHandle.WaitOne(); return null; },
                        token => { token.WaitHandle.WaitOne(); return new HttpResult { Ok = false }; },
                        token => { token.WaitHandle.WaitOne(); return false; }, 5000, external.Token));
                    external.CancelAfter(100);
                    bool cancelled = false;
                    try { cancelTask.Wait(3000); }
                    catch (AggregateException error) { cancelled = error.InnerException is OperationCanceledException; }
                    if (!cancelled) throw new Exception("external cancellation did not stop network probes");
                }

                var timed = Portal.CollectNetworkState(
                    token => { token.WaitHandle.WaitOne(); return null; },
                    token => { token.WaitHandle.WaitOne(); return new HttpResult { Ok = false }; },
                    token => { token.WaitHandle.WaitOne(); return false; },
                    100);
                if (timed.State != "unknown" || !timed.Detail.Contains("超时") || Portal.CanAutoAttempt(timed, false))
                    throw new Exception("deadline must cancel unfinished probes and fail closed");

                Console.WriteLine("PASS concurrent probes, captive precedence, fail-closed and deadline cancellation");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}