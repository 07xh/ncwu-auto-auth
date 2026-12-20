using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CampusAuth
{
    partial class MainForm : Form
    {

        // ---------- 自动保活 ----------

        void ApplyAutoMode(bool quiet)
        {
            if (chkAuto.Checked)
            {
                if ((int)numInterval.Value < 1) numInterval.Value = 1;
                tmrAuto.Interval = (int)numInterval.Value * 60 * 1000;
                tmrAuto.Start();
                if (!quiet) Log("已开启自动保活，每 " + numInterval.Value + " 分钟检查一次");
            }
            else
            {
                tmrAuto.Stop();
                if (!quiet) Log("已关闭自动保活");
            }
        }



        internal static bool HoldAutomaticAuthentication(Cfg cfg, bool userRequested)
        {
            return !userRequested && cfg.GetBool("auto.manualHold",false);
        }

        void ModernAutoTick(Adapter a, bool userRequested = false, string scheduleKey = null)
        {
            if (busy) return;
            if (a == null) { if(userRequested) Log("没有可用网卡"); return; }
            Cfg snapshot = cfg.Snapshot();
            if (!snapshot.CanSave)
            {
                if (userRequested) Log("配置文件无效，已停止自动认证；请先修复 config.json。");
                return;
            }
            if (HoldAutomaticAuthentication(snapshot,userRequested)) { RefreshStatus(); return; }
            string id = a.Id ?? a.Name;
            LoginProgress prior;
            attempts.TryGetValue(id, out prior);
            bool used = !userRequested && prior != null && !prior.CanCheck(clock.ElapsedMilliseconds);
            int version = generation;
            int revision = scheduleKey == null ? autoRevision : scheduleRevision;
            Func<bool> active = () => userRequested ||
                revision == (scheduleKey == null ? autoRevision : scheduleRevision);
            RunWork(userRequested ? "正在检测并尝试校园网认证…" : null, token =>
            {
                var st = Portal.GetState(snapshot, a, token);
                string note = null;
                LoginProgress progress = null;
                if (active() && version == generation && Portal.CanAutoAttempt(st, used))
                {
                    if (Portal.AllowedCampusAdapter(snapshot, a, token))
                    {
                        progress = new LoginProgress {
                            Failures = prior == null ? 0 : prior.Failures,
                            Current = () => Portal.GetAdapters().Exists(x => RecoveryPolicy.Same(a,x)) && version == generation && active()
                        };
                        bool ready;
                        try
                        {
                            note = Portal.ModernLogin(snapshot, a, out ready, true, token, progress);
                            if (progress.Submitted) st = progress.VerifiedState ?? Portal.GetState(snapshot, a, token);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex)
                        {
                            note = "认证流程异常：" + ex.GetType().Name + "，请手动检查。";
                        }
                    }
                    else if (userRequested) note = "请保存校园网卡或连接指定校园 Wi-Fi。";
                }
                else if (userRequested && !Portal.CanShareHotspot(st))
                    note = "未确认校园网认证重定向，未提交。请使用浏览器检查。";
                return Tuple.Create(st, note, progress);
            }, value =>
            {
                var st = value.Item1;
                bool up = Portal.CanShareHotspot(st);
                var progress = value.Item3;
                if (progress != null && progress.Submitted) attempts[id] = progress;
                if (progress != null && progress.Submitted) FinishSchedule(scheduleKey);
                if (version != generation || !active()) return;
                if (progress != null) attempts[id] = progress;
                if (RecoveryPolicy.Finished(up, progress ?? prior)) FinishSchedule(scheduleKey);
                if (up) attempts.Remove(id);
                else if (progress != null)
                {
                    int delay = progress.Backoff(clock.ElapsedMilliseconds);
                    if (delay > 0 && chkAuto.Checked && delay <= 45) QueueRecovery(delay);
                }
                else if (used)
                {
                    int remaining = prior.Remaining(clock.ElapsedMilliseconds);
                    if (remaining > 0 && chkAuto.Checked) QueueRecovery(remaining);
                }
                else if (st.State == "unknown" || st.State == "offline") WaitForNetwork();
                if (value.Item2 != null) Log(value.Item2);
                ApplyState(st, a);
                if (up && chkHotspot.Checked) UpdateHotspot(a, true, true);
            });
        }

        void AutoTick()
        {
            if (busy || !chkAuto.Checked) return;
            RefreshAdapters();
            if (SelectedAdapter() == null) { RefreshStatus(); WaitForNetwork(); return; }
            ModernAutoTick(SelectedAdapter());
        }

        // ---------- 定时连接 ----------

        List<string> TimesList()
        {
            var l = new List<string>();
            foreach (object o in lstTimes.Items) l.Add(Convert.ToString(o));
            return l;
        }

        void AddTime()
        {
            string t = txtTime.Text.Trim();
            if (!Regex.IsMatch(t, @"^([01]\d|2[0-3]):[0-5]\d$"))
            {
                Log("时间格式不对，应为 HH:mm，例如 07:00");
                return;
            }
            if (!lstTimes.Items.Contains(t))
            {
                lstTimes.Items.Add(t);
                lstTimes.Items[lstTimes.Items.Count - 1] = t;
            }
            ApplySchedule(true);
            Log("已添加定时连接：" + t);
        }

        void DelTime()
        {
            if (lstTimes.SelectedIndex < 0) { Log("先在列表里选中要删除的时间点"); return; }
            string t = Convert.ToString(lstTimes.SelectedItem);
            lstTimes.Items.RemoveAt(lstTimes.SelectedIndex);
            ApplySchedule(true);
            Log("已删除定时连接：" + t);
        }

        void ApplySchedule(bool save)
        {
            scheduleRevision++;
            scheduleSince = DateTime.Now;
            tmrSched.Interval = 20000;
            if (chkSched.Checked) tmrSched.Start(); else tmrSched.Stop();

            if (!save) return;
            cfg.SetList("schedule.times", TimesList());
            cfg.Set("schedule.enabled", chkSched.Checked);
            SaveSettings();
        }

        public static string ScheduleKey(DateTime now,List<string> times,string last,bool busy)
        {
            if (busy) return null;
            string minute=now.ToString("HH:mm",CultureInfo.InvariantCulture);
            string key=now.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
            return times.Contains(minute) && key!=last ? key : null;
        }

        void ScheduleTick()
        {
            RunSchedule();
        }

    }
}
