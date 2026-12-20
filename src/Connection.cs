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
                
                tmrAuto.Interval = (int)numInterval.Value * 1000;
                tmrAuto.Start();
                if (!quiet) Log("已开启自动保活，每 " + numInterval.Value + " 秒检查一次");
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
            prior = attempts.Get(a);
            string pending = snapshot.Get("schedule.pending","");
            bool retryRelease = prior != null && prior.CanRetryRelease(clock.ElapsedMilliseconds, a);
            bool used = !userRequested && (pending.Length>0 || (prior != null && !retryRelease && !prior.CanCheck(clock.ElapsedMilliseconds)));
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
                            SubmittedOn = a, SecondAttempt = !userRequested && (retryRelease || (prior != null && prior.SecondAttempt)),
                            Failures = prior == null ? 0 : prior.Failures,
                            Current = () => Portal.GetAdapters().Exists(x => RecoveryPolicy.Same(a,x)) &&
                                version == generation && active() &&
                                (scheduleKey == null || (bool)Invoke((Func<bool>)(() =>
                                    !lifetime.IsCancellationRequested && version == generation && active() && ReserveSchedule(scheduleKey))))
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
                if (progress != null && progress.Submitted) attempts.Put(a,progress);
                if (progress != null && progress.Submitted) FinishSchedule(scheduleKey);
                if (version != generation || !active()) return;
                if (progress != null) attempts.Put(a,progress);
                if ((progress == null || !progress.Submitted) && RecoveryPolicy.Finished(up, progress)) FinishSchedule(scheduleKey);
                if (up)
                {
                    attempts.Remove(id);
                    retryAt=0;
                    if (pending.Length>0 && scheduleKey==null) FinishSchedule(pending);
                }
                else if (progress != null)
                {
                    int delay = progress.Backoff(clock.ElapsedMilliseconds);
                    if (chkAuto.Checked)
                    {
                        retryAt = delay > 0 ? progress.Next : 0;
                        if (retryAt>0) pulse.Interval=1000;
                    }
                }
                else if (used && prior!=null)
                {
                    int remaining = prior.Remaining(clock.ElapsedMilliseconds);
                    if (remaining > 0 && chkAuto.Checked) retryAt = prior.Next;
                }
                else if (st.State == "unknown" || st.State == "offline") WaitForNetwork();
                if (!up && !used && progress!=null && !progress.Retryable)
                    Log(progress.ReleaseRetry ? (chkAuto.Checked ? "仍被重定向，30 秒后复查，确认仍需登录时最多补认证一次。" : "仍被重定向，请稍后手动复查。") :
                        progress.Submitted ? "已发起认证，等待确认。自动重复提交已暂停。" : "请检查设置或使用浏览器，当前连接已暂停重试。");
                if (value.Item2 != null) Log(value.Item2);
                ApplyState(st, a);
                if (up && chkHotspot.Checked) UpdateHotspot(a, true, true);
            });
        }

        void AutoTick()
        {
            if (chkAuto.Checked && !Paused) CheckNetwork(false,true);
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
            if (ApplySchedule(true)) Log("已添加定时连接：" + t);
        }

        void DelTime()
        {
            if (lstTimes.SelectedIndex < 0) { Log("先在列表里选中要删除的时间点"); return; }
            string t = Convert.ToString(lstTimes.SelectedItem);
            lstTimes.Items.RemoveAt(lstTimes.SelectedIndex);
            if (ApplySchedule(true)) Log("已删除定时连接：" + t);
        }

        bool ApplySchedule(bool save)
        {
            bool enabling = !cfg.GetBool("schedule.enabled",false) && chkSched.Checked;
            if (save)
            {
                var draft = cfg.Snapshot();
                draft.SetList("schedule.times", TimesList());
                draft.Set("schedule.enabled", chkSched.Checked);
                if (!CommitSettings(draft)) return false;
            }
            scheduleRevision++;
            if (!save || enabling) scheduleSince = DateTime.Now;
            tmrSched.Interval = 20000;
            if (chkSched.Checked) tmrSched.Start(); else tmrSched.Stop();

            return true;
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
