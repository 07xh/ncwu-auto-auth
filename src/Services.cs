using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CampusAuth
{
    static class SettingsService
    {
        public static bool Commit(ref Cfg current,Cfg draft)
        {
            if (!draft.Save()) return false;
            current = draft;
            return true;
        }
        public static void Forget(Cfg draft)
        {
            foreach (string key in new[]{"password","passwordEnc","passwordEncC"}) draft.Remove(key);
        }
    }

    static class ScheduleService
    {
        public static string Last(Cfg cfg)
        {
            string a = cfg.Get("schedule.lastRun","");
            string b = cfg.Get("schedule.pending","");
            return String.CompareOrdinal(a,b) > 0 ? a : b;
        }
        public static bool Record(ref Cfg cfg,string key,bool pending)
        {
            var draft = cfg.Snapshot();
            if (pending) draft.Set("schedule.pending",key);
            else
            {
                draft.Set("schedule.lastRun",key);
                draft.Remove("schedule.pending");
            }
            return SettingsService.Commit(ref cfg,draft);
        }
    }

    sealed class ConnectionManager
    {
        readonly Dictionary<string,Tuple<Adapter,LoginProgress>> records =
            new Dictionary<string,Tuple<Adapter,LoginProgress>>(StringComparer.OrdinalIgnoreCase);
        public void Put(Adapter a,LoginProgress progress)
        {
            progress.Current = null;
            progress.VerifiedState = null;
            records[a.Id ?? a.Name] = Tuple.Create(a,progress);
        }
        public LoginProgress Get(Adapter a)
        {
            Tuple<Adapter,LoginProgress> entry;
            if (!records.TryGetValue(a.Id ?? a.Name,out entry)) return null;
            return RecoveryPolicy.Same(a,entry.Item1) || entry.Item2.Submitted ? entry.Item2 : null;
        }
        public void Observe(List<Adapter> cards)
        {
            foreach (string id in new List<string>(records.Keys))
            {
                var entry = records[id];
                if (!entry.Item2.Submitted && !cards.Exists(a=>RecoveryPolicy.Same(a,entry.Item1))) records.Remove(id);
            }
        }
        public void Remove(string id) { records.Remove(id); }
        public void ClearUnsubmitted()
        {
            foreach (string key in new List<string>(records.Keys))
                if (!records[key].Item2.Submitted) records.Remove(key);
        }
    }

    sealed class HotspotQueue
    {
        Adapter pending;
        public void Enqueue(Adapter adapter) { pending=adapter; }
        public Adapter Take(Adapter current)
        {
            var next=pending;
            pending=null;
            return RecoveryPolicy.Same(next,current) ? next : null;
        }
    }

    static class DiagnosticsService
    {
        public static string Summary()
        {
            using (var p = Process.GetCurrentProcess())
                return String.Format("运行 {0:g}，工作集 {1} MiB，私有内存 {2} MiB，线程 {3}，句柄 {4}，累计 CPU {5:F1} 秒",
                    DateTime.Now - p.StartTime,p.WorkingSet64/1048576,p.PrivateMemorySize64/1048576,
                    p.Threads.Count,p.HandleCount,p.TotalProcessorTime.TotalSeconds);
        }
    }

    partial class MainForm
    {
        readonly Timer pulse = new Timer { Interval=1000 };
        long retryAt, pauseUntil;
        bool Paused { get { return pauseUntil > clock.ElapsedMilliseconds; } }
        string networkLabel = "等待检测";
        bool notifications;
        bool pendingCheck;
        long lastHealth;

        void AddTrayCommands(ContextMenuStrip menu)
        {
            menu.Items.Add("检测连接",null,delegate { CheckNetwork(false,false); });
            var priority = new ToolStripMenuItem("自动选择网卡");
            var wired = priority.DropDownItems.Add("优先已保存的有线网卡",null,delegate { ChoosePriority(false); });
            var wireless = priority.DropDownItems.Add("优先无线网卡",null,delegate { ChoosePriority(true); });
            menu.Items.Add(priority);
            menu.Opening += delegate {
                priority.Enabled=!busy;
                bool wifi=cfg.GetBool("auto.preferWireless",false);
                ((ToolStripMenuItem)wired).Checked=preferredName==null && !wifi;
                ((ToolStripMenuItem)wireless).Checked=preferredName==null && wifi;
            };
            var pause = menu.Items.Add("暂停自动连接 30 分钟",null,delegate {
                pauseUntil = Paused ? 0 : clock.ElapsedMilliseconds + 1800000;
                autoRevision++; scheduleRevision++;
                pulse.Interval=1000;
                Log(Paused ? "自动保活和定时连接已暂停 30 分钟" : "已恢复自动连接");
                if (!Paused) QueueRecovery(1);
            });
            menu.Opening += delegate { pause.Text = Paused ? "恢复自动连接" : "暂停自动连接 30 分钟"; };
            var alerts = new ToolStripMenuItem("本次运行显示状态通知") { CheckOnClick=true };
            alerts.CheckedChanged += delegate { notifications = alerts.Checked; };
            menu.Items.Add(alerts);
            menu.Items.Add("运行诊断",null,delegate {
                string report = DiagnosticsService.Summary() + Environment.NewLine + tray.Text +
                    Environment.NewLine + "保活间隔 " + numInterval.Value + " 秒，定时项 " + lstTimes.Items.Count +
                    "，热点操作 " + (hotspotBusy ? "进行中" : "空闲");
                Log(report);
                MessageBox.Show(report,"校园网运行诊断");
            });
        }

        void ChoosePriority(bool wifi)
        {
            if (busy) return;
            var draft=cfg.Snapshot();
            draft.Set("auto.preferWireless",wifi);
            if (!CommitSettings(draft)) return;
            preferredName=null;
            generation++;
            CheckNetwork(false,false);
        }

        void PublishState(string state)
        {
            string next = state=="online" ? "已联网" : state=="offline" ? "未认证" :
                state=="limited" ? "外网受限" : state=="internet_only" ? "认证未确认" : "状态未知";
            if (notifications && next!=networkLabel && tray.Visible)
                tray.ShowBalloonTip(2500,"校园网",next,ToolTipIcon.Info);
            networkLabel = next;
        }

        void Pulse(object sender,EventArgs args)
        {
            long now = clock.ElapsedMilliseconds;
            if (pauseUntil!=0 && !Paused) { pauseUntil=0; QueueRecovery(1); }
            if (!busy && !Paused && retryAt>0 && now>=retryAt && chkAuto.Checked)
            {
                retryAt=0;
                AutoTick();
            }
            if (pendingCheck && !busy) { pendingCheck=false; QueueRecovery(1); }
            if (now-lastHealth>=3600000)
            {
                lastHealth=now;
                try { Log(DiagnosticsService.Summary()); } catch (Exception) { Log("无法读取运行统计"); }
            }
            long deadline = Paused ? pauseUntil : retryAt;
            string label = "校园网 · " + networkLabel + (deadline>now ?
                (Paused ? " · 暂停 " : " · 重试 ") + ((deadline-now+999)/1000) + " 秒" : "");
            if (tray.Text!=label) tray.Text=label;
            int interval = deadline>now || pendingCheck ? 1000 : 10000;
            if (pulse.Interval!=interval) pulse.Interval=interval;
        }

        async void CheckNetwork(bool manual,bool automatic)
        {
            if (IsDisposed || lifetime.IsCancellationRequested) return;
            if (busy) { if (automatic) { pendingCheck=true; pulse.Interval=1000; } return; }
            if (automatic && !Visible && (!chkAuto.Checked || Paused) && DueKey()==null) return;
            int version = generation;
            SetBusy(true,null);
            try
            {
                var cards = await Task.Run(() => Portal.GetAdapters(),lifetime.Token);
                if (IsDisposed || lifetime.IsCancellationRequested) return;
                if (version!=generation) { QueueRecovery(2); return; }
                ApplyAdapters(cards);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                if (!IsDisposed) { Log("网卡刷新失败：" + e.GetType().Name); WaitForNetwork(); }
                return;
            }
            finally { if (!IsDisposed && IsHandleCreated) SetBusy(false,null); }
            Adapter a=SelectedAdapter();
            if (a==null)
            {
                networkLabel="无可用网卡";
                RefreshStatus();
                WaitForNetwork();
                return;
            }
            string key=automatic ? DueKey() : null;
            if (key!=null && !a.Wireless && !String.Equals(a.Name,cfg.Get("interface","auto"),StringComparison.OrdinalIgnoreCase))
                key=null;
            if (manual || (automatic && !Paused && (key!=null || chkAuto.Checked)))
                ModernAutoTick(a,manual,key);
            else if (Visible || !automatic) RefreshStatus();
        }
    }
}
