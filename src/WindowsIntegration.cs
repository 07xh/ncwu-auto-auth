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

        // ---------- 开机自启 ----------

        string StartupLink()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "CampusAuth.lnk");
        }

        bool StartupExists()
        {
            try { return File.Exists(StartupLink()); } catch { return false; }
        }

        void ApplyStartup(bool on)
        {
            try
            {
                string link = StartupLink();
                if (on)
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    if (t == null) throw new InvalidOperationException("WScript.Shell 不可用");
                    object sh = null;
                    object sc = null;
                    try
                    {
                        sh = Activator.CreateInstance(t);
                        sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                            null, sh, new object[] { link });
                        Type sct = sc.GetType();
                        sct.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc,
                            new object[] { Application.ExecutablePath });
                        sct.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc,
                            new object[] { "--tray" });
                        sct.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc,
                            new object[] { Application.StartupPath });
                        sct.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc,
                            new object[] { "NCWU 校园网自动认证" });
                        sct.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                    }
                    finally
                    {
                        if (sc != null) try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc); } catch { }
                        if (sh != null) try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sh); } catch { }
                    }
                    Log("已加入开机自启");
                }
                else
                {
                    if (File.Exists(link)) File.Delete(link);
                    Log("已取消开机自启");
                }
                var draft = cfg.Snapshot();
                draft.Set("auto.startWithWindows", on);
                if (!CommitSettings(draft)) Log("启动快捷方式已更新，配置副本未同步。");
            }
            catch (Exception ex)
            {
                loading = true;
                try { chkStartup.Checked = StartupExists(); }
                finally { loading = false; }
                Log("开机自启设置失败：" + ex.GetType().Name);
            }
        }

        // ---------- 移动热点 ----------

        string lastHotspotState = "";
        bool hotspotBusy;
        readonly HotspotQueue hotspotQueue = new HotspotQueue();
        Adapter hotspotStarted;
        bool missingScript;
        long lastStatusAt = -60000;

        void EnsureHotspot()
        {
            UpdateHotspot(SelectedAdapter(), true);
        }

        async void UpdateHotspot(Adapter a, bool start, bool justVerified = false)
        {
            if (!chkHotspot.Checked || a == null || IsDisposed || !IsHandleCreated || lifetime.IsCancellationRequested || !cfg.CanSave || !Portal.SupportsPortal(cfg)) return;
            if (start && RecoveryPolicy.Same(a,hotspotStarted)) return;
            if (hotspotBusy) { if (start) hotspotQueue.Enqueue(a); return; }
            if (!start && clock.ElapsedMilliseconds-lastStatusAt<30000) return;
            int version = generation;
            int request = hotspotVersion;
            string script = Path.Combine(Application.StartupPath,"hotspot.ps1");
            if (!File.Exists(script))
            {
                if (!missingScript) Log("缺少 hotspot.ps1，请将脚本放在程序同一目录。");
                missingScript=true;
                return;
            }
            missingScript=false;
            if (!start) lastStatusAt=clock.ElapsedMilliseconds;
            Cfg snapshot = cfg.Snapshot();
            hotspotBusy = true;
            try
            {
                CancellationToken token = lifetime.Token;
                var answer = await Task.Run(delegate
                {
                    if (!Portal.AllowedCampusAdapter(snapshot, a, token))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    if (start && !justVerified && !Portal.CanShareHotspot(Portal.GetState(snapshot, a, token)))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    if (request != hotspotVersion || version != generation || !Portal.GetAdapters().Exists(x => RecoveryPolicy.Same(a,x)))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                    return RunTool(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                        "\" -Action " + (start ? "on" : "status") + " -InterfaceIndex " + a.Index.ToString(CultureInfo.InvariantCulture), token);
                }, token);
                if (request != hotspotVersion || version != generation || answer == null || IsDisposed || !IsHandleCreated || answer.Exit == -4) return;
                if (answer.Exit == -5)
                {
                    Log("校园网认证状态未确认，已拒绝开启移动热点。");
                    return;
                }
                var m = answer.Exit < 0 ? Match.Empty :
                    Regex.Match(answer.StdOut ?? "", @"(?m)^STATE=([A-Za-z]+) RESULT=([A-Za-z_]+)\s*$");
                string state=m.Success?m.Groups[1].Value:"Unknown";
                string result = m.Success ? m.Groups[2].Value :
                    (answer.Exit == -1 ? "TIMEOUT" : answer.Exit == -2 ? "OUTPUT_LIMIT" : answer.Exit == -3 ? "READ_ERROR" : "UNAVAILABLE");
                if(state=="On" && (lastHotspotState!="On" || result=="STARTED")) Log("Windows 移动热点：已开启");
                else if(state=="Off" && lastHotspotState!="Off") Log("Windows 移动热点：未开启");
                else if(state=="Unknown" && lastHotspotState!="Unknown") Log("无法读取 Windows 热点状态");
                if(start && state!="On" && result!="READ_ONLY") Log("Windows 尚未确认热点开启：" + result);
                if (start && state=="On") hotspotStarted=a;
                lastHotspotState=state;
            }
            catch(Exception error) { if (!IsDisposed && IsHandleCreated) Log("热点检查失败：" + error.GetType().Name); }
            finally
            {
                hotspotBusy=false;
                var queued=hotspotQueue.Take(IsDisposed ? null : SelectedAdapter());
                if (queued!=null)
                    UpdateHotspot(queued,true);
            }
        }

        internal static Portal.ChildResult RunTool(string exe, string arguments, CancellationToken cancellationToken = default(CancellationToken))
        {
            return Portal.RunChild(exe, arguments, 22000, cancellationToken);
        }

    }
}
