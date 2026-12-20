using System;
using System.Collections.Generic;

namespace CampusAuth
{
    class RecoveryRegression
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
        }

        [STAThread]
        static int Main()
        {
            Check(!RecoveryPolicy.Finished(false,null), "no network keeps schedule open");
            Check(RecoveryPolicy.Finished(true,null), "online completes schedule");
            var p = new LoginProgress();
            Check(RecoveryPolicy.Finished(false,p), "manual stop completes schedule");
            Check(!p.CanCheck(0), "manual intervention");
            p.Transient();
            Check(!RecoveryPolicy.Finished(false,p), "temporary outage remains pending");
            long now = 0;
            foreach (int delay in new[] {5,15,45,300,300})
            {
                Check(p.Backoff(now) == delay, "delay");
                Check(p.Remaining(now + 1) == (delay <= 45 ? delay : 0), "early network signal");
                now += delay * 1000;
                Check(p.Remaining(now)==0, "no extra timer at deadline");
                Check(!p.CanCheck(now-1) && p.CanCheck(now), "deadline");
            }
            p.Submitted = true;
            Check(RecoveryPolicy.Finished(false,p), "submitted schedule cannot replay");
            p.Transient();
            Check(!p.CanCheck(long.MaxValue) && p.Backoff(now)==0, "ambiguous submission");
            var t = new DateTime(2026,12,20,0,2,30);
            var times = new List<string> { "23:59", "00:01" };
            string key = RecoveryPolicy.Due(t,t.AddMinutes(-5),times,"");
            Check(key=="2026-12-20 00:01", "latest missed slot");
            Check(RecoveryPolicy.Due(t,t.AddMinutes(-5),times,key)==null, "restart");
            Check(RecoveryPolicy.Due(t,t,times,"")==null, "no retroactive enable");
            Check(RecoveryPolicy.Due(t.AddMinutes(5),t.AddMinutes(-5),times,"")==null,"expired");
            times.Remove("00:01");
            Check(RecoveryPolicy.Due(t,t.AddMinutes(-5),times,"")=="2026-12-19 23:59","midnight");
            var a = new Adapter { Id="a", Index=2, Ip="192.0.2.1" };
            var b = new Adapter { Id="a", Index=2, Ip="192.0.2.1" };
            Check(RecoveryPolicy.Same(a,b), "unchanged");
            b.Ip="192.0.2.2";
            Check(!RecoveryPolicy.Same(a,b), "DHCP");
            b.Ip=a.Ip; b.Id="b";
            Check(!RecoveryPolicy.Same(a,b), "adapter replaced");
            var cards = new List<Adapter> { new Adapter { Name="other" }, new Adapter { Name="wifi", Wireless=true } };
            Check(RecoveryPolicy.Select(cards,"missing",false)==1, "wireless fallback");
            Check(RecoveryPolicy.Select(cards,"other",false)==0, "saved wired");
            Check(RecoveryPolicy.Select(cards,"wifi",true)==1, "explicit selection");
            Check(RecoveryPolicy.Select(new List<Adapter>(),"missing",false)==-1, "boot without network");
            using (var form = new MainForm(true))
                Check(!form.Visible, "tray startup");
            Console.WriteLine("PASS recovery policy and tray construction");
            return 0;
        }
    }
}
