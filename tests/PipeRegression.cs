using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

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

                using (var cancellation = new CancellationTokenSource())
                {
                    File.WriteAllText(file, "Start-Sleep -Seconds 30");
                    var running = Task.Factory.StartNew(() => Portal.RunChild(powershell,
                        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"", 30000, cancellation.Token));
                    Thread.Sleep(200);
                    cancellation.Cancel();
                    if (!running.Wait(5000) || running.Result.Exit != -4)
                        throw new Exception("child process cancellation did not complete promptly");
                }

                string pidFile = Path.Combine(Path.GetTempPath(), "ncwu-child-" + Guid.NewGuid().ToString("N") + ".pid");
                try
                {
                    string escapedPid = pidFile.Replace("'", "''");
                    string script = "Start-Sleep -Milliseconds 300; $child = Start-Process -FilePath \"$env:WINDIR\\System32\\cmd.exe\" " +
                        "-ArgumentList '/c ping -n 31 127.0.0.1 > nul' -PassThru; " +
                        "[IO.File]::WriteAllText('" + escapedPid + "', [string]$child.Id); Start-Sleep -Seconds 30";
                    File.WriteAllText(file, script);
                    using (var cancellation = new CancellationTokenSource())
                    {
                        var running = Task.Factory.StartNew(() => Portal.RunChild(powershell,
                            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"", 30000, cancellation.Token));
                        for (int i = 0; i < 60 && !File.Exists(pidFile); i++) Thread.Sleep(50);
                        if (!File.Exists(pidFile)) throw new Exception("child process was not started");
                        int childPid = Int32.Parse(File.ReadAllText(pidFile));
                        cancellation.Cancel();
                        if (!running.Wait(5000) || running.Result.Exit != -4)
                            throw new Exception("parent process tree cancellation did not complete");
                        bool childExited = false;
                        try
                        {
                            using (var child = System.Diagnostics.Process.GetProcessById(childPid))
                                childExited = child.WaitForExit(3000);
                        }
                        catch (ArgumentException) { childExited = true; }
                        if (!childExited) throw new Exception("child process survived parent cancellation");
                    }
                }
                finally { if (File.Exists(pidFile)) File.Delete(pidFile); }

                Console.WriteLine("PASS independent pipes, bounded output, timeout, cancellation and process-tree cleanup");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
            finally { if (File.Exists(file)) File.Delete(file); }
        }
    }
}