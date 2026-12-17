using System;
using System.IO;

namespace CampusAuth
{
    class PipeRegression
    {
        static int Main()
        {
            string file = Path.Combine(Path.GetTempPath(), "ncwu-pipe-" + Guid.NewGuid().ToString("N") + ".ps1");
            string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            try
            {
                File.WriteAllText(file, "[Console]::Error.Write('diagnostic'); [Console]::Write('STATE=On RESULT=READ_ONLY')");
                var normal = Portal.RunChild(powershell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"", 5000);
                if (normal.Exit != 0 || normal.StdOut != "STATE=On RESULT=READ_ONLY" || normal.StdErr != "diagnostic")
                    throw new Exception("normal stdout/stderr capture failed");

                File.WriteAllText(file, "[Console]::Error.Write(('x'*262144)); [Console]::Write(('y'*262144))");
                var bounded = Portal.RunChild(powershell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"", 5000);
                if (bounded.Exit != -2 || bounded.StdOut.Length > Portal.MaxChildOutputChars || bounded.StdErr.Length > Portal.MaxChildOutputChars)
                    throw new Exception("child output was not capped and terminated");

                File.WriteAllText(file, "Start-Sleep -Seconds 5");
                var timeout = Portal.RunChild(powershell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"", 250);
                if (timeout.Exit != -1) throw new Exception("child process timeout was not enforced");

                Console.WriteLine("PASS independent pipes, normal output and 64 Ki-character per-stream cap");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
            finally { if (File.Exists(file)) File.Delete(file); }
        }
    }
}