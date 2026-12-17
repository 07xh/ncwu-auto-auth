using System;
using System.IO;

namespace CampusAuth
{
    class FollowupRegression
    {
        static int Main()
        {
            string script = Path.Combine(Path.GetTempPath(), "ncwu-test-" + Guid.NewGuid().ToString("N") + ".ps1");
            try
            {
                var cfg = new Cfg();
                if (!Portal.SupportsPortal(cfg)) throw new Exception("empty config must use official portal");
                cfg.Set("auto.manualHold", true);
                if (!MainForm.HoldAutomaticAuthentication(cfg, false) || MainForm.HoldAutomaticAuthentication(cfg, true))
                    throw new Exception("manual login blocked");

                cfg.Set("interface", "Wired");
                var wifi = new Adapter { Name = "WLAN", Wireless = true };
                if (!MainForm.ApplyCredentialSettings(cfg, "", "", "example", "@cmcc", "", wifi, (draft, pwd) => true) ||
                    cfg.Get("interface", "") != "Wired")
                    throw new Exception("wireless save overwrote wired preference");
                if (MainForm.ApplyCredentialSettings(cfg, "", "", "changed", "@cmcc", "secret", wifi, (draft, pwd) => false) ||
                    cfg.Get("account", "") != "example")
                    throw new Exception("encryption failure let configuration change");

                File.WriteAllText(script, "[Console]::Error.Write(('w'*262144)); [Console]::Write('STATE=On RESULT=READ_ONLY')");
                string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                var result = Portal.RunChild(powershell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + "\"", 5000);
                if (result.Exit != -2 || result.StdErr.Length > Portal.MaxChildOutputChars || result.StdOut.Length > Portal.MaxChildOutputChars)
                    throw new Exception("child output limit was not enforced");

                Console.WriteLine("PASS official default, manual hold, wired preference, DPAPI failure and bounded process output");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
            finally { if (File.Exists(script)) File.Delete(script); }
        }
    }
}