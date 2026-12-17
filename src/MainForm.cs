// NCWU 校园网自动认证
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
    class MainForm : Form
    {

        Cfg cfg;
        List<Adapter> adapters = new List<Adapter>();
        System.Windows.Forms.Timer tmrAuto = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer tmrSched = new System.Windows.Forms.Timer();
        bool busy;
        bool loading;
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        string lastFireKey = "";
        string logPath = "";

        ComboBox cmbAdapter = new ComboBox();
        Label lblStatus = new Label();
        Label lblDetail = new Label();
        Button btnRefresh = new Button();
        Button btnLogin = new Button();
        Button btnAuthenticate = new Button();
        Button btnTest = new Button();

        TextBox txtHost = new TextBox();
        TextBox txtAc = new TextBox();
        TextBox txtAccount = new TextBox();
        TextBox txtCarrier = new TextBox();
        TextBox txtPassword = new TextBox();
        Button btnSave = new Button();

        GroupBox gbSched = new GroupBox();
        CheckBox chkSched = new CheckBox();
        ListBox lstTimes = new ListBox();
        TextBox txtTime = new TextBox();
        Button btnAddTime = new Button();
        Button btnDelTime = new Button();

        CheckBox chkAuto = new CheckBox();
        NumericUpDown numInterval = new NumericUpDown();
        CheckBox chkStartup = new CheckBox();
        CheckBox chkHotspot = new CheckBox();
        CheckBox chkInsecureHttp = new CheckBox();

        TextBox txtLog = new TextBox();

        readonly NotifyIcon tray = new NotifyIcon();

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && tray != null && tray.Icon != null)
            {
                tray.Visible = true;
                Hide();
            }
        }

        void RestoreWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            tray.Visible = false;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { lifetime.Cancel(); } catch (ObjectDisposedException) { }
            tmrAuto.Stop(); tmrSched.Stop();
            tmrAuto.Dispose(); tmrSched.Dispose();
            tray.Visible = false;
            var menu=tray.ContextMenuStrip;
            tray.ContextMenuStrip=null;
            tray.Dispose();
            if(menu!=null) menu.Dispose();
            base.OnFormClosed(e);
        }


        public MainForm()
        {
            Text = "NCWU 校园网自动认证";
            ClientSize = new Size(620, 720);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            try { Font = new Font("Microsoft YaHei UI", 9F); } catch { }

            logPath = Path.Combine(Application.StartupPath, "campus-auth.log");
            cfg = Cfg.Load(Path.Combine(Application.StartupPath, "config.json"));

            tray.Icon=SystemIcons.Application;
            tray.Text="NCWU 校园网自动认证";
            var menu=new ContextMenuStrip();
            menu.Items.Add("打开",null,delegate{RestoreWindow();});
            menu.Items.Add("退出",null,delegate{Close();});
            tray.ContextMenuStrip=menu;
            tray.DoubleClick+=delegate{RestoreWindow();};
            BuildUi();
            Shown += delegate
            {
                LoadConfigToUi();
                if (!cfg.CanSave)
                    Log("配置文件读取失败（" + cfg.LoadError + "），已禁用自动认证和配置保存。请先备份并修复 config.json，再重新启动。");
                RefreshAdapters();
                RefreshStatus();
            };

        }

        void BuildUi()
        {
            int y = 12;

            var l1 = new Label();
            l1.Text = "网卡"; l1.Location = new Point(14, y + 3); l1.AutoSize = true;
            Controls.Add(l1);

            cmbAdapter.Location = new Point(56, y);
            cmbAdapter.Width = 400;
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.SelectedIndexChanged += delegate { if(!rebuildingAdapters && !loading) RefreshStatus(); };
            Controls.Add(cmbAdapter);

            btnRefresh.Text = "刷新";
            btnRefresh.Location = new Point(466, y - 1);
            btnRefresh.Width = 66;
            btnRefresh.Click += delegate { RefreshAdapters(); RefreshStatus(); };
            Controls.Add(btnRefresh);

            y += 38;

            lblStatus.Text = "…";
            lblStatus.Location = new Point(14, y);
            lblStatus.Width = 580;
            lblStatus.Height = 30;
            lblStatus.Font = new Font(Font.FontFamily, 15F, FontStyle.Bold);
            lblStatus.ForeColor = Color.Gray;
            Controls.Add(lblStatus);

            y += 32;
            lblDetail.Text = "";
            lblDetail.Location = new Point(14, y);
            lblDetail.Width = 580;
            lblDetail.Height = 20;
            lblDetail.ForeColor = Color.DimGray;
            Controls.Add(lblDetail);

            y += 28;
            btnLogin.Text = "打开认证页";
            btnLogin.Location = new Point(14, y);
            btnLogin.Width = 110;
            btnLogin.Height = 32;
            btnLogin.Click += delegate { OpenPortalInBrowser(); };
            Controls.Add(btnLogin);

            btnAuthenticate.Text = "立即认证";
            btnAuthenticate.Location = new Point(132, y);
            btnAuthenticate.Width = 90;
            btnAuthenticate.Height = 32;
            btnAuthenticate.Click += delegate { ModernAutoTick(SelectedAdapter(),true); };
            Controls.Add(btnAuthenticate);
            btnTest.Text = "测试连接";
            btnTest.Location = new Point(230, y);
            btnTest.Width = 100;
            btnTest.Height = 32;
            btnTest.Click += delegate { RefreshStatus(); };
            Controls.Add(btnTest);

            y += 44;

            var gb = new GroupBox();
            gb.Text = "配置";
            gb.Location = new Point(14, y);
            gb.Size = new Size(580, 178);
            Controls.Add(gb);

            AddField(gb, "门户", txtHost, 12, 26, 190);
            AddField(gb, "AC", txtAc, 300, 26, 190);
            AddField(gb, "账号", txtAccount, 12, 66, 190);
            AddField(gb, "后缀", txtCarrier, 300, 66, 190);

            var lp = new Label();
            lp.Text = "密码"; lp.Location = new Point(12, 106); lp.AutoSize = true;
            gb.Controls.Add(lp);

            txtPassword.Location = new Point(56, 103);
            txtPassword.Width = 300;
            txtPassword.UseSystemPasswordChar = true;
            gb.Controls.Add(txtPassword);

            btnSave.Text = "保存";
            btnSave.Location = new Point(378, 101);
            btnSave.Width = 90;
            btnSave.Click += delegate { SaveConfigUi(); };
            gb.Controls.Add(btnSave);

            chkInsecureHttp.Text = "允许 HTTP 明文提交密码（存在网络窃听风险）";
            chkInsecureHttp.Location = new Point(12, 132);
            chkInsecureHttp.AutoSize = true;
            gb.Controls.Add(chkInsecureHttp);

            y += 188;

            // ---- 定时连接 ----
            gbSched.Text = "定时连接（到点执行，每天一次）";
            gbSched.Location = new Point(14, y);
            gbSched.Size = new Size(580, 140);
            Controls.Add(gbSched);

            chkSched.Text = "启用定时连接";
            chkSched.Location = new Point(12, 20);
            chkSched.AutoSize = true;
            chkSched.CheckedChanged += delegate { if (!loading) ApplySchedule(true); };
            gbSched.Controls.Add(chkSched);

            lstTimes.Location = new Point(12, 46);
            lstTimes.Size = new Size(300, 64);
            gbSched.Controls.Add(lstTimes);

            txtTime.Location = new Point(330, 46);
            txtTime.Width = 70;
            txtTime.Text = "07:00";
            gbSched.Controls.Add(txtTime);

            btnAddTime.Text = "添加";
            btnAddTime.Location = new Point(408, 45);
            btnAddTime.Width = 72;
            btnAddTime.Click += delegate { AddTime(); };
            gbSched.Controls.Add(btnAddTime);

            btnDelTime.Text = "删除";
            btnDelTime.Location = new Point(486, 45);
            btnDelTime.Width = 72;
            btnDelTime.Click += delegate { DelTime(); };
            gbSched.Controls.Add(btnDelTime);



            var lHint = new Label();
            lHint.Text = "格式 HH:mm，例如 07:00 或 23:30；到点只执行一次";
            lHint.Location = new Point(12, 116);
            lHint.AutoSize = true;
            lHint.ForeColor = Color.DimGray;
            gbSched.Controls.Add(lHint);

            y += 148;

            chkAuto.Text = "自动保活";
            chkAuto.Location = new Point(14, y);
            chkAuto.AutoSize = true;
            chkAuto.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("auto.enabled", chkAuto.Checked);
                if (chkAuto.Checked) { cfg.Set("auto.manualHold", false); modernOutages.Clear(); if(cfg.Get("interface","auto")=="auto") Log("有线网需选择并保存网卡；无线需匹配校园 SSID。"); }
                SaveSettings();
                ApplyAutoMode(false);
            };
            Controls.Add(chkAuto);

            numInterval.Location = new Point(96, y - 2);
            numInterval.Width = 60;
            numInterval.Minimum = 1;
            numInterval.Maximum = 1440;
            numInterval.Value = 5;
            numInterval.ValueChanged += delegate { if (!loading) { cfg.Set("watch.intervalSec", (int)numInterval.Value * 60); SaveSettings(); ApplyAutoMode(false); } };
            Controls.Add(numInterval);

            var lmin = new Label();
            lmin.Text = "分钟检查一次"; lmin.Location = new Point(162, y + 2); lmin.AutoSize = true;
            Controls.Add(lmin);

            chkStartup.Text = "开机自启";
            chkStartup.Location = new Point(330, y);
            chkStartup.AutoSize = true;
            chkStartup.CheckedChanged += delegate { if (!loading) ApplyStartup(chkStartup.Checked); };
            Controls.Add(chkStartup);

            chkHotspot.Text = "自动开启热点";
            chkHotspot.Location = new Point(430, y);
            chkHotspot.AutoSize = true;
            chkHotspot.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("hotspot.auto", chkHotspot.Checked);
                SaveSettings();
                if (chkHotspot.Checked) EnsureHotspot();
            };
            Controls.Add(chkHotspot);

            y += 32;

            txtLog.Location = new Point(14, y);
            txtLog.Size = new Size(580, 720 - y - 16);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = Color.White;
            txtLog.Font = new Font("Consolas", 9F);
            Controls.Add(txtLog);

            tmrAuto.Tick += delegate { AutoTick(); };
            tmrSched.Tick += delegate { ScheduleTick(); };
        }

        void AddField(Control parent, string label, TextBox box, int x, int yy, int w)
        {
            var l = new Label();
            l.Text = label; l.Location = new Point(x, yy + 3); l.AutoSize = true;
            parent.Controls.Add(l);
            box.Location = new Point(x + 46, yy);
            box.Width = w;
            parent.Controls.Add(box);
        }

        // ---------- 日志 ----------

        void Log(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            if (txtLog.TextLength > 20000) txtLog.Clear();
            txtLog.AppendText(line + Environment.NewLine);
            try
            {
                var fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 512 * 1024) File.Delete(logPath);
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        async void RunWork<T>(string message, Func<CancellationToken, T> work, Action<T> completed)
        {
            if (busy || IsDisposed || !IsHandleCreated || lifetime.IsCancellationRequested) return;
            SetBusy(true, message);
            CancellationToken token = lifetime.Token;
            try
            {
                T value = await Task.Run(() => work(token), token);
                if (!token.IsCancellationRequested && !IsDisposed && IsHandleCreated) completed(value);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!IsDisposed && IsHandleCreated) Log("操作失败：" + error.GetType().Name);
            }
            finally { if (!IsDisposed && IsHandleCreated) SetBusy(false, null); }
        }

        void SaveSettings()
        {
            if (!cfg.CanSave)
            {
                Log("配置文件无效，已拒绝保存，原文件未修改。请先修复 config.json 并重新启动。");
                return;
            }
            if(!cfg.Save()) Log("配置写入失败，未保存；请检查目录写入权限");
        }


        void SetBusy(bool b, string what)
        {
            busy = b;
            btnLogin.Enabled = !b;
            btnAuthenticate.Enabled = !b;
            btnRefresh.Enabled = !b;
            btnTest.Enabled = !b;
            if (what != null) Log(what);
        }

        // ---------- 配置 ----------

        void LoadConfigToUi()
        {
            loading = true;

            txtHost.Text = cfg.Get("portal.host", Portal.DefaultHost);
            txtAc.Text = cfg.Get("portal.acIp", "");
            txtAccount.Text = cfg.Get("account", "");
            txtCarrier.Text = cfg.Get("carrier", "");
            string pwd = Portal.DecryptPassword(cfg);
            if (pwd.Length > 0) txtPassword.Text = pwd;
            numInterval.Value = Math.Max(1, Math.Min(1440, cfg.GetInt("watch.intervalSec", 300) / 60));
            chkAuto.Checked = cfg.GetBool("auto.enabled", false);
            chkStartup.Checked = StartupExists();
            chkHotspot.Checked = cfg.GetBool("hotspot.auto", false);
            chkInsecureHttp.Checked = cfg.GetBool("portal.allowInsecureHttp", false);
            if (Portal.HasLegacyPlaintextPassword(cfg))
                Log("检测到旧版明文密码配置：程序不会读取该密码。请重新输入密码并保存，以 DPAPI 方式重新加密。");

            lstTimes.Items.Clear();
            foreach (string t in cfg.GetList("schedule.times"))
                if (!lstTimes.Items.Contains(t)) lstTimes.Items.Add(t);
            chkSched.Checked = cfg.GetBool("schedule.enabled", false);

            loading = false;

            ApplyAutoMode(true);
            ApplySchedule(false);
        }

        internal static bool ApplyCredentialSettings(Cfg draft,string host,string ac,string account,string carrier,
            string password,Adapter selected,Func<Cfg,string,bool> encrypt)
        {
            if(!String.IsNullOrEmpty(password) && !encrypt(draft,password)) return false;
            draft.Set("portal.host",String.IsNullOrWhiteSpace(host)?Portal.DefaultHost:host);
            draft.Set("portal.acIp",ac);
            draft.Set("account",account);
            draft.Set("carrier",carrier);
            if(selected!=null && !selected.Wireless) draft.Set("interface",selected.Name);
            return true;
        }

        void SaveConfigUi()
        {
            if (!cfg.CanSave)
            {
                Log("配置文件无法解析，拒绝覆盖原文件。请先备份并修复 config.json，再重新启动。");
                return;
            }
            Cfg draft=cfg.Snapshot();
            if(!ApplyCredentialSettings(draft,txtHost.Text.Trim(),txtAc.Text.Trim(),txtAccount.Text.Trim(),txtCarrier.Text.Trim(),
                txtPassword.Text,SelectedAdapter(),Portal.EncryptPassword))
            {
                Log("密码加密失败，原配置未改变；请重试");
                return;
            }
            draft.Set("watch.intervalSec",(int)numInterval.Value*60);
            draft.Set("auto.enabled",chkAuto.Checked);
            draft.Set("auto.startWithWindows",chkStartup.Checked);
            draft.Set("hotspot.auto",chkHotspot.Checked);
            draft.Set("portal.allowInsecureHttp", chkInsecureHttp.Checked);
            draft.Remove("password");
            draft.SetList("schedule.times",TimesList());
            draft.Set("schedule.enabled",chkSched.Checked);
            if(!draft.Save())
            {
                Log("配置写入失败，原配置未改变；请检查目录写入权限");
                return;
            }
            cfg=draft;
            modernOutages.Clear();
            Log("配置已保存");
        }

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

        readonly HashSet<string> modernOutages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static bool HoldAutomaticAuthentication(Cfg cfg, bool userRequested)
        {
            return !userRequested && cfg.GetBool("auto.manualHold",false);
        }

        void ModernAutoTick(Adapter a, bool userRequested = false)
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
            if(userRequested) modernOutages.Remove(id);
            bool used = modernOutages.Contains(id);
            RunWork(userRequested ? "正在检测并尝试校园网认证…" : null, token =>
            {
                var st = Portal.GetState(snapshot, a, token);
                string note = null;
                bool attempted = false;
                bool allowed = Portal.AllowedCampusAdapter(snapshot, a, token);
                if (Portal.CanAutoAttempt(st, used) && allowed)
                {
                    attempted = true;
                    bool ready;
                    note = Portal.ModernLogin(snapshot, a, out ready, true, token);
                    st = Portal.GetState(snapshot, a, token);
                }
                else if (userRequested && !allowed) note = "请选择并保存校园网卡，或先连接配置中的校园 Wi-Fi。";
                return Tuple.Create(st, note, attempted);
            }, value =>
            {
                var st = value.Item1;
                bool up = Portal.CanShareHotspot(st);
                if (up) modernOutages.Remove(id);
                else if (value.Item3) modernOutages.Add(id);
                if (value.Item2 != null) Log(value.Item2);
                ApplyState(st, a);
                UpdateHotspot(a, up && chkHotspot.Checked);
            });
        }

        void AutoTick()
        {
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
            if(!chkSched.Checked) return;
            string key=ScheduleKey(DateTime.Now,TimesList(),lastFireKey,busy);
            if(key==null) return;
            lastFireKey=key;
            FireScheduled();
        }

        void FireScheduled() { ModernAutoTick(SelectedAdapter()); }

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
                    if (t == null) { Log("无法创建快捷方式：WScript.Shell 不可用"); chkStartup.Checked = false; return; }
                    object sh = Activator.CreateInstance(t);
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                        null, sh, new object[] { link });
                    Type sct = sc.GetType();
                    sct.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { Application.ExecutablePath });
                    sct.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { Application.StartupPath });
                    sct.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { "NCWU 校园网自动认证" });
                    sct.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                    Log("已加入开机自启");
                }
                else
                {
                    if (File.Exists(link)) File.Delete(link);
                    Log("已取消开机自启");
                }
                cfg.Set("auto.startWithWindows", on);
                SaveSettings();
            }
            catch (Exception ex)
            {
                Log("开机自启设置失败：" + ex.Message);
            }
        }

        // ---------- 移动热点 ----------

        string lastHotspotState = "";
        bool hotspotBusy;

        void EnsureHotspot()
        {
            UpdateHotspot(SelectedAdapter(), true);
        }

        async void UpdateHotspot(Adapter a, bool start)
        {
            if (a == null || hotspotBusy || IsDisposed || !IsHandleCreated || lifetime.IsCancellationRequested || !cfg.CanSave || !Portal.SupportsPortal(cfg)) return;
            string script = Path.Combine(Application.StartupPath,"hotspot.ps1");
            if(!File.Exists(script)) return;
            Cfg snapshot = cfg.Snapshot();
            hotspotBusy = true;
            try
            {
                CancellationToken token = lifetime.Token;
                var answer = await Task.Run(delegate
                {
                    if (!Portal.AllowedCampusAdapter(snapshot, a, token))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    if (start && !Portal.CanShareHotspot(Portal.GetState(snapshot, a, token)))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                    return RunTool(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                        "\" -Action " + (start ? "on" : "status") + " -InterfaceIndex " + a.Index.ToString(CultureInfo.InvariantCulture), token);
                }, token);
                if (answer == null || IsDisposed || !IsHandleCreated || answer.Exit == -4) return;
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
                lastHotspotState=state;
            }
            catch(Exception error) { if (!IsDisposed && IsHandleCreated) Log("热点检查失败：" + error.GetType().Name); }
            finally {hotspotBusy=false;}
        }

        internal static Portal.ChildResult RunTool(string exe, string arguments, CancellationToken cancellationToken = default(CancellationToken))
        {
            return Portal.RunChild(exe, arguments, 22000, cancellationToken);
        }

        // ---------- 网卡 / 状态 ----------

        bool rebuildingAdapters;
        string lastReportedNetwork = "";

        public void RefreshAdapters()
        {
            string preferred=SelectedAdapter()==null?cfg.Get("interface","auto"):SelectedAdapter().Name;
            adapters=Portal.GetAdapters();
            rebuildingAdapters=true;
            try {
                cmbAdapter.Items.Clear();
                foreach(var a in adapters) cmbAdapter.Items.Add(a);
                cmbAdapter.SelectedIndex=Portal.PreferredIndex(adapters,preferred);
            }
            finally { rebuildingAdapters=false; }
        }

        Adapter SelectedAdapter(){return cmbAdapter.SelectedItem as Adapter;}

        public void RefreshStatus()
        {
            Adapter a=SelectedAdapter();
            if(a==null)
            {
                lblStatus.Text="未找到网卡";
                lblStatus.ForeColor=Color.Gray;
                lblDetail.Text="请确认已连接校园网";
                return;
            }
            Cfg snapshot=cfg.Snapshot();
            RunWork(null, token => Portal.GetState(snapshot, a, token), st =>
            {
                ApplyState(st,a);
                if (snapshot.Get("interface","auto")=="auto" && !a.Wireless)
                    lblDetail.Text += " · 请保存目标网卡";
                UpdateHotspot(a,false);
            });
        }


        void ApplyState(PortalState st, Adapter a)
        {
            switch (st.State)
            {
                case "online":
                    lblStatus.Text = "● 已认证，外网可用";
                    lblStatus.ForeColor = Color.SeaGreen;
                    break;
                case "limited":
                    lblStatus.Text = "● 已认证，外网探测未通过";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
                case "internet_only":
                    lblStatus.Text = "● 外网可用，校园认证未确认";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
                case "offline":
                    lblStatus.Text = "● 未认证";
                    lblStatus.ForeColor = Color.Firebrick;
                    break;
                default:
                    lblStatus.Text = "● 状态未知";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
            }
            lblDetail.Text = a.Name + " · " + a.Ip + "  ·  " + st.Detail;
            string displayKey=(a.Id ?? a.Name) + "|" + st.State + "|" + st.Detail;
            if(lastReportedNetwork!=displayKey)
            {
                lastReportedNetwork=displayKey;
                Log("状态：" + st.State + "（" + st.Detail + "）");
            }
        }

        // ---------- 动作 ----------

        void OpenPortalInBrowser()
        {
            Adapter a=SelectedAdapter();
            if(a==null){Log("没有可用网卡");return;}
            const string host=Portal.DefaultHost;
            if(!Portal.SupportsPortal(cfg)){Log("此工具没有适配该门户，请使用学校提供的浏览器入口。");return;}
            RunWork("正在找当前网卡的校园认证页…", token => Portal.CampusRedirect(host, a, token), landing =>
            {
                if(String.IsNullOrEmpty(landing)){Log("未找到当前网卡的真实登录跳转，没有提交凭据");return;}
                var info=new System.Diagnostics.ProcessStartInfo(landing);
                info.UseShellExecute=true;
                System.Diagnostics.Process.Start(info);
            });
        }

    }

    // ---------------------------------------------------------------- 入口
}
