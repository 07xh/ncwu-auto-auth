using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CampusAuth
{
    sealed class LoginProgress
    {
        public Func<bool> Current;
        public PortalState VerifiedState;
        public bool Submitted;
        public bool ReleaseRetry, SecondAttempt;
        public bool CanRetryRelease(long now, Adapter current)
        {
            return Submitted && ReleaseRetry && !SecondAttempt && Next > 0 && now >= Next &&
                RecoveryPolicy.Same(SubmittedOn, current);
        }
        public Adapter SubmittedOn;
        public int Remaining(long now)
        {
            if (Submitted || !Retryable || Next <= now) return 0;
            return (int)((Next - now + 999) / 1000);
        }
        public bool Retryable;
        public int Failures;
        public long Next;
        public string Transient()
        {
            Retryable = !Submitted;
            return "认证前网络暂不可用，未提交。";
        }
        public bool CanCheck(long now) { return !Submitted && Retryable && now >= Next; }
        public int Backoff(long now)
        {
            if (Submitted && ReleaseRetry && !SecondAttempt)
            {
                Next = now + 30000;
                return 30;
            }
            if (Submitted || !Retryable) return 0;
            int seconds = Failures == 0 ? 5 : Failures == 1 ? 15 : Failures == 2 ? 45 : 300;
            Failures = Math.Min(4, Failures + 1);
            Next = now + seconds * 1000L;
            return seconds;
        }
    }

    static class RecoveryPolicy
    {
        public static bool Finished(bool online, LoginProgress attempt)
        {
            return online || (attempt != null && (attempt.Submitted || !attempt.Retryable));
        }

        public static string Due(DateTime now, DateTime since, List<string> times, string last)
        {
            DateTime minute = now.Date.AddHours(now.Hour).AddMinutes(now.Minute);
            for (int i = 0; i <= 5; i++)
            {
                DateTime candidate = minute.AddMinutes(-i);
                if (candidate.AddMinutes(1) <= since) break;
                string key = MainForm.ScheduleKey(candidate, times, "", false);
                if (key != null) return String.CompareOrdinal(key,last) > 0 ? key : null;
            }
            return null;
        }

        public static int Select(List<Adapter> adapters, string preferred, bool explicitChoice, bool preferWireless = false)
        {
            if (!explicitChoice && preferWireless)
            {
                int wifi = adapters.FindIndex(x => x.Wireless);
                if (wifi >= 0) return wifi;
            }
            int index = Portal.PreferredIndex(adapters, preferred);
            if (index < 0 || String.Equals(adapters[index].Name, preferred, StringComparison.OrdinalIgnoreCase)) return index;
            if (explicitChoice) return -1;
            int wireless = adapters.FindIndex(x => x.Wireless);
            return wireless < 0 ? index : wireless;
        }

        public static bool Same(Adapter x, Adapter y)
        {
            return x != null && y != null && x.Id == y.Id && x.Index == y.Index &&
                x.Ip == y.Ip && x.Gateway == y.Gateway && x.Name == y.Name && x.Mac == y.Mac;
        }
    }

    partial class MainForm
    {
        readonly ConnectionManager attempts = new ConnectionManager();
        readonly Timer recovery = new Timer();
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        DateTime scheduleSince = DateTime.Now;
        long startupUntil;
        volatile int generation;
        volatile int autoRevision;
        volatile int scheduleRevision;
        volatile int hotspotVersion;
        string preferredName;
        bool monitorStarted;

        void StartRecovery()
        {
            lastFireKey = ScheduleService.Last(cfg);
            if (cfg.Get("schedule.pending","").Length > 0) Log("上次定时认证结果待确认，已阻止相同时刻重放。");
            pulse.Tick += Pulse;
            pulse.Start();
            recovery.Tick += Recover;
            NetworkChange.NetworkAddressChanged += AddressChanged;
            NetworkChange.NetworkAvailabilityChanged += AvailabilityChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            monitorStarted = true;
            startupUntil = clock.ElapsedMilliseconds + 45000;
            Recover(this, EventArgs.Empty);
        }

        void StopRecovery()
        {
            if (monitorStarted)
            {
                NetworkChange.NetworkAddressChanged -= AddressChanged;
                NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged;
                SystemEvents.PowerModeChanged -= PowerChanged;
            }
            recovery.Dispose();
        }

        void AddressChanged(object sender, EventArgs e) { SignalChange(); }
        void AvailabilityChanged(object sender, NetworkAvailabilityEventArgs e) { SignalChange(); }
        void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) SignalChange();
        }

        void SignalChange()
        {
            try
            {
                BeginInvoke((Action)delegate {
                    if (IsDisposed || lifetime.IsCancellationRequested) return;
                    generation++;
                    startupUntil = clock.ElapsedMilliseconds + 45000;
                    QueueRecovery(2);
                });
            }
            catch (InvalidOperationException) { }
        }

        void QueueRecovery(int seconds)
        {
            recovery.Stop();
            recovery.Interval = seconds * 1000;
            recovery.Start();
        }

        void Recover(object sender, EventArgs e)
        {
            recovery.Stop();
            if (busy) { QueueRecovery(2); return; }
            CheckNetwork(false,true);
        }

        void WaitForNetwork()
        {
            if (chkAuto.Checked && clock.ElapsedMilliseconds < startupUntil) QueueRecovery(5);
        }

        void RunSchedule()
        {
            if (DueKey() != null) CheckNetwork(false,true);
        }

        string DueKey()
        {
            if (!chkSched.Checked || !cfg.CanSave || Paused) return null;
            return RecoveryPolicy.Due(DateTime.Now, scheduleSince, TimesList(), lastFireKey);
        }

        bool ReserveSchedule(string key)
        {
            if (key == null) return true;
            if (!ScheduleService.Record(ref cfg,key,true))
            {
                Log("无法记录定时任务，已暂停本次提交。");
                return false;
            }
            lastFireKey = key;
            return true;
        }

        void FinishSchedule(string key)
        {
            if (String.IsNullOrEmpty(key)) return;
            if (ScheduleService.Record(ref cfg,key,false)) lastFireKey = key;
            else Log("定时结果写入失败，请检查目录权限。");
        }
    }
}
