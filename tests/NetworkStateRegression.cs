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
                if (!Portal.ValidPublicResponse("HTTP/1.1 200 OK\r") ||
                    Portal.ValidPublicResponse("HTTP/1.1 302 Found") || Portal.ValidPublicResponse("HTTP/1.1 503 Error"))
                    throw new Exception("unexpected HTTPS status handling");
                var ok = new PortalState { State = "online" };
                var limited = new PortalState { State = "limited" };
                var captive = new PortalState { State = "offline", CaptiveRedirect = true };
                var sequence = new[] { limited, ok, limited, ok, ok };
                int count = 0;
                var card = new Adapter { Id = "a", Ip = "10.0.0.2" };
                var attempt = new LoginProgress { Submitted = true, SubmittedOn = card };
                if (Portal.VerifyRelease(() => sequence[count++], ms => {}, attempt) != ok || count != 5)
                    throw new Exception("unstable release must wait for consecutive successes");
                Portal.VerifyRelease(() => limited, ms => {}, attempt);
                if (attempt.ReleaseRetry) throw new Exception("limited must not resubmit");
                Portal.VerifyRelease(() => captive, ms => {}, attempt);
                if (attempt.Backoff(100) != 30 || attempt.CanRetryRelease(30099, card) ||
                    !attempt.CanRetryRelease(30100, card) || attempt.CanRetryRelease(30100, new Adapter { Id = "b" }))
                    throw new Exception("release retry must respect delay and adapter");
                attempt.SecondAttempt = true;
                Portal.VerifyRelease(() => captive, ms => {}, attempt);
                if (attempt.ReleaseRetry) throw new Exception("only one retry allowed");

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