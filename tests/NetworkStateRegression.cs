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

                var tunHijack = Portal.CollectNetworkState(
                    token => null,
                    token => new HttpResult { Ok = false, Error = "Timeout" },
                    token => true,
                    5000,
                    CancellationToken.None,
                    () => true);
                if (tunHijack.State != "internet_only" || !tunHijack.Detail.Contains("TUN") || Portal.CanShareHotspot(tunHijack))
                    throw new Exception("active TUN interference must report diagnostic hint and remain fail-closed");

                var chkOk = Portal.CheckDrcomStatus(new HttpResult
                {
                    Ok = true,
                    Code = 200,
                    Body = "campus_cb({\"result\":1,\"uid\":\"202400001\",\"v46ip\":\"10.246.4.110\"})"
                }, "10.246.4.110");
                if (chkOk == null || Portal.ClassifyState(chkOk, true).State != "online")
                    throw new Exception("matching drcom/chkstatus result=1 should confirm online state");

                var chkWrongIp = Portal.CheckDrcomStatus(new HttpResult
                {
                    Ok = true,
                    Code = 200,
                    Body = "campus_cb({\"result\":1,\"uid\":\"202400001\",\"v46ip\":\"10.246.9.99\"})"
                }, "10.246.4.110");
                if (chkWrongIp != null)
                    throw new Exception("drcom/chkstatus with mismatched v46ip must fail closed");

                var chkOff = Portal.CheckDrcomStatus(new HttpResult
                {
                    Ok = true,
                    Code = 200,
                    Body = "campus_cb({\"result\":0})"
                }, "10.246.4.110");
                if (chkOff == null || Portal.ClassifyState(chkOff, false).State != "offline")
                    throw new Exception("drcom/chkstatus result=0 should classify offline");

                Console.WriteLine("PASS concurrent probes, captive precedence, drcom/chkstatus, TUN hint, fail-closed and deadline cancellation");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
    }
}