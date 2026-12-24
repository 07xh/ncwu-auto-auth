// NCWU 校园网自动认证 — Apple 风格圆角浅色玻璃界面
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
        Cfg cfg;
        List<Adapter> adapters = new List<Adapter>();
        System.Windows.Forms.Timer tmrAuto = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer tmrSched = new System.Windows.Forms.Timer();
        System.Windows.Forms.Timer uiAnim = new System.Windows.Forms.Timer();
        bool busy;
        bool loading;
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        string lastFireKey = "";
        string logPath = "";

        ComboBox cmbAdapter = new ComboBox();
        Label lblStatus = new Label();
        Label lblDetail = new Label();
        Label lblPolicySummary = new Label();
        Label lblPwdHint = new Label();
        StatusBadgeIcon statusBadge = new StatusBadgeIcon();

        PillButton btnRefresh = new PillButton();
        PillButton btnLogin = new PillButton();
        PillButton btnAuthenticate = new PillButton();
        PillButton btnTest = new PillButton();
        PillButton btnContext = new PillButton();
        PillButton btnSave = new PillButton();
        PillButton btnForget = new PillButton();
        PillButton btnAddTime = new PillButton();
        PillButton btnDelTime = new PillButton();
        PillButton btnCopyLog = new PillButton();
        PillButton btnClearLog = new PillButton();
        PillButton btnGoAuto = new PillButton();
        PillButton btnRevert = new PillButton();
        PillButton btnSaveBar = new PillButton();

        AppleInputBox hostBox = new AppleInputBox(false);
        AppleInputBox acBox = new AppleInputBox(false);
        AppleInputBox accountBox = new AppleInputBox(false);
        AppleInputBox carrierBox = new AppleInputBox(false);
        AppleInputBox passwordBox = new AppleInputBox(true);
        AppleInputBox timeInputBox = new AppleInputBox(false);

        TextBox txtHost;
        TextBox txtAc;
        TextBox txtAccount;
        TextBox txtCarrier;
        TextBox txtPassword;
        TextBox txtTime;

        AppleToggle chkSched = new AppleToggle();
        ListBox lstTimes = new ListBox();

        AppleToggle chkAuto = new AppleToggle();
        NumericUpDown numInterval = new NumericUpDown();
        AppleToggle chkStartup = new AppleToggle();
        AppleToggle chkHotspot = new AppleToggle();
        AppleToggle chkInsecureHttp = new AppleToggle();

        AppleSegmentedBar logFilterBar = new AppleSegmentedBar(new string[] { "全部", "成功", "提示", "异常" });
        AppleSegmentedBar priorityBar = new AppleSegmentedBar(new string[] { "有线优先", "无线优先" });
        AppleLogView logView = new AppleLogView();

        Panel pageOverview, pageAutomation, pageSettings;
        Label lblPageTitle;
        AppleNavButton navOverview, navAutomation, navSettings;
        Panel trayDotPanel;
        Label lblTrayState;
        Label lblTraySub;
        GlassCard saveBar;
        GlassCard httpWarnCard;
        ToastBanner toast = new ToastBanner();
        Panel sidebarPanel;

        readonly NotifyIcon tray = new NotifyIcon();
        Icon currentTrayIcon;

        int currentPage;
        bool settingsDirty;
        bool hasSavedPassword;
        long toastHideAt;
        long authFlashUntil;
        long copyFlashUntil;
        long saveFlashUntil;
        string savedHost = Portal.DefaultHost;
        string savedAc = "";
        string savedAccount = "";
        string savedCarrier = "";
        bool savedHttp;
        float spinAngle;
        string currentNetState = "unknown";

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && tray != null && tray.Icon != null)
            {
                StopUiAnim();
                tray.Visible = true;
                Hide();
            }
            PositionToast();
        }

        void RestoreWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            tray.Visible = false;
            CheckNetwork(false, false);
            EnsureUiAnim();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { lifetime.Cancel(); } catch (ObjectDisposedException) { }
            StopRecovery();
            uiAnim.Stop();
            uiAnim.Dispose();
            pulse.Dispose();
            tmrAuto.Stop(); tmrSched.Stop();
            tmrAuto.Dispose(); tmrSched.Dispose();
            tray.Visible = false;
            var menu = tray.ContextMenuStrip;
            tray.ContextMenuStrip = null;
            tray.Dispose();
            if (currentTrayIcon != null) { currentTrayIcon.Dispose(); currentTrayIcon = null; }
            if (menu != null) menu.Dispose();
            try { lifetime.Dispose(); } catch (ObjectDisposedException) { }
            base.OnFormClosed(e);
        }

        public MainForm(bool silent = false, Cfg offlineConfig = null)
        {
            logPath = Path.Combine(Application.StartupPath, "campus-auth.log");
            cfg = offlineConfig ?? Cfg.Load(Path.Combine(Application.StartupPath, "config.json"));

            txtHost = hostBox.Inner;
            txtAc = acBox.Inner;
            txtAccount = accountBox.Inner;
            txtCarrier = carrierBox.Inner;
            txtPassword = passwordBox.Inner;
            txtTime = timeInputBox.Inner;

            UpdateTrayIcon("unknown");
            tray.Text = "NCWU 校园网自动认证";
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开", null, delegate { RestoreWindow(); });
            AddTrayCommands(menu);
            menu.Items.Add("退出", null, delegate { Close(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { RestoreWindow(); };

            BuildUi();
            uiAnim.Interval = 24;
            uiAnim.Tick += UiAnimTick;

            KeyPreview = true;
            KeyDown += MainFormKeyDown;

            if (silent) WindowState = FormWindowState.Minimized;
            Shown += delegate
            {
                LoadConfigToUi();
                if (!cfg.CanSave)
                    Log("配置文件读取失败（" + cfg.LoadError + "），已禁用自动认证和配置保存。请先备份并修复 config.json，再重新启动。");
                if (silent) { StopUiAnim(); tray.Visible = true; Hide(); }
                StartRecovery();
            };
        }

        void MainFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && !(ActiveControl is TextBox))
            {
                if (e.KeyCode == Keys.D1) { ShowPage(0); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.D2) { ShowPage(1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.D3) { ShowPage(2); e.SuppressKeyPress = true; }
            }
        }

        void UpdateTrayIcon(string state)
        {
            try
            {
                Icon next = UiTheme.CreateTrayIcon(state);
                Icon prev = currentTrayIcon;
                tray.Icon = next;
                currentTrayIcon = next;
                if (prev != null) prev.Dispose();
            }
            catch
            {
                if (tray.Icon == null) tray.Icon = SystemIcons.Application;
            }
        }

        void EnsureUiAnim()
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return;
            if (!uiAnim.Enabled) uiAnim.Start();
        }

        void StopUiAnim()
        {
            if (uiAnim.Enabled) uiAnim.Stop();
        }

        void UiAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized)
            {
                StopUiAnim();
                return;
            }

            bool active = false;
            float speed = 0.24f;

            AppleToggle[] toggles = new AppleToggle[] { chkAuto, chkStartup, chkHotspot, chkSched, chkInsecureHttp };
            for (int i = 0; i < toggles.Length; i++)
            {
                float target = toggles[i].TargetProgress;
                float diff = target - toggles[i].ThumbProgress;
                if (Math.Abs(diff) > 0.01f) { toggles[i].ThumbProgress += diff * speed; active = true; }
                else if (toggles[i].ThumbProgress != target) toggles[i].ThumbProgress = target;
            }

            AppleSegmentedBar[] segs = new AppleSegmentedBar[] { logFilterBar, priorityBar };
            for (int i = 0; i < segs.Length; i++)
            {
                float target = segs[i].SelectedIndex;
                float diff = target - segs[i].ThumbPosition;
                if (Math.Abs(diff) > 0.01f) { segs[i].ThumbPosition += diff * 0.28f; active = true; }
                else if (segs[i].ThumbPosition != target) segs[i].ThumbPosition = target;
            }

            PillButton[] btns = new PillButton[] {
                btnRefresh, btnLogin, btnAuthenticate, btnTest, btnContext, btnSave,
                btnForget, btnAddTime, btnDelTime, btnCopyLog, btnClearLog, btnGoAuto, btnRevert, btnSaveBar
            };
            for (int i = 0; i < btns.Length; i++)
            {
                float target = btns[i].IsHovered ? 1f : 0f;
                float diff = target - btns[i].HoverProgress;
                if (Math.Abs(diff) > 0.02f) { btns[i].HoverProgress += diff * 0.28f; active = true; }
                else if (btns[i].HoverProgress != target) btns[i].HoverProgress = target;
            }

            if (busy || statusBadge.State == "busy")
            {
                spinAngle = (spinAngle + 14f) % 360f;
                btnAuthenticate.SpinAngle = spinAngle;
                statusBadge.SpinAngle = spinAngle;
                active = true;
            }

            long now = clock.ElapsedMilliseconds;
            if (authFlashUntil > 0)
            {
                if (now >= authFlashUntil)
                {
                    authFlashUntil = 0;
                    btnAuthenticate.ButtonStyle = PillButtonStyle.Primary;
                    btnAuthenticate.Text = busy ? "认证中…" : "立即认证";
                }
                else active = true;
            }
            if (copyFlashUntil > 0)
            {
                if (now >= copyFlashUntil)
                {
                    copyFlashUntil = 0;
                    btnCopyLog.ButtonStyle = PillButtonStyle.Quiet;
                    btnCopyLog.Text = "复制";
                }
                else active = true;
            }
            if (saveFlashUntil > 0)
            {
                if (now >= saveFlashUntil)
                {
                    saveFlashUntil = 0;
                    btnSave.ButtonStyle = PillButtonStyle.Primary;
                    btnSave.Text = "保存设置";
                }
                else active = true;
            }
            if (toast.Visible)
            {
                if (now >= toastHideAt) toast.Visible = false;
                else active = true;
            }

            if (!active) StopUiAnim();
        }

        void ShowToast(string level, string text)
        {
            if (!Visible || WindowState == FormWindowState.Minimized || IsDisposed) return;
            toast.Configure(level, text);
            PositionToast();
            toast.Visible = true;
            toast.BringToFront();
            toastHideAt = clock.ElapsedMilliseconds + 2600;
            EnsureUiAnim();
        }

        static int S(int px) { return UiTheme.S(px); }
        static float Sf(float px) { return UiTheme.Sf(px); }
        static Size SizeS(int w, int h) { return UiTheme.SizeS(w, h); }
        static Point PointS(int x, int y) { return UiTheme.PointS(x, y); }

        void PositionToast()
        {
            if (toast == null) return;
            int areaLeft = sidebarPanel == null ? 0 : sidebarPanel.Width;
            int areaW = Math.Max(S(200), ClientSize.Width - areaLeft);
            toast.Location = new Point(areaLeft + (areaW - toast.Width) / 2, S(16));
        }

        void BuildUi()
        {
            SuspendLayout();
            DoubleBuffered = true;
            Text = "NCWU 校园网自动认证";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = SizeS(960, 672);
            MinimumSize = SizeS(860, 610);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            BackColor = UiTheme.AppBg;
            Font = UiTheme.MakeFont(9F, FontStyle.Regular);

            var workArea = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.AppBg };
            Controls.Add(workArea);

            sidebarPanel = new Panel { Dock = DockStyle.Left, Width = S(224), BackColor = UiTheme.SidebarBg };
            sidebarPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.CardBorder, Sf(1f)))
                    e.Graphics.DrawLine(pen, sidebarPanel.Width - 1, 0, sidebarPanel.Width - 1, sidebarPanel.Height);
            };
            Controls.Add(sidebarPanel);

            var brandGlyph = new Panel { Location = PointS(18, 22), Size = SizeS(34, 34), BackColor = UiTheme.SidebarBg };
            brandGlyph.Paint += delegate(object s, PaintEventArgs e)
            {
                UiTheme.UseQuality(e.Graphics);
                using (var path = UiTheme.RoundRect(new RectangleF(0.5f, 0.5f, brandGlyph.Width - 2f, brandGlyph.Height - 2f), Sf(9f)))
                using (var bg = new SolidBrush(Color.White))
                using (var border = new Pen(UiTheme.CardBorder, Sf(1f)))
                {
                    e.Graphics.FillPath(bg, path);
                    e.Graphics.DrawPath(border, path);
                }
                UiTheme.DrawWifiGlyph(e.Graphics, new RectangleF(Sf(7f), Sf(7f), Sf(20f), Sf(19f)), UiTheme.Blue, Sf(2.0f));
            };
            sidebarPanel.Controls.Add(brandGlyph);

            sidebarPanel.Controls.Add(new Label
            {
                Text = "校园网络",
                Location = PointS(62, 19),
                Size = SizeS(146, 22),
                ForeColor = UiTheme.Ink,
                BackColor = UiTheme.SidebarBg,
                Font = UiTheme.MakeFont(10.5F, FontStyle.Bold)
            });
            sidebarPanel.Controls.Add(new Label
            {
                Text = "华北水利水电大学",
                Location = PointS(62, 41),
                Size = SizeS(146, 18),
                ForeColor = UiTheme.InkMuted,
                BackColor = UiTheme.SidebarBg,
                Font = UiTheme.MakeFont(8F, FontStyle.Regular)
            });

            navOverview = new AppleNavButton { Text = "网络", IconKind = 0, Location = PointS(12, 82), Size = SizeS(200, 36) };
            navAutomation = new AppleNavButton { Text = "自动化", IconKind = 1, Location = PointS(12, 122), Size = SizeS(200, 36) };
            navSettings = new AppleNavButton { Text = "设置", IconKind = 2, Location = PointS(12, 162), Size = SizeS(200, 36) };
            navOverview.Click += delegate { ShowPage(0); };
            navAutomation.Click += delegate { ShowPage(1); };
            navSettings.Click += delegate { ShowPage(2); };
            sidebarPanel.Controls.Add(navOverview);
            sidebarPanel.Controls.Add(navAutomation);
            sidebarPanel.Controls.Add(navSettings);

            var trayCard = new GlassCard { CornerRadius = 12f, Size = SizeS(200, 56), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            trayCard.Location = new Point(S(12), sidebarPanel.Height - S(72));
            trayDotPanel = new Panel { Location = PointS(12, 24), Size = SizeS(8, 8), BackColor = UiTheme.CardBg };
            trayDotPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                UiTheme.UseQuality(e.Graphics);
                Color dot = UiTheme.InkMuted;
                if (currentNetState == "online") dot = UiTheme.Green;
                else if (currentNetState == "offline") dot = UiTheme.Red;
                else if (currentNetState == "limited" || currentNetState == "internet_only") dot = UiTheme.Amber;
                else if (currentNetState == "busy") dot = UiTheme.Blue;
                using (var b = new SolidBrush(dot)) e.Graphics.FillEllipse(b, 0, 0, trayDotPanel.Width - 1, trayDotPanel.Height - 1);
            };
            lblTrayState = new Label
            {
                Text = "等待检测",
                Location = PointS(28, 10),
                Size = SizeS(160, 19),
                ForeColor = UiTheme.Ink,
                BackColor = UiTheme.CardBg,
                Font = UiTheme.MakeFont(8.5F, FontStyle.Bold),
                AutoEllipsis = true
            };
            lblTraySub = new Label
            {
                Text = "托盘静默运行中",
                Location = PointS(28, 30),
                Size = SizeS(160, 18),
                ForeColor = UiTheme.InkMuted,
                BackColor = UiTheme.CardBg,
                Font = UiTheme.MakeFont(7.8F, FontStyle.Regular)
            };
            trayCard.Controls.Add(trayDotPanel);
            trayCard.Controls.Add(lblTrayState);
            trayCard.Controls.Add(lblTraySub);
            sidebarPanel.Controls.Add(trayCard);
            sidebarPanel.Resize += delegate { trayCard.Location = new Point(S(12), Math.Max(S(220), sidebarPanel.ClientSize.Height - S(72))); };

            var header = new Panel { Dock = DockStyle.Top, Height = S(68), BackColor = UiTheme.AppBg };
            lblPageTitle = new Label
            {
                Text = "网络",
                Location = PointS(28, 20),
                Size = SizeS(260, 34),
                ForeColor = UiTheme.Ink,
                BackColor = UiTheme.AppBg,
                Font = UiTheme.MakeFont(15.5F, FontStyle.Bold)
            };
            btnContext.Text = "暂停 30 分钟";
            btnContext.ButtonStyle = PillButtonStyle.Secondary;
            btnContext.Size = SizeS(124, 32);
            btnContext.Click += ContextActionClick;
            header.Controls.Add(lblPageTitle);
            header.Controls.Add(btnContext);
            header.Resize += delegate
            {
                btnContext.Location = new Point(Math.Max(S(28), header.ClientSize.Width - btnContext.Width - S(28)), S(20));
            };
            workArea.Controls.Add(header);

            var pageHost = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.AppBg };
            workArea.Controls.Add(pageHost);
            pageHost.BringToFront();

            pageOverview = BuildOverviewPage();
            pageAutomation = BuildAutomationPage();
            pageSettings = BuildSettingsPage();
            pageOverview.Dock = DockStyle.Fill;
            pageAutomation.Dock = DockStyle.Fill;
            pageSettings.Dock = DockStyle.Fill;
            pageHost.Controls.Add(pageOverview);
            pageHost.Controls.Add(pageAutomation);
            pageHost.Controls.Add(pageSettings);

            Controls.Add(toast);
            toast.BringToFront();

            WireControlEvents();
            ShowPage(0);
            ResumeLayout(true);
            PositionToast();
        }

        void WireControlEvents()
        {
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.FlatStyle = FlatStyle.System;
            cmbAdapter.Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            cmbAdapter.SelectedIndexChanged += delegate
            {
                if (rebuildingAdapters || loading) return;
                preferredName = SelectedAdapter() == null ? null : SelectedAdapter().Name;
                generation++;
                RefreshStatus();
            };

            btnRefresh.Text = "刷新";
            btnRefresh.ButtonStyle = PillButtonStyle.Quiet;
            btnRefresh.Size = SizeS(62, 32);
            btnRefresh.Click += delegate { CheckNetwork(false, false); ShowToast("info", "正在刷新网卡"); };

            btnAuthenticate.Text = "立即认证";
            btnAuthenticate.ButtonStyle = PillButtonStyle.Primary;
            btnAuthenticate.Size = SizeS(102, 32);
            btnAuthenticate.Click += delegate { CheckNetwork(true, false); };

            btnTest.Text = "检测";
            btnTest.ButtonStyle = PillButtonStyle.Secondary;
            btnTest.Size = SizeS(68, 32);
            btnTest.Click += delegate { CheckNetwork(false, false); };

            btnLogin.Text = "打开认证页";
            btnLogin.ButtonStyle = PillButtonStyle.Quiet;
            btnLogin.Size = SizeS(96, 32);
            btnLogin.Click += delegate { OpenPortalInBrowser(); };

            btnGoAuto.Text = "调整";
            btnGoAuto.ButtonStyle = PillButtonStyle.Quiet;
            btnGoAuto.Size = SizeS(62, 30);
            btnGoAuto.Click += delegate { ShowPage(1); };

            btnCopyLog.Text = "复制";
            btnCopyLog.ButtonStyle = PillButtonStyle.Quiet;
            btnCopyLog.Size = SizeS(68, 28);
            btnCopyLog.Click += delegate
            {
                string text = logView.ExportText();
                if (!String.IsNullOrEmpty(text))
                {
                    try { Clipboard.SetText(text); } catch { }
                    btnCopyLog.ButtonStyle = PillButtonStyle.Success;
                    btnCopyLog.Text = "已复制";
                    copyFlashUntil = clock.ElapsedMilliseconds + 1400;
                    ShowToast("success", "已复制运行记录");
                }
            };

            btnClearLog.Text = "清空";
            btnClearLog.ButtonStyle = PillButtonStyle.Quiet;
            btnClearLog.Size = SizeS(58, 28);
            btnClearLog.Click += delegate { logView.ClearAll(); ShowToast("info", "已清空界面记录"); };

            logFilterBar.SelectedIndexChanged += delegate
            {
                string[] levels = new string[] { "all", "success", "warn", "error" };
                logView.SetFilter(levels[logFilterBar.SelectedIndex]);
                EnsureUiAnim();
            };

            chkAuto.CheckedChanged += delegate
            {
                if (loading) return;
                var draft = cfg.Snapshot();
                draft.Set("auto.enabled", chkAuto.Checked);
                if (chkAuto.Checked) draft.Set("auto.manualHold", false);
                if (!CommitSettings(draft)) return;
                autoRevision++;
                ApplyAutoMode(false);
                UpdatePolicySummary();
                ShowToast(chkAuto.Checked ? "success" : "info", chkAuto.Checked ? "已开启自动保活" : "已关闭自动保活");
                EnsureUiAnim();
                if (chkAuto.Checked) QueueRecovery(1);
                else retryAt = 0;
            };

            numInterval.Minimum = 30;
            numInterval.Maximum = 86400;
            numInterval.Value = 300;
            numInterval.Size = SizeS(92, 28);
            numInterval.Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            numInterval.BorderStyle = BorderStyle.FixedSingle;
            numInterval.ValueChanged += delegate
            {
                if (loading) return;
                var draft = cfg.Snapshot();
                draft.Set("watch.intervalSec", (int)numInterval.Value);
                if (CommitSettings(draft))
                {
                    ApplyAutoMode(true);
                    UpdatePolicySummary();
                }
            };

            priorityBar.SelectedIndexChanged += delegate
            {
                if (loading) return;
                ChoosePriority(priorityBar.SelectedIndex == 1);
                EnsureUiAnim();
            };

            chkStartup.CheckedChanged += delegate
            {
                if (!loading) { ApplyStartup(chkStartup.Checked); EnsureUiAnim(); }
            };

            chkHotspot.CheckedChanged += delegate
            {
                if (loading) return;
                var draft = cfg.Snapshot();
                draft.Set("hotspot.auto", chkHotspot.Checked);
                if (!CommitSettings(draft)) return;
                hotspotVersion++;
                hotspotStarted = null;
                UpdatePolicySummary();
                ShowToast("info", chkHotspot.Checked ? "已开启热点联动" : "已关闭热点联动");
                EnsureUiAnim();
                if (chkHotspot.Checked) EnsureHotspot();
            };

            chkSched.CheckedChanged += delegate
            {
                if (!loading)
                {
                    ApplySchedule(true);
                    UpdatePolicySummary();
                    EnsureUiAnim();
                }
            };

            txtTime.Text = "07:00";
            txtTime.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTime(); }
            };
            lstTimes.DoubleClick += delegate { DelTime(); };

            btnAddTime.Text = "添加";
            btnAddTime.ButtonStyle = PillButtonStyle.Secondary;
            btnAddTime.Size = SizeS(68, 30);
            btnAddTime.Click += delegate { AddTime(); };

            btnDelTime.Text = "删除所选";
            btnDelTime.ButtonStyle = PillButtonStyle.Quiet;
            btnDelTime.Size = SizeS(84, 30);
            btnDelTime.Click += delegate { DelTime(); };

            txtHost.TextChanged += delegate { if (!loading) SyncDirty(); };
            txtAc.TextChanged += delegate { if (!loading) SyncDirty(); };
            txtAccount.TextChanged += delegate { if (!loading) SyncDirty(); };
            txtCarrier.TextChanged += delegate { if (!loading) SyncDirty(); };
            txtPassword.TextChanged += delegate { if (!loading) SyncDirty(); };

            chkInsecureHttp.CheckedChanged += delegate
            {
                if (httpWarnCard != null) httpWarnCard.Visible = chkInsecureHttp.Checked;
                if (!loading) { SyncDirty(); EnsureUiAnim(); }
            };

            btnSave.Text = "保存设置";
            btnSave.ButtonStyle = PillButtonStyle.Primary;
            btnSave.Size = SizeS(106, 32);
            btnSave.Click += delegate { SaveConfigUi(); };

            btnSaveBar.Text = "保存";
            btnSaveBar.ButtonStyle = PillButtonStyle.Primary;
            btnSaveBar.Size = SizeS(74, 28);
            btnSaveBar.Click += delegate { SaveConfigUi(); };

            btnRevert.Text = "还原";
            btnRevert.ButtonStyle = PillButtonStyle.Quiet;
            btnRevert.Size = SizeS(62, 28);
            btnRevert.Click += delegate
            {
                loading = true;
                try
                {
                    txtHost.Text = savedHost;
                    txtAc.Text = savedAc;
                    txtAccount.Text = savedAccount;
                    txtCarrier.Text = savedCarrier;
                    txtPassword.Clear();
                    chkInsecureHttp.Checked = savedHttp;
                    chkInsecureHttp.Snap();
                    if (httpWarnCard != null) httpWarnCard.Visible = savedHttp;
                }
                finally { loading = false; }
                SyncDirty();
                ShowToast("info", "已还原更改");
            };

            btnForget.Text = "删除已存密码";
            btnForget.ButtonStyle = PillButtonStyle.DangerText;
            btnForget.Size = SizeS(118, 32);
            btnForget.Click += delegate
            {
                if (busy) return;
                if (AppleDialog.Show(this, "删除已存密码", "删除本地 DPAPI 加密保存的密码后，下次认证需重新输入。是否继续？", "删除", true, false) != DialogResult.Yes)
                    return;
                var draft = cfg.Snapshot();
                SettingsService.Forget(draft);
                if (CommitSettings(draft))
                {
                    txtPassword.Clear();
                    hasSavedPassword = false;
                    UpdatePwdHint();
                    SyncDirty();
                    Log("已删除本地保存的密码");
                    ShowToast("warn", "已删除本地保存的密码");
                }
            };

            PillButton[] hoverButtons = new PillButton[] {
                btnRefresh, btnLogin, btnAuthenticate, btnTest, btnContext, btnSave,
                btnForget, btnAddTime, btnDelTime, btnCopyLog, btnClearLog, btnGoAuto, btnRevert, btnSaveBar
            };
            for (int i = 0; i < hoverButtons.Length; i++)
                hoverButtons[i].HoverChanged += delegate { EnsureUiAnim(); };

            tmrAuto.Tick += delegate { AutoTick(); };
            tmrSched.Tick += delegate { ScheduleTick(); };
        }

        void ContextActionClick(object sender, EventArgs e)
        {
            if (currentPage == 0)
            {
                pauseUntil = Paused ? 0 : clock.ElapsedMilliseconds + 1800000;
                autoRevision++; scheduleRevision++;
                pulse.Interval = 1000;
                Log(Paused ? "自动保活和定时连接已暂停 30 分钟" : "已恢复自动连接");
                ShowToast(Paused ? "warn" : "success", Paused ? "已暂停 30 分钟" : "已恢复自动连接");
                SyncContextButton();
                UpdatePolicySummary();
                if (!Paused) QueueRecovery(1);
            }
            else if (currentPage == 1)
            {
                CheckNetwork(false, false);
                ShowToast("info", "正在检测连接");
            }
            else if (currentPage == 2 && settingsDirty)
            {
                SaveConfigUi();
            }
        }

        void SyncContextButton()
        {
            if (currentPage == 0)
            {
                btnContext.Enabled = true;
                if (Paused) { btnContext.ButtonStyle = PillButtonStyle.Paused; btnContext.Text = "恢复自动连接"; }
                else { btnContext.ButtonStyle = PillButtonStyle.Secondary; btnContext.Text = "暂停 30 分钟"; }
            }
            else if (currentPage == 1)
            {
                btnContext.Enabled = !busy;
                btnContext.ButtonStyle = PillButtonStyle.Secondary;
                btnContext.Text = busy ? "检测中…" : "立即检测";
            }
            else
            {
                btnContext.Enabled = settingsDirty && !busy;
                btnContext.ButtonStyle = settingsDirty ? PillButtonStyle.Primary : PillButtonStyle.Secondary;
                btnContext.Text = settingsDirty ? "保存更改" : "已保存";
            }
        }

        Panel BuildOverviewPage()
        {
            var page = new Panel { BackColor = UiTheme.AppBg, AutoScroll = true };
            var heroCard = new GlassCard { Location = PointS(28, 6), Size = SizeS(680, 214) };
            statusBadge.Location = PointS(20, 22);
            lblStatus.Text = "正在读取网络状态…";
            lblStatus.Location = PointS(78, 20);
            lblStatus.Size = SizeS(300, 26);
            lblStatus.ForeColor = UiTheme.Ink;
            lblStatus.BackColor = UiTheme.CardBg;
            lblStatus.Font = UiTheme.MakeFont(12.5F, FontStyle.Bold);
            lblStatus.AutoEllipsis = true;
            lblDetail.Text = "选择要检测的校园网物理网卡";
            lblDetail.Location = PointS(78, 48);
            lblDetail.Size = SizeS(320, 22);
            lblDetail.ForeColor = UiTheme.InkSecondary;
            lblDetail.BackColor = UiTheme.CardBg;
            lblDetail.Font = UiTheme.MakeFont(8.8F, FontStyle.Regular);
            lblDetail.AutoEllipsis = true;
            heroCard.Controls.Add(statusBadge);
            heroCard.Controls.Add(lblStatus);
            heroCard.Controls.Add(lblDetail);
            heroCard.Controls.Add(btnAuthenticate);
            heroCard.Controls.Add(btnTest);
            heroCard.Controls.Add(btnLogin);

            var sep1 = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = PointS(16, 86) };
            heroCard.Controls.Add(sep1);
            heroCard.Controls.Add(new Label { Text = "网络适配器", Location = PointS(20, 100), Size = SizeS(180, 22), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
            heroCard.Controls.Add(new Label { Text = "仅检测并认证当前选中的物理网卡", Location = PointS(20, 122), Size = SizeS(260, 20), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.2F, FontStyle.Regular) });
            heroCard.Controls.Add(cmbAdapter);
            heroCard.Controls.Add(btnRefresh);

            var sep2 = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = PointS(16, 152) };
            heroCard.Controls.Add(sep2);
            heroCard.Controls.Add(new Label { Text = "当前策略", Location = PointS(20, 162), Size = SizeS(140, 22), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
            lblPolicySummary.Text = "自动保活 · 定时连接 · 热点联动";
            lblPolicySummary.Location = PointS(20, 184);
            lblPolicySummary.Size = SizeS(520, 20);
            lblPolicySummary.ForeColor = UiTheme.InkMuted;
            lblPolicySummary.BackColor = UiTheme.CardBg;
            lblPolicySummary.Font = UiTheme.MakeFont(8.2F, FontStyle.Regular);
            lblPolicySummary.AutoEllipsis = true;
            heroCard.Controls.Add(lblPolicySummary);
            heroCard.Controls.Add(btnGoAuto);
            page.Controls.Add(heroCard);

            var lblLogTitle = new Label { Text = "运行记录", Location = PointS(32, 236), Size = SizeS(160, 22), ForeColor = UiTheme.InkSecondary, BackColor = UiTheme.AppBg, Font = UiTheme.MakeFont(9F, FontStyle.Bold) };
            page.Controls.Add(lblLogTitle);
            var logCard = new GlassCard { Location = PointS(28, 262), Size = SizeS(680, 290) };
            logFilterBar.Location = PointS(16, 12);
            logFilterBar.Size = SizeS(224, 30);
            logCard.Controls.Add(logFilterBar);
            logCard.Controls.Add(btnCopyLog);
            logCard.Controls.Add(btnClearLog);
            var logSep = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = PointS(0, 52) };
            logCard.Controls.Add(logSep);
            logView.Location = new Point(1, S(53));
            logView.Size = SizeS(678, 230);
            logCard.Controls.Add(logView);
            page.Controls.Add(logCard);

            Action layout = delegate
            {
                int w = Math.Max(S(460), Math.Min(S(980), page.ClientSize.Width - S(56)));
                heroCard.Width = w; sep1.Width = w - S(32); sep2.Width = w - S(32);
                btnLogin.Location = new Point(w - btnLogin.Width - S(16), S(26));
                btnTest.Location = new Point(btnLogin.Left - btnTest.Width - S(8), S(26));
                btnAuthenticate.Location = new Point(btnTest.Left - btnAuthenticate.Width - S(8), S(26));
                lblStatus.Width = Math.Max(S(140), btnAuthenticate.Left - S(90));
                lblDetail.Width = Math.Max(S(160), btnAuthenticate.Left - S(90));
                btnRefresh.Location = new Point(w - btnRefresh.Width - S(16), S(106));
                cmbAdapter.Width = Math.Min(S(340), Math.Max(S(180), w - S(360)));
                cmbAdapter.Location = new Point(btnRefresh.Left - cmbAdapter.Width - S(8), S(108));
                btnGoAuto.Location = new Point(w - btnGoAuto.Width - S(16), S(168));
                lblPolicySummary.Width = Math.Max(S(200), btnGoAuto.Left - S(32));
                logCard.Width = w;
                logCard.Height = Math.Max(S(180), page.ClientSize.Height - S(286));
                logSep.Width = w;
                btnClearLog.Location = new Point(w - btnClearLog.Width - S(16), S(13));
                btnCopyLog.Location = new Point(btnClearLog.Left - btnCopyLog.Width - S(6), S(13));
                logView.Size = new Size(w - 2, Math.Max(S(100), logCard.Height - S(60)));
            };
            page.Resize += delegate { layout(); };
            layout();
            return page;
        }

        Panel BuildAutomationPage()
        {
            var page = new Panel { BackColor = UiTheme.AppBg, AutoScroll = true };
            int rowH = S(58);
            var autoCard = new GlassCard { Location = PointS(28, 6), Size = new Size(S(680), rowH * 5 + S(4)) };
            var rows = new Tuple<string, string, Control>[] {
                Tuple.Create("自动保活", "按设定间隔检查连接，异常时退避重试", (Control)chkAuto),
                Tuple.Create("检查间隔（秒）", "支持 30 至 86400 秒", (Control)numInterval),
                Tuple.Create("选卡优先级", "未手动锁定网卡时的自动选择顺序", (Control)priorityBar),
                Tuple.Create("随 Windows 启动", "登录后静默驻留系统托盘", (Control)chkStartup),
                Tuple.Create("认证后开启移动热点", "确认认证与外网通过后才会调用 hotspot.ps1", (Control)chkHotspot)
            };
            priorityBar.Size = SizeS(168, 30);
            List<Panel> seps = new List<Panel>();
            for (int i = 0; i < rows.Length; i++)
            {
                int y = i * rowH;
                autoCard.Controls.Add(new Label { Text = rows[i].Item1, Location = new Point(S(20), y + S(10)), Size = SizeS(280, 21), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
                autoCard.Controls.Add(new Label { Text = rows[i].Item2, Location = new Point(S(20), y + S(32)), Size = SizeS(360, 19), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.2F, FontStyle.Regular) });
                autoCard.Controls.Add(rows[i].Item3);
                if (i < rows.Length - 1)
                {
                    var s = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = new Point(S(16), y + rowH - 1) };
                    seps.Add(s); autoCard.Controls.Add(s);
                }
            }
            page.Controls.Add(autoCard);

            int schedTitleY = autoCard.Bottom + S(18);
            page.Controls.Add(new Label { Text = "定时连接", Location = new Point(S(32), schedTitleY), Size = SizeS(140, 22), ForeColor = UiTheme.InkSecondary, BackColor = UiTheme.AppBg, Font = UiTheme.MakeFont(9F, FontStyle.Bold) });
            var schedCard = new GlassCard { Location = new Point(S(28), schedTitleY + S(26)), Size = SizeS(680, 206) };
            schedCard.Controls.Add(new Label { Text = "启用每日定时检测", Location = PointS(20, 11), Size = SizeS(240, 21), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
            schedCard.Controls.Add(new Label { Text = "输入 HH:mm 按回车添加，双击列表项可删除", Location = PointS(20, 33), Size = SizeS(340, 19), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.2F, FontStyle.Regular) });
            schedCard.Controls.Add(chkSched);
            var schedSep = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = PointS(16, 58) };
            schedCard.Controls.Add(schedSep);
            lstTimes.BorderStyle = BorderStyle.FixedSingle; lstTimes.BackColor = UiTheme.CardSoft; lstTimes.ForeColor = UiTheme.Ink; lstTimes.Font = UiTheme.MakeFont(9F, FontStyle.Regular); lstTimes.IntegralHeight = false; lstTimes.Location = PointS(20, 74); lstTimes.Size = SizeS(220, 114);
            schedCard.Controls.Add(lstTimes);
            timeInputBox.Size = SizeS(96, 30); timeInputBox.Location = PointS(256, 74);
            schedCard.Controls.Add(timeInputBox);
            btnAddTime.Location = PointS(362, 74); schedCard.Controls.Add(btnAddTime);
            btnDelTime.Location = PointS(256, 116); schedCard.Controls.Add(btnDelTime);
            page.Controls.Add(schedCard);

            var footnote = new Label { Text = "仅在本机运行，不修改系统代理、DNS 或路由。若门户包含验证码或未知表单，会交由浏览器处理。", Location = new Point(S(32), schedCard.Bottom + S(14)), Size = SizeS(660, 22), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.AppBg, Font = UiTheme.MakeFont(8.2F, FontStyle.Regular) };
            page.Controls.Add(footnote);

            Action layout = delegate
            {
                int w = Math.Max(S(460), Math.Min(S(980), page.ClientSize.Width - S(56)));
                autoCard.Width = w;
                foreach (var s in seps) s.Width = w - S(32);
                for (int i = 0; i < rows.Length; i++) { Control c = rows[i].Item3; c.Location = new Point(w - c.Width - S(20), i * rowH + (rowH - c.Height) / 2); }
                schedCard.Width = w; schedSep.Width = w - S(32);
                chkSched.Location = new Point(w - chkSched.Width - S(20), S(17));
                footnote.Width = w - S(8);
            };
            page.Resize += delegate { layout(); };
            layout();
            return page;
        }

        Panel BuildSettingsPage()
        {
            var page = new Panel { BackColor = UiTheme.AppBg, AutoScroll = true };
            int rowH = S(58);
            var cfgCard = new GlassCard { Location = PointS(28, 6), Size = new Size(S(680), rowH * 5 + S(58)) };
            var fields = new Tuple<string, string, Control>[] {
                Tuple.Create("门户地址", "默认校园网 Dr.COM 门户", (Control)hostBox),
                Tuple.Create("AC 地址", "可选参数", (Control)acBox),
                Tuple.Create("账号", "校园网学号或账号", (Control)accountBox),
                Tuple.Create("运营商后缀", "例如 @cmcc / @unicom", (Control)carrierBox),
                Tuple.Create("密码", "", (Control)passwordBox)
            };
            List<Panel> seps = new List<Panel>();
            for (int i = 0; i < fields.Length; i++)
            {
                int y = i * rowH;
                cfgCard.Controls.Add(new Label { Text = fields[i].Item1, Location = new Point(S(20), y + S(10)), Size = SizeS(200, 21), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
                if (i < fields.Length - 1)
                    cfgCard.Controls.Add(new Label { Text = fields[i].Item2, Location = new Point(S(20), y + S(32)), Size = SizeS(280, 19), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.1F, FontStyle.Regular) });
                else
                {
                    lblPwdHint.Location = new Point(S(20), y + S(32)); lblPwdHint.Size = SizeS(300, 19); lblPwdHint.BackColor = UiTheme.CardBg; lblPwdHint.Font = UiTheme.MakeFont(8.1F, FontStyle.Regular);
                    cfgCard.Controls.Add(lblPwdHint);
                }
                fields[i].Item3.Size = SizeS(260, 32);
                cfgCard.Controls.Add(fields[i].Item3);
                var s = new Panel { BackColor = UiTheme.Hairline, Height = 1, Location = new Point(S(16), y + rowH - 1) };
                seps.Add(s); cfgCard.Controls.Add(s);
            }
            int btnY = rowH * 5 + S(13);
            btnForget.Location = new Point(S(16), btnY);
            cfgCard.Controls.Add(btnForget);
            cfgCard.Controls.Add(btnSave);
            page.Controls.Add(cfgCard);

            saveBar = new GlassCard { CornerRadius = 12f, Location = new Point(S(28), cfgCard.Bottom + S(12)), Size = SizeS(680, 50), Visible = false };
            saveBar.Controls.Add(new Label { Text = "认证参数有未保存更改", Location = PointS(18, 15), Size = SizeS(260, 21), ForeColor = UiTheme.InkSecondary, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.8F, FontStyle.Regular) });
            saveBar.Controls.Add(btnRevert);
            saveBar.Controls.Add(btnSaveBar);
            page.Controls.Add(saveBar);

            int secTitleY = saveBar.Bottom + S(14);
            page.Controls.Add(new Label { Text = "传输安全", Location = new Point(S(32), secTitleY), Size = SizeS(140, 22), ForeColor = UiTheme.InkSecondary, BackColor = UiTheme.AppBg, Font = UiTheme.MakeFont(9F, FontStyle.Bold) });
            var secCard = new GlassCard { Location = new Point(S(28), secTitleY + S(26)), Size = SizeS(680, 62) };
            secCard.Controls.Add(new Label { Text = "允许 HTTP 明文提交密码", Location = PointS(20, 11), Size = SizeS(280, 21), ForeColor = UiTheme.Ink, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(9.2F, FontStyle.Bold) });
            secCard.Controls.Add(new Label { Text = "默认关闭；旧版校园网门户不提供链路加密", Location = PointS(20, 34), Size = SizeS(380, 19), ForeColor = UiTheme.InkMuted, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.1F, FontStyle.Regular) });
            secCard.Controls.Add(chkInsecureHttp);
            page.Controls.Add(secCard);

            httpWarnCard = new GlassCard { CornerRadius = 12f, Location = new Point(S(28), secCard.Bottom + S(10)), Size = SizeS(680, 50), Visible = false };
            var lblWarn = new Label { Text = "已开启 HTTP 明文传输：密码可能暴露给同一网络中的观察者或门户日志，仅在可信网络启用。", Location = PointS(16, 15), Size = SizeS(640, 21), ForeColor = UiTheme.AmberInk, BackColor = UiTheme.CardBg, Font = UiTheme.MakeFont(8.2F, FontStyle.Regular), AutoEllipsis = true };
            httpWarnCard.Controls.Add(lblWarn);
            page.Controls.Add(httpWarnCard);

            Action layout = delegate
            {
                int w = Math.Max(S(460), Math.Min(S(980), page.ClientSize.Width - S(56)));
                cfgCard.Width = w;
                foreach (var s in seps) s.Width = w - S(32);
                for (int i = 0; i < fields.Length; i++) fields[i].Item3.Location = new Point(w - fields[i].Item3.Width - S(20), i * rowH + (rowH - fields[i].Item3.Height) / 2);
                btnSave.Location = new Point(w - btnSave.Width - S(20), btnY);
                saveBar.Width = w;
                btnSaveBar.Location = new Point(w - btnSaveBar.Width - S(14), S(11));
                btnRevert.Location = new Point(btnSaveBar.Left - btnRevert.Width - S(6), S(11));
                secCard.Width = w;
                chkInsecureHttp.Location = new Point(w - chkInsecureHttp.Width - S(20), (secCard.Height - chkInsecureHttp.Height) / 2);
                httpWarnCard.Width = w;
                lblWarn.Width = w - S(32);
            };
            page.Resize += delegate { layout(); };
            layout();
            return page;
        }

        void ShowPage(int page)
        {
            if (pageOverview == null) return;
            currentPage = page;
            pageOverview.Visible = page == 0;
            pageAutomation.Visible = page == 1;
            pageSettings.Visible = page == 2;
            lblPageTitle.Text = page == 0 ? "网络" : page == 1 ? "自动化" : "设置";
            navOverview.IsSelected = page == 0; navOverview.Invalidate();
            navAutomation.IsSelected = page == 1; navAutomation.Invalidate();
            navSettings.IsSelected = page == 2; navSettings.Invalidate();
            SyncContextButton();
        }

        void UpdatePolicySummary()
        {
            string autoPart = Paused ? "自动连接已暂停 30 分钟" : (chkAuto.Checked ? ("自动保活每 " + numInterval.Value + " 秒") : "自动保活已关闭");
            string schedPart = !chkSched.Checked ? "定时已关闭" : (lstTimes.Items.Count == 0 ? "未设定时" : ("定时 " + lstTimes.Items.Count + " 项"));
            string hsPart = chkHotspot.Checked ? "热点联动已开" : "热点联动已关";
            lblPolicySummary.Text = autoPart + " · " + schedPart + " · " + hsPart;
        }

        void UpdatePwdHint()
        {
            if (hasSavedPassword) { lblPwdHint.Text = "已通过 DPAPI 加密保存，留空保留原值"; lblPwdHint.ForeColor = UiTheme.GreenInk; }
            else { lblPwdHint.Text = "未保存密码，请输入后保存"; lblPwdHint.ForeColor = UiTheme.InkMuted; }
        }

        void SyncDirty()
        {
            bool dirty =
                txtHost.Text.Trim() != savedHost || txtAc.Text.Trim() != savedAc ||
                txtAccount.Text.Trim() != savedAccount || txtCarrier.Text.Trim() != savedCarrier ||
                txtPassword.Text.Length > 0 || chkInsecureHttp.Checked != savedHttp;
            settingsDirty = dirty;
            if (saveBar != null) saveBar.Visible = dirty;
            if (navSettings != null) { navSettings.ShowDot = dirty; navSettings.Invalidate(); }
            SyncContextButton();
        }

        void Log(string msg)
        {
            string time = DateTime.Now.ToString("HH:mm:ss");
            string level = "info";
            if (msg.Contains("失败") || msg.Contains("异常") || msg.Contains("拒绝") || msg.Contains("错误")) level = "error";
            else if (msg.Contains("警告") || msg.Contains("暂停") || msg.Contains("未确认") || msg.Contains("不对") || msg.Contains("删除") || msg.Contains("旧版明文")) level = "warn";
            else if (msg.Contains("已保存") || msg.Contains("成功") || msg.Contains("已开启") || msg.Contains("online") || msg.Contains("已添加") || msg.Contains("已恢复") || msg.Contains("已加入")) level = "success";
            logView.Append(time, level, msg);

            string line = time + "  " + msg;
            try
            {
                var fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 512 * 1024)
                {
                    string previous = logPath + ".1.log";
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(logPath, previous);
                }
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

        bool CommitSettings(Cfg draft)
        {
            if (SettingsService.Commit(ref cfg, draft)) return true;
            Log("保存失败，已恢复上次保存的自动化设置。请检查配置与目录权限。");
            ShowToast("error", "保存失败，已恢复原设置");
            loading = true;
            try
            {
                chkAuto.Checked = cfg.GetBool("auto.enabled", false); chkAuto.Snap();
                chkHotspot.Checked = cfg.GetBool("hotspot.auto", false); chkHotspot.Snap();
                chkSched.Checked = cfg.GetBool("schedule.enabled", false); chkSched.Snap();
                numInterval.Value = Math.Max(numInterval.Minimum, Math.Min(numInterval.Maximum, cfg.GetInt("watch.intervalSec", 300)));
                lstTimes.Items.Clear();
                foreach (string time in cfg.GetList("schedule.times")) lstTimes.Items.Add(time);
            }
            finally { loading = false; }
            return false;
        }

        void SetBusy(bool b, string what)
        {
            busy = b;
            cmbAdapter.Enabled = btnSave.Enabled = !b;
            btnLogin.Enabled = !b;
            btnAuthenticate.Enabled = !b;
            btnRefresh.Enabled = !b;
            btnTest.Enabled = !b;
            btnAuthenticate.IsLoading = b;
            if (b)
            {
                btnAuthenticate.Text = "认证中…";
                statusBadge.State = "busy";
                currentNetState = "busy";
                trayDotPanel.Invalidate();
                EnsureUiAnim();
            }
            else if (authFlashUntil == 0) btnAuthenticate.Text = "立即认证";
            SyncContextButton();
            if (what != null) Log(what);
        }

        void LoadConfigToUi()
        {
            loading = true;
            savedHost = cfg.Get("portal.host", Portal.DefaultHost);
            savedAc = cfg.Get("portal.acIp", "");
            savedAccount = cfg.Get("account", "");
            savedCarrier = cfg.Get("carrier", "");
            savedHttp = cfg.GetBool("portal.allowInsecureHttp", false);

            txtHost.Text = savedHost;
            txtAc.Text = savedAc;
            txtAccount.Text = savedAccount;
            txtCarrier.Text = savedCarrier;
            txtPassword.Clear();
            hasSavedPassword = !String.IsNullOrEmpty(cfg.Get("passwordEncC", "")) || !String.IsNullOrEmpty(cfg.Get("passwordEnc", ""));
            UpdatePwdHint();

            numInterval.Value = Math.Max(numInterval.Minimum, Math.Min(numInterval.Maximum, cfg.GetInt("watch.intervalSec", 300)));
            chkAuto.Checked = cfg.GetBool("auto.enabled", false); chkAuto.Snap();
            chkStartup.Checked = StartupExists(); chkStartup.Snap();
            chkHotspot.Checked = cfg.GetBool("hotspot.auto", false); chkHotspot.Snap();
            chkInsecureHttp.Checked = savedHttp; chkInsecureHttp.Snap();
            if (httpWarnCard != null) httpWarnCard.Visible = savedHttp;
            priorityBar.SelectedIndex = cfg.GetBool("auto.preferWireless", false) ? 1 : 0; priorityBar.Snap();
            if (Portal.HasLegacyPlaintextPassword(cfg))
                Log("检测到旧版明文密码配置：程序不会读取该密码。请重新输入密码并保存，以 DPAPI 方式重新加密。");

            lstTimes.Items.Clear();
            foreach (string t in cfg.GetList("schedule.times"))
                if (!lstTimes.Items.Contains(t)) lstTimes.Items.Add(t);
            chkSched.Checked = cfg.GetBool("schedule.enabled", false); chkSched.Snap();
            loading = false;

            SyncDirty();
            UpdatePolicySummary();
            ApplyAutoMode(true);
            ApplySchedule(false);
        }

        internal static bool ApplyCredentialSettings(Cfg draft, string host, string ac, string account, string carrier,
            string password, Adapter selected, Func<Cfg, string, bool> encrypt)
        {
            if (!String.IsNullOrEmpty(password) && !encrypt(draft, password)) return false;
            draft.Set("portal.host", String.IsNullOrWhiteSpace(host) ? Portal.DefaultHost : host);
            draft.Set("portal.acIp", ac);
            draft.Set("account", account);
            draft.Set("carrier", carrier);
            if (selected != null && !selected.Wireless) draft.Set("interface", selected.Name);
            return true;
        }

        void SaveConfigUi()
        {
            if (!cfg.CanSave)
            {
                Log("配置文件无法解析，拒绝覆盖原文件。请先备份并修复 config.json，再重新启动。");
                ShowToast("error", "配置无效，拒绝覆盖");
                return;
            }
            Cfg draft = cfg.Snapshot();
            if (!ApplyCredentialSettings(draft, txtHost.Text.Trim(), txtAc.Text.Trim(), txtAccount.Text.Trim(), txtCarrier.Text.Trim(),
                txtPassword.Text, SelectedAdapter(), Portal.EncryptPassword))
            {
                Log("密码加密失败，原配置未改变；请重试");
                ShowToast("error", "密码加密失败");
                return;
            }
            draft.Set("watch.intervalSec", (int)numInterval.Value);
            draft.Set("auto.enabled", chkAuto.Checked);
            draft.Set("auto.startWithWindows", chkStartup.Checked);
            draft.Set("hotspot.auto", chkHotspot.Checked);
            draft.Set("portal.allowInsecureHttp", chkInsecureHttp.Checked);
            draft.Remove("password");
            draft.SetList("schedule.times", TimesList());
            draft.Set("schedule.enabled", chkSched.Checked);
            if (!draft.Save())
            {
                Log("配置写入失败，原配置未改变；请检查目录写入权限");
                ShowToast("error", "配置写入失败");
                return;
            }
            cfg = draft;
            savedHost = cfg.Get("portal.host", Portal.DefaultHost);
            savedAc = cfg.Get("portal.acIp", "");
            savedAccount = cfg.Get("account", "");
            savedCarrier = cfg.Get("carrier", "");
            savedHttp = cfg.GetBool("portal.allowInsecureHttp", false);
            if (txtPassword.Text.Length > 0) hasSavedPassword = true;
            UpdatePwdHint();
            preferredName = SelectedAdapter() == null ? null : SelectedAdapter().Name;
            txtPassword.Clear();
            attempts.ClearUnsubmitted();
            retryAt = 0;
            SyncDirty();
            UpdatePolicySummary();

            btnSave.ButtonStyle = PillButtonStyle.Success;
            btnSave.Text = "已保存";
            saveFlashUntil = clock.ElapsedMilliseconds + 1400;
            Log("配置已保存");
            ShowToast("success", "设置已保存");
            EnsureUiAnim();
        }

        bool rebuildingAdapters;
        string lastReportedNetwork = "";

        void ApplyAdapters(List<Adapter> current)
        {
            string preferred = preferredName ?? cfg.Get("interface", "auto");
            List<Adapter> previous = adapters;
            adapters = current;
            int next = RecoveryPolicy.Select(adapters, preferred, preferredName != null, cfg.GetBool("auto.preferWireless", false));
            if (previous.Count == adapters.Count && cmbAdapter.SelectedIndex == next)
            {
                bool same = true;
                for (int i = 0; i < previous.Count; i++)
                    if (!RecoveryPolicy.Same(previous[i], adapters[i])) { same = false; break; }
                if (same) return;
            }
            generation++;
            if (!RecoveryPolicy.Same(hotspotStarted, next < 0 ? null : adapters[next])) hotspotStarted = null;
            attempts.Observe(adapters);
            if (next < 0 || attempts.Get(adapters[next]) == null) retryAt = 0;
            rebuildingAdapters = true;
            try
            {
                cmbAdapter.Items.Clear();
                foreach (var a in adapters) cmbAdapter.Items.Add(a);
                cmbAdapter.SelectedIndex = next;
            }
            finally { rebuildingAdapters = false; }
        }

        Adapter SelectedAdapter() { return cmbAdapter.SelectedItem as Adapter; }

        public void RefreshStatus()
        {
            Adapter a = SelectedAdapter();
            if (a == null)
            {
                currentNetState = "unknown";
                statusBadge.State = "unknown";
                trayDotPanel.Invalidate();
                lblStatus.Text = "未找到网卡";
                lblDetail.Text = preferredName != null ? "所选网卡已断开，请重新选择或从托盘恢复自动选择" : "请确认已连接校园网";
                lblTrayState.Text = "无可用网卡";
                UpdateTrayIcon("unknown");
                return;
            }
            int version = generation;
            Cfg snapshot = cfg.Snapshot();
            RunWork(null, token => Portal.GetState(snapshot, a, token), st =>
            {
                if (version != generation) return;
                if (Portal.CanShareHotspot(st)) attempts.Remove(a.Id ?? a.Name);
                ApplyState(st, a);
                if (snapshot.Get("interface", "auto") == "auto" && !a.Wireless)
                    lblDetail.Text += " · 请保存目标网卡";
                if (chkHotspot.Checked) UpdateHotspot(a, false);
            });
        }

        void ApplyState(PortalState st, Adapter a)
        {
            currentNetState = st.State ?? "unknown";
            statusBadge.State = currentNetState;
            trayDotPanel.Invalidate();
            UpdateTrayIcon(currentNetState);

            switch (currentNetState)
            {
                case "online":
                    lblStatus.Text = "已认证，外网可用";
                    lblTrayState.Text = "已联网";
                    if (authFlashUntil == 0 && !busy)
                    {
                        btnAuthenticate.ButtonStyle = PillButtonStyle.Success;
                        btnAuthenticate.Text = "已认证";
                        authFlashUntil = clock.ElapsedMilliseconds + 1400;
                        EnsureUiAnim();
                    }
                    break;
                case "limited":
                    lblStatus.Text = "已认证，外网探测未通过";
                    lblTrayState.Text = "外网受限";
                    break;
                case "internet_only":
                    lblStatus.Text = "外网可用，校园认证未确认";
                    lblTrayState.Text = "认证未确认";
                    break;
                case "offline":
                    lblStatus.Text = "未认证";
                    lblTrayState.Text = "未认证";
                    break;
                default:
                    lblStatus.Text = "状态未知";
                    lblTrayState.Text = "状态未知";
                    break;
            }
            lblDetail.Text = a.Name + " · " + a.Ip + " · " + st.Detail;
            string displayKey = (a.Id ?? a.Name) + "|" + st.State + "|" + st.Detail;
            if (lastReportedNetwork != displayKey)
            {
                lastReportedNetwork = displayKey;
                PublishState(st.State);
                Log("状态：" + st.State + "（" + st.Detail + "）");
            }
        }

        void OpenPortalInBrowser()
        {
            Adapter a = SelectedAdapter();
            if (a == null) { Log("没有可用网卡"); ShowToast("warn", "没有可用网卡"); return; }
            const string host = Portal.DefaultHost;
            if (!Portal.SupportsPortal(cfg)) { Log("此工具没有适配该门户，请使用学校提供的浏览器入口。"); ShowToast("warn", "未适配当前门户"); return; }
            int version = generation;
            RunWork("正在找当前网卡的校园认证页…", token => Portal.CampusRedirect(host, a, token), landing =>
            {
                if (version != generation) return;
                if (String.IsNullOrEmpty(landing)) { Log("未找到当前网卡的真实登录跳转，没有提交凭据"); ShowToast("warn", "未找到登录跳转地址"); return; }
                var info = new System.Diagnostics.ProcessStartInfo(landing);
                info.UseShellExecute = true;
                using (System.Diagnostics.Process.Start(info)) { }
            });
        }
    }
}
