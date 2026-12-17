using System;
using System.Threading;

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