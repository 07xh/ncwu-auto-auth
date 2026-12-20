using System;
using System.Diagnostics;
using System.Windows.Forms;
namespace CampusAuth
{
    class IdleRegression
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            int duration = args.Length == 0 ? 8 : Int32.Parse(args[0]);
            if (duration < 5 || duration > 259200) return 2;
            using (var process = Process.GetCurrentProcess())
            using (var form = new MainForm(true, new Cfg()))
            using (var timer = new Timer { Interval = 1000 })
            {
                var clock=Stopwatch.StartNew();
                TimeSpan baseline = TimeSpan.Zero;
                long start = 0;
                int beats=0;
                bool shown=false;
                form.Shown += delegate { shown=true; };
                timer.Tick += delegate {
                    if (!shown || form.Visible) throw new Exception("tray not hidden");
                    beats++;
                    process.Refresh();
                    if (beats==1) { baseline=process.TotalProcessorTime; start=clock.ElapsedMilliseconds; }
                    if (beats==1 || beats%60==0 || beats>=duration)
                    {
                        Console.WriteLine("SAMPLE seconds={0} cpu_ms={1:F0} working_KiB={2} private_KiB={3} threads={4} handles={5}",
                            (clock.ElapsedMilliseconds-start)/1000.0,(process.TotalProcessorTime-baseline).TotalMilliseconds,
                            process.WorkingSet64/1024,process.PrivateMemorySize64/1024,process.Threads.Count,process.HandleCount);
                    }
                    if (beats>=duration) { timer.Stop(); form.Close(); }
                };
                timer.Start();
                Application.Run(form);
                if (beats<duration) return 1;
            }
            Console.WriteLine("PASS isolated tray idle sample");
            return 0;
        }
    }
}
