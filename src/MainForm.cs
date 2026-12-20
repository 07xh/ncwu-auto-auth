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
    partial class MainForm : Form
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

        Panel pageOverview, pageAutomation, pageSettings;
        Label lblPageTitle, lblPageSubtitle;
        Button navOverview, navAutomation, navSettings;
        Label lblNetworkPolicy;

        static readonly Color AppBackground = Color.FromArgb(244, 247, 251);
        static readonly Color SidebarBackground = Color.FromArgb(24, 43, 66);
        static readonly Color SidebarActive = Color.FromArgb(42, 73, 105);
        static readonly Color Primary = Color.FromArgb(35, 104, 190);
        static readonly Color PrimaryHover = Color.FromArgb(27, 88, 165);
        static readonly Color TextPrimary = Color.FromArgb(30, 45, 62);
        static readonly Color TextMuted = Color.FromArgb(101, 117, 138);
        static readonly Color BorderColor = Color.FromArgb(222, 230, 239);
        static readonly Color SurfaceSoft = Color.FromArgb(248, 250, 253);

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
            StopRecovery();
            tmrAuto.Stop(); tmrSched.Stop();
            tmrAuto.Dispose(); tmrSched.Dispose();
            tray.Visible = false;
            var menu=tray.ContextMenuStrip;
            tray.ContextMenuStrip=null;
            tray.Dispose();
            if(menu!=null) menu.Dispose();
            base.OnFormClosed(e);
        }


        public MainForm(bool silent = false)
        {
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
            if (silent) WindowState = FormWindowState.Minimized;
            Shown += delegate
            {
                LoadConfigToUi();
                if (!cfg.CanSave)
                    Log("配置文件读取失败（" + cfg.LoadError + "），已禁用自动认证和配置保存。请先备份并修复 config.json，再重新启动。");
                if (silent) { tray.Visible = true; Hide(); }
                StartRecovery();
            };

        }

        void BuildUi()
        {
            SuspendLayout();
            Text = "NCWU 校园网络";
            ClientSize = new Size(1160, 790);
            MinimumSize = new Size(980, 700);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            BackColor = AppBackground;
            AutoScaleMode = AutoScaleMode.Font;
            try { Font = new Font("Microsoft YaHei UI", 9F); } catch { }

            var shell = new Panel { Dock = DockStyle.Fill, BackColor = AppBackground };
            Controls.Add(shell);

            var workArea = new Panel { Dock = DockStyle.Fill, BackColor = AppBackground };
            shell.Controls.Add(workArea);

            var sidebar = new Panel { Dock = DockStyle.Left, Width = 212, BackColor = SidebarBackground };
            shell.Controls.Add(sidebar);

            var brand = new Panel { Dock = DockStyle.Top, Height = 116, BackColor = SidebarBackground };
            sidebar.Controls.Add(brand);
            var brandMark = new Label
            {
                Text = "NC",
                Location = new Point(20, 22),
                Size = new Size(42, 42),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.FromArgb(48, 128, 173),
                ForeColor = Color.White,
                Font = new Font(Font.FontFamily, 13F, FontStyle.Bold)
            };
            brand.Controls.Add(brandMark);
            brand.Controls.Add(new Label
            {
                Text = "校园网络",
                Location = new Point(72, 21),
                Size = new Size(124, 25),
                ForeColor = Color.White,
                Font = new Font(Font.FontFamily, 12F, FontStyle.Bold)
            });
            brand.Controls.Add(new Label
            {
                Text = "NCWU 连接管理",
                Location = new Point(72, 49),
                Size = new Size(124, 20),
                ForeColor = Color.FromArgb(174, 192, 211),
                Font = new Font(Font.FontFamily, 8.5F)
            });

            navOverview = CreateNavButton("网络概览", 132);
            navAutomation = CreateNavButton("自动化", 188);
            navSettings = CreateNavButton("认证设置", 244);
            navOverview.Click += delegate { ShowPage(0); };
            navAutomation.Click += delegate { ShowPage(1); };
            navSettings.Click += delegate { ShowPage(2); };
            sidebar.Controls.Add(navOverview);
            sidebar.Controls.Add(navAutomation);
            sidebar.Controls.Add(navSettings);

            var sideFooter = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = SidebarBackground };
            sidebar.Controls.Add(sideFooter);
            sideFooter.Controls.Add(new Label
            {
                Text = "仅管理本机校园网络连接",
                Location = new Point(20, 14),
                Size = new Size(176, 20),
                ForeColor = Color.FromArgb(151, 171, 193),
                Font = new Font(Font.FontFamily, 8F)
            });
            sideFooter.Controls.Add(new Label
            {
                Text = "个人使用 · 本地配置",
                Location = new Point(20, 34),
                Size = new Size(176, 18),
                ForeColor = Color.FromArgb(122, 146, 171),
                Font = new Font(Font.FontFamily, 7.5F)
            });

            var topbar = new Panel { Dock = DockStyle.Top, Height = 94, BackColor = Color.White };
            workArea.Controls.Add(topbar);
            lblPageTitle = new Label
            {
                Text = "网络概览",
                Location = new Point(28, 20),
                Size = new Size(560, 30),
                ForeColor = TextPrimary,
                Font = new Font(Font.FontFamily, 17F, FontStyle.Bold)
            };
            lblPageSubtitle = new Label
            {
                Text = "查看当前网卡、认证状态与运行记录",
                Location = new Point(30, 54),
                Size = new Size(650, 20),
                ForeColor = TextMuted,
                Font = new Font(Font.FontFamily, 9F)
            };
            topbar.Controls.Add(lblPageTitle);
            topbar.Controls.Add(lblPageSubtitle);
            var headerTag = new Label
            {
                Text = "华北水利水电大学",
                AutoSize = true,
                Location = new Point(0, 36),
                ForeColor = TextMuted,
                Font = new Font(Font.FontFamily, 8.5F)
            };
            topbar.Controls.Add(headerTag);
            Action alignHeaderTag = delegate
            {
                headerTag.Location = new Point(Math.Max(28, topbar.ClientSize.Width - headerTag.Width - 30), 36);
            };
            topbar.Resize += delegate { alignHeaderTag(); };
            alignHeaderTag();

            var pageHost = new Panel { Dock = DockStyle.Fill, BackColor = AppBackground };
            workArea.Controls.Add(pageHost);

            pageOverview = BuildOverviewPage();
            pageAutomation = BuildAutomationPage();
            pageSettings = BuildSettingsPage();
            pageOverview.Dock = DockStyle.Fill;
            pageAutomation.Dock = DockStyle.Fill;
            pageSettings.Dock = DockStyle.Fill;
            pageHost.Controls.Add(pageOverview);
            pageHost.Controls.Add(pageAutomation);
            pageHost.Controls.Add(pageSettings);
            ShowPage(0);

            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.FlatStyle = FlatStyle.Flat;
            cmbAdapter.Font = new Font(Font.FontFamily, 9F);
            cmbAdapter.SelectedIndexChanged += delegate {
                if (rebuildingAdapters || loading) return;
                preferredName = SelectedAdapter() == null ? null : SelectedAdapter().Name;
                generation++;
                RefreshStatus();
            };

            btnRefresh.Text = "刷新网卡";
            StyleButton(btnRefresh, false);
            btnRefresh.Click += delegate { RefreshAdapters(); RefreshStatus(); };

            lblStatus.Text = "正在读取网络状态…";
            lblStatus.Font = new Font(Font.FontFamily, 17F, FontStyle.Bold);
            lblStatus.ForeColor = TextMuted;
            lblStatus.AutoEllipsis = true;

            lblDetail.Text = "选择要检测的校园网物理网卡";
            lblDetail.ForeColor = TextMuted;
            lblDetail.Font = new Font(Font.FontFamily, 8.5F);
            lblDetail.AutoEllipsis = true;

            btnLogin.Text = "打开认证页";
            StyleButton(btnLogin, false);
            btnLogin.Click += delegate { OpenPortalInBrowser(); };

            btnAuthenticate.Text = "立即认证";
            StyleButton(btnAuthenticate, true);
            btnAuthenticate.Click += delegate { RefreshAdapters(); ModernAutoTick(SelectedAdapter(), true); };

            btnTest.Text = "检测连接";
            StyleButton(btnTest, false);
            btnTest.Click += delegate { RefreshStatus(); };

            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BorderStyle = BorderStyle.FixedSingle;
            txtLog.BackColor = SurfaceSoft;
            txtLog.ForeColor = Color.FromArgb(54, 70, 89);
            txtLog.Font = new Font("Consolas", 9F);
            txtLog.WordWrap = false;

            chkAuto.Text = "启用自动保活";
            StyleCheckBox(chkAuto);
            chkAuto.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("auto.enabled", chkAuto.Checked);
                if (chkAuto.Checked) { cfg.Set("auto.manualHold", false); attempts.Clear(); if (cfg.Get("interface", "auto") == "auto") Log("有线网需选择并保存网卡；无线需匹配校园 SSID。"); }
                SaveSettings();
                ApplyAutoMode(false);
                if (chkAuto.Checked) QueueRecovery(1);
                else recovery.Stop();
            };

            numInterval.Minimum = 1;
            numInterval.Maximum = 1440;
            numInterval.Value = 5;
            numInterval.Width = 82;
            numInterval.Font = new Font(Font.FontFamily, 9F);
            numInterval.BorderStyle = BorderStyle.FixedSingle;
            numInterval.ValueChanged += delegate { if (!loading) { cfg.Set("watch.intervalSec", (int)numInterval.Value * 60); SaveSettings(); ApplyAutoMode(false); } };

            chkStartup.Text = "随 Windows 启动";
            StyleCheckBox(chkStartup);
            chkStartup.CheckedChanged += delegate { if (!loading) ApplyStartup(chkStartup.Checked); };

            chkHotspot.Text = "认证成功后自动开启移动热点";
            StyleCheckBox(chkHotspot);
            chkHotspot.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("hotspot.auto", chkHotspot.Checked);
                SaveSettings();
                if (chkHotspot.Checked) EnsureHotspot();
            };

            chkSched.Text = "启用定时连接";
            StyleCheckBox(chkSched);
            chkSched.CheckedChanged += delegate { if (!loading) ApplySchedule(true); };

            lstTimes.BorderStyle = BorderStyle.FixedSingle;
            lstTimes.BackColor = SurfaceSoft;
            lstTimes.ForeColor = TextPrimary;
            lstTimes.Font = new Font(Font.FontFamily, 9F);
            lstTimes.IntegralHeight = false;

            txtTime.Text = "07:00";
            txtTime.BorderStyle = BorderStyle.FixedSingle;
            txtTime.Font = new Font(Font.FontFamily, 9F);

            btnAddTime.Text = "添加";
            StyleButton(btnAddTime, false);
            btnAddTime.Click += delegate { AddTime(); };

            btnDelTime.Text = "删除";
            StyleButton(btnDelTime, false);
            btnDelTime.Click += delegate { DelTime(); };

            txtHost.Text = Portal.DefaultHost;
            txtAc.Text = "";
            txtAccount.Text = "";
            txtCarrier.Text = "";
            txtPassword.UseSystemPasswordChar = true;
            StyleTextBox(txtHost);
            StyleTextBox(txtAc);
            StyleTextBox(txtAccount);
            StyleTextBox(txtCarrier);
            StyleTextBox(txtPassword);

            btnSave.Text = "保存设置";
            StyleButton(btnSave, true);
            btnSave.Click += delegate { SaveConfigUi(); };

            chkInsecureHttp.Text = "我已了解 HTTP 明文传输风险，仍允许自动提交密码";
            StyleCheckBox(chkInsecureHttp);
            chkInsecureHttp.ForeColor = Color.FromArgb(145, 75, 24);

            tmrAuto.Tick += delegate { AutoTick(); };
            tmrSched.Tick += delegate { ScheduleTick(); };
            ResumeLayout(true);
        }

        Button CreateNavButton(string text, int top)
        {
            var button = new Button
            {
                Text = text,
                Location = new Point(12, top),
                Size = new Size(188, 46),
                FlatStyle = FlatStyle.Flat,
                BackColor = SidebarBackground,
                ForeColor = Color.FromArgb(207, 219, 232),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(18, 0, 0, 0),
                Font = new Font(Font.FontFamily, 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = SidebarActive;
            button.FlatAppearance.MouseDownBackColor = SidebarActive;
            return button;
        }

        void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = BorderColor;
            button.FlatAppearance.MouseOverBackColor = primary ? PrimaryHover : Color.FromArgb(239, 244, 249);
            button.FlatAppearance.MouseDownBackColor = primary ? PrimaryHover : Color.FromArgb(231, 238, 246);
            button.BackColor = primary ? Primary : Color.White;
            button.ForeColor = primary ? Color.White : TextPrimary;
            button.Font = new Font(Font.FontFamily, 9F, FontStyle.Bold);
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
        }

        void StyleCheckBox(CheckBox checkBox)
        {
            checkBox.AutoSize = true;
            checkBox.ForeColor = TextPrimary;
            checkBox.Font = new Font(Font.FontFamily, 9F);
            checkBox.Cursor = Cursors.Hand;
        }

        void StyleTextBox(TextBox box)
        {
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = Color.White;
            box.ForeColor = TextPrimary;
            box.Font = new Font(Font.FontFamily, 9F);
        }

        Panel CreatePage()
        {
            return new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AppBackground, Padding = new Padding(18) };
        }

        TableLayoutPanel CreatePageGrid(Panel page, int[] rowHeights)
        {
            int totalHeight = 0;
            foreach (int height in rowHeights) totalHeight += height;
            var grid = new TableLayoutPanel
            {
                Location = new Point(18, 18),
                Size = new Size(Math.Max(200, page.ClientSize.Width - 36), totalHeight),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                ColumnCount = 2,
                RowCount = rowHeights.Length,
                BackColor = AppBackground,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            for (int i = 0; i < rowHeights.Length; i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeights[i]));
            }
            page.Controls.Add(grid);
            page.Resize += delegate { grid.Width = Math.Max(200, page.ClientSize.Width - 36); };
            return grid;
        }

        Panel CreateCard(TableLayoutPanel grid, int column, int row, int columnSpan,
                         string title, string description, out Panel body)
        {
            var card = new Panel
            {
                BackColor = Color.White,
                Margin = new Padding(8),
                Dock = DockStyle.Fill
            };
            card.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(BorderColor))
                    e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, card.Width - 1), Math.Max(0, card.Height - 1));
            };
            var heading = new Label
            {
                Text = title,
                Location = new Point(18, 14),
                Size = new Size(520, 24),
                ForeColor = TextPrimary,
                Font = new Font(Font.FontFamily, 10.5F, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Left
            };
            var hint = new Label
            {
                Text = description,
                Location = new Point(18, 38),
                Size = new Size(520, 18),
                ForeColor = TextMuted,
                Font = new Font(Font.FontFamily, 8F),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                AutoEllipsis = true
            };
            var cardBody = new Panel
            {
                Location = new Point(18, 66),
                Size = new Size(0, 0),
                BackColor = Color.White
            };
            body = cardBody;
            card.Controls.Add(heading);
            card.Controls.Add(hint);
            card.Controls.Add(cardBody);
            card.Resize += delegate
            {
                int innerWidth = Math.Max(80, card.ClientSize.Width - 36);
                heading.Width = innerWidth;
                hint.Width = innerWidth;
                cardBody.Location = new Point(18, 66);
                cardBody.Size = new Size(innerWidth, Math.Max(0, card.ClientSize.Height - 82));
            };
            grid.Controls.Add(card, column, row);
            if (columnSpan > 1) grid.SetColumnSpan(card, columnSpan);
            return card;
        }

        Label MakeLabel(string text, int x, int y, int width, int height, bool strong = false)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, height),
                ForeColor = strong ? TextPrimary : TextMuted,
                Font = new Font(Font.FontFamily, strong ? 9.5F : 8.5F, strong ? FontStyle.Bold : FontStyle.Regular),
                AutoEllipsis = true
            };
        }

        Label AddField(Panel parent, string label, TextBox box, int x, int y, int width)
        {
            var caption = MakeLabel(label, x, y + 5, 68, 24);
            parent.Controls.Add(caption);
            parent.Controls.Add(box);
            LayoutField(caption, box, x, y, width);
            return caption;
        }

        void LayoutField(Label caption, TextBox box, int x, int y, int width)
        {
            caption.Location = new Point(x, y + 5);
            caption.Size = new Size(68, 24);
            box.Location = new Point(x + 72, y);
            box.Size = new Size(Math.Max(90, width - 72), 28);
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        }

        Panel BuildOverviewPage()
        {
            var page = CreatePage();
            var grid = CreatePageGrid(page, new[] { 286, 320 });

            Panel networkBody;
            CreateCard(grid, 0, 0, 1, "当前连接", "选择用于校园网认证和状态检测的网络适配器", out networkBody);
            lblStatus.Location = new Point(0, 0);
            lblStatus.Size = new Size(360, 30);
            lblDetail.Location = new Point(0, 34);
            lblDetail.Size = new Size(360, 38);
            networkBody.Controls.Add(lblStatus);
            networkBody.Controls.Add(lblDetail);
            networkBody.Controls.Add(MakeLabel("网络适配器", 0, 80, 100, 22, true));
            cmbAdapter.Location = new Point(0, 105);
            cmbAdapter.Size = new Size(340, 30);
            cmbAdapter.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnRefresh.Location = new Point(348, 104);
            btnRefresh.Size = new Size(88, 30);
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            networkBody.Controls.Add(cmbAdapter);
            networkBody.Controls.Add(btnRefresh);
            networkBody.Resize += delegate
            {
                int width = Math.Max(220, networkBody.ClientSize.Width);
                lblStatus.Width = width;
                lblDetail.Width = width;
                cmbAdapter.Width = Math.Max(150, width - 96);
                btnRefresh.Location = new Point(width - 88, 104);
            };
            btnAuthenticate.Location = new Point(0, 151);
            btnAuthenticate.Size = new Size(104, 34);
            btnLogin.Location = new Point(112, 151);
            btnLogin.Size = new Size(112, 34);
            btnTest.Location = new Point(232, 151);
            btnTest.Size = new Size(104, 34);
            networkBody.Controls.Add(btnAuthenticate);
            networkBody.Controls.Add(btnLogin);
            networkBody.Controls.Add(btnTest);

            Panel policyBody;
            CreateCard(grid, 1, 0, 1, "连接策略", "状态判定与认证边界", out policyBody);
            lblNetworkPolicy = new Label
            {
                Text = "• 只检测当前选中的网卡\n\n• 认证状态以门户与公网双重结果为准\n\n• 额外验证会转交浏览器处理\n\n• 未确认认证成功，不会启动热点",
                Location = new Point(0, 0),
                Size = new Size(260, 170),
                ForeColor = TextMuted,
                Font = new Font(Font.FontFamily, 9F)
            };
            policyBody.Controls.Add(lblNetworkPolicy);
            policyBody.Resize += delegate { lblNetworkPolicy.Size = new Size(Math.Max(100, policyBody.ClientSize.Width), Math.Max(120, policyBody.ClientSize.Height)); };

            Panel logBody;
            CreateCard(grid, 0, 1, 2, "运行记录", "最近的连接检测、认证和自动化操作", out logBody);
            txtLog.Location = new Point(0, 0);
            txtLog.Size = new Size(0, 0);
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            logBody.Controls.Add(txtLog);

            return page;
        }

        Panel BuildAutomationPage()
        {
            var page = CreatePage();
            var grid = CreatePageGrid(page, new[] { 340, 166 });

            Panel autoBody;
            CreateCard(grid, 0, 0, 1, "自动保活", "按设定间隔检查连接状态", out autoBody);
            chkAuto.Location = new Point(0, 0);
            autoBody.Controls.Add(chkAuto);
            autoBody.Controls.Add(MakeLabel("检查间隔", 0, 43, 80, 24, true));
            numInterval.Location = new Point(88, 40);
            autoBody.Controls.Add(numInterval);
            autoBody.Controls.Add(MakeLabel("分钟检查一次", 180, 44, 120, 22));
            chkStartup.Location = new Point(0, 94);
            autoBody.Controls.Add(chkStartup);
            chkHotspot.Location = new Point(0, 140);
            autoBody.Controls.Add(chkHotspot);
            autoBody.Controls.Add(MakeLabel("热点启动前会重新核验所选网卡的认证与外网状态。", 0, 190, 360, 38));

            Panel scheduleBody;
            CreateCard(grid, 1, 0, 1, "定时连接", "每天在指定时间触发一次连接检测", out scheduleBody);
            chkSched.Location = new Point(0, 0);
            scheduleBody.Controls.Add(chkSched);
            lstTimes.Location = new Point(0, 34);
            lstTimes.Size = new Size(150, 130);
            lstTimes.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            scheduleBody.Controls.Add(lstTimes);
            txtTime.Location = new Point(164, 36);
            txtTime.Size = new Size(72, 28);
            scheduleBody.Controls.Add(txtTime);
            btnAddTime.Location = new Point(164, 76);
            btnAddTime.Size = new Size(72, 30);
            scheduleBody.Controls.Add(btnAddTime);
            btnDelTime.Location = new Point(164, 114);
            btnDelTime.Size = new Size(72, 30);
            scheduleBody.Controls.Add(btnDelTime);
            scheduleBody.Controls.Add(MakeLabel("格式：HH:mm", 164, 151, 100, 20));

            Panel noteBody;
            CreateCard(grid, 0, 1, 2, "运行说明", "自动化功能仅在本机运行，不会更改系统代理、DNS 或路由", out noteBody);
            noteBody.Controls.Add(new Label
            {
                Text = "自动保活、定时连接和开机自启可以分别控制。若检测到验证码、未知表单或额外授权步骤，程序不会自动提交，需在浏览器中完成。",
                Location = new Point(0, 0),
                Size = new Size(720, 54),
                ForeColor = TextMuted,
                Font = new Font(Font.FontFamily, 9F)
            });
            return page;
        }

        Panel BuildSettingsPage()
        {
            var page = CreatePage();
            var grid = CreatePageGrid(page, new[] { 238, 180 });

            Panel configBody;
            CreateCard(grid, 0, 0, 2, "认证参数", "保存本机使用的门户、账号与网卡信息", out configBody);
            Label hostLabel = AddField(configBody, "门户地址", txtHost, 0, 0, 400);
            Label acLabel = AddField(configBody, "AC 地址", txtAc, 420, 0, 400);
            Label accountLabel = AddField(configBody, "账号", txtAccount, 0, 42, 400);
            Label carrierLabel = AddField(configBody, "运营商后缀", txtCarrier, 420, 42, 400);
            Label passwordLabel = AddField(configBody, "密码", txtPassword, 0, 84, 400);
            btnSave.Size = new Size(116, 30);
            btnSave.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            configBody.Controls.Add(btnSave);
            Action layoutSettings = delegate
            {
                int gap = 18;
                int columnWidth = Math.Max(280, (configBody.ClientSize.Width - gap) / 2);
                int secondColumn = columnWidth + gap;
                LayoutField(hostLabel, txtHost, 0, 0, columnWidth);
                LayoutField(acLabel, txtAc, secondColumn, 0, columnWidth);
                LayoutField(accountLabel, txtAccount, 0, 42, columnWidth);
                LayoutField(carrierLabel, txtCarrier, secondColumn, 42, columnWidth);
                LayoutField(passwordLabel, txtPassword, 0, 84, columnWidth);
                btnSave.Location = new Point(Math.Max(0, configBody.ClientSize.Width - 116), 83);
            };
            configBody.Resize += delegate { layoutSettings(); };
            layoutSettings();

            Panel securityBody;
            CreateCard(grid, 0, 1, 2, "传输安全", "HTTP 是旧版门户当前适配的传输方式，不提供链路加密", out securityBody);
            chkInsecureHttp.Location = new Point(0, 0);
            securityBody.Controls.Add(chkInsecureHttp);
            var riskHint = new Label
            {
                Text = "默认关闭。开启后，密码可能暴露给同一网络中的观察者或门户日志。仅在确认网络可信且接受风险时启用；此选项不会加密连接。",
                Location = new Point(0, 34),
                Size = new Size(760, 48),
                ForeColor = Color.FromArgb(145, 75, 24),
                Font = new Font(Font.FontFamily, 8.5F)
            };
            securityBody.Controls.Add(riskHint);
            securityBody.Resize += delegate { riskHint.Width = Math.Max(100, securityBody.ClientSize.Width); };
            return page;
        }

        void ShowPage(int page)
        {
            if (pageOverview == null) return;
            pageOverview.Visible = page == 0;
            pageAutomation.Visible = page == 1;
            pageSettings.Visible = page == 2;
            lblPageTitle.Text = page == 0 ? "网络概览" : page == 1 ? "自动化" : "认证设置";
            lblPageSubtitle.Text = page == 0 ? "查看当前网卡、认证状态与运行记录" :
                page == 1 ? "管理自动保活、定时连接和移动热点" :
                "配置认证参数，并明确控制凭据传输风险";
            SetNavState(navOverview, page == 0);
            SetNavState(navAutomation, page == 1);
            SetNavState(navSettings, page == 2);
        }

        void SetNavState(Button button, bool active)
        {
            button.BackColor = active ? SidebarActive : SidebarBackground;
            button.ForeColor = active ? Color.White : Color.FromArgb(207, 219, 232);
            button.FlatAppearance.MouseOverBackColor = SidebarActive;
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
            cmbAdapter.Enabled = btnSave.Enabled = !b;
            btnLogin.Enabled = !b;
            btnAuthenticate.Enabled = !b;
            btnRefresh.Enabled = !b;
            btnTest.Enabled = !b;
            btnAuthenticate.Text = b ? "处理中…" : "立即认证";
            btnTest.Text = b ? "请稍候" : "检测连接";
            UseWaitCursor = b;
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
            attempts.Clear();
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
            LoginProgress prior;
            attempts.TryGetValue(id, out prior);
            bool used = !userRequested && prior != null && !prior.CanCheck(clock.ElapsedMilliseconds);
            int version = generation;
            RunWork(userRequested ? "正在检测并尝试校园网认证…" : null, token =>
            {
                var st = Portal.GetState(snapshot, a, token);
                string note = null;
                LoginProgress progress = null;
                if (Portal.CanAutoAttempt(st, used))
                {
                    if (Portal.AllowedCampusAdapter(snapshot, a, token))
                    {
                        progress = new LoginProgress { Failures = prior == null ? 0 : prior.Failures };
                        bool ready;
                        try
                        {
                            note = Portal.ModernLogin(snapshot, a, out ready, true, token, progress);
                            if (progress.Submitted) st = Portal.GetState(snapshot, a, token);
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
                if (progress != null) attempts[id] = progress;
                if (version != generation) return;
                if (up) attempts.Remove(id);
                else if (progress != null)
                {
                    int delay = progress.Backoff(clock.ElapsedMilliseconds);
                    if (delay > 0 && chkAuto.Checked && delay <= 45) QueueRecovery(delay);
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
                    object sh = Activator.CreateInstance(t);
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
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
                loading = true;
                try { chkStartup.Checked = StartupExists(); }
                finally { loading = false; }
                Log("开机自启设置失败：" + ex.GetType().Name);
            }
        }

        // ---------- 移动热点 ----------

        string lastHotspotState = "";
        bool hotspotBusy;

        void EnsureHotspot()
        {
            UpdateHotspot(SelectedAdapter(), true);
        }

        async void UpdateHotspot(Adapter a, bool start, bool justVerified = false)
        {
            if (!chkHotspot.Checked || a == null || hotspotBusy || IsDisposed || !IsHandleCreated || lifetime.IsCancellationRequested || !cfg.CanSave || !Portal.SupportsPortal(cfg)) return;
            int version = generation;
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
                    if (start && !justVerified && !Portal.CanShareHotspot(Portal.GetState(snapshot, a, token)))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    if (version != generation || !Portal.GetAdapters().Exists(x => RecoveryPolicy.Same(a,x)))
                        return new Portal.ChildResult { Exit = -5, StdOut = "", StdErr = "" };
                    string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                    return RunTool(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                        "\" -Action " + (start ? "on" : "status") + " -InterfaceIndex " + a.Index.ToString(CultureInfo.InvariantCulture), token);
                }, token);
                if (version != generation || answer == null || IsDisposed || !IsHandleCreated || answer.Exit == -4) return;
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
            string preferred = preferredName ?? cfg.Get("interface","auto");
            try { adapters = Portal.GetAdapters(); }
            catch (System.Net.NetworkInformation.NetworkInformationException) { adapters = new List<Adapter>(); }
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
                lblStatus.Text = "未找到网卡";
                lblStatus.ForeColor = TextMuted;
                lblDetail.Text="请确认已连接校园网";
                return;
            }
            int version = generation;
            Cfg snapshot=cfg.Snapshot();
            RunWork(null, token => Portal.GetState(snapshot, a, token), st =>
            {
                if (version != generation) return;
                if (Portal.CanShareHotspot(st)) attempts.Remove(a.Id ?? a.Name);
                ApplyState(st,a);
                if (snapshot.Get("interface","auto")=="auto" && !a.Wireless)
                    lblDetail.Text += " · 请保存目标网卡";
                if (chkHotspot.Checked) UpdateHotspot(a,false);
            });
        }


        void ApplyState(PortalState st, Adapter a)
        {
            switch (st.State)
            {
                case "online":
                    lblStatus.Text = "● 已认证，外网可用";
                    lblStatus.ForeColor = Color.FromArgb(21, 128, 92);
                    break;
                case "limited":
                    lblStatus.Text = "● 已认证，外网探测未通过";
                    lblStatus.ForeColor = Color.FromArgb(177, 104, 24);
                    break;
                case "internet_only":
                    lblStatus.Text = "● 外网可用，校园认证未确认";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
                case "offline":
                    lblStatus.Text = "● 未认证";
                    lblStatus.ForeColor = Color.FromArgb(180, 54, 58);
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
