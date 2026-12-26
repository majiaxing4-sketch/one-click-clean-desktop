using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace OneClickClean
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--plan") return Cli.RunPlan(args);
            if (args.Length > 0 && args[0] == "--selftest") return Cli.RunSelfTest(args);
            if (args.Length > 0 && args[0] == "--ui-list-preview")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Process me = Process.GetCurrentProcess();
                ScanResult sc = Scanner.Scan(me.SessionId, me.Id, KeepList.Load());
                var lf = new TargetListForm(sc.Targets);
                if (args.Length > 1) lf.PreviewShotPath = args[1];
                Application.Run(lf);
                return 0;
            }
            if (args.Length > 0 && args[0] == "--ui-preview")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var pf = new MainForm();
                if (args.Length > 1 && args[1] == "done") pf.PreviewDone = true;
                if (args.Length > 2) pf.PreviewShotPath = args[2];
                Application.Run(pf);
                return 0;
            }

            if (!IsAdministrator())
            {
                try
                {
                    var psi = new ProcessStartInfo();
                    psi.FileName = Application.ExecutablePath;
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WorkingDirectory = AppPaths.BaseDir;
                    if (args.Length > 0)
                    {
                        var sb = new StringBuilder();
                        foreach (string a in args)
                        {
                            if (sb.Length > 0) sb.Append(' ');
                            sb.Append('"').Append(a.Replace("\"", "\\\"")).Append('"');
                        }
                        psi.Arguments = sb.ToString();
                    }
                    Process.Start(psi);
                    return 0;
                }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode != 1223)
                    {
                        MessageBox.Show("没有拿到管理员权限，程序没有启动。\n\n" + ex.Message,
                            "一键回到开机桌面", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return 1;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\OneClickClean.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("「一键回到开机桌面」已经打开着了。", "一键回到开机桌面",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            return 0;
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly Color PageBg = Color.FromArgb(244, 246, 251);
        private static readonly Color Ink = Color.FromArgb(15, 23, 42);
        private static readonly Color Muted = Color.FromArgb(100, 116, 139);
        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        private static readonly Color AccentDown = Color.FromArgb(30, 64, 175);
        private static readonly Color CardLine = Color.FromArgb(226, 232, 240);

        private Label _eyebrow;
        private Label _title;
        private Label _subtitle;
        private Panel _card;
        private Label _statNumber;
        private Label _statUnit;
        private Label _statDetail;
        private RoundedButton _action;
        private CheckBox _chkExplorer;
        private Label _footnote;
        private LinkLabel _linkList;
        private LinkLabel _linkKeep;
        private LinkLabel _linkLog;

        private ScanResult _scan;
        private bool _busy;
        private string _lastLogPath = "";
        internal bool PreviewDone { get; set; }
        internal string PreviewShotPath { get; set; }

        public MainForm()
        {
            Text = "一键回到开机桌面";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(600, 520);
            BackColor = PageBg;
            Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUi();

            Shown += delegate
            {
                if (!IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    ReloadScan();
                    if (PreviewDone) ShowPreviewDone();
                    if (!string.IsNullOrEmpty(PreviewShotPath)) SchedulePreviewShot();
                }));
            };
        }

        private void BuildUi()
        {
            SuspendLayout();

            var accentBar = new Panel();
            accentBar.BackColor = Accent;
            accentBar.Location = new Point(0, 0);
            accentBar.Size = new Size(600, 5);
            accentBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(accentBar);

            _eyebrow = new Label();
            _eyebrow.AutoSize = true;
            _eyebrow.Text = "桌面清理小工具";
            _eyebrow.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            _eyebrow.ForeColor = Accent;
            _eyebrow.Location = new Point(32, 22);
            Controls.Add(_eyebrow);

            _title = new Label();
            _title.AutoSize = true;
            _title.Text = "一键回到开机桌面";
            _title.Font = new Font("Microsoft YaHei UI", 24F, FontStyle.Bold);
            _title.ForeColor = Ink;
            _title.Location = new Point(30, 43);
            Controls.Add(_title);

            _subtitle = new Label();
            _subtitle.AutoSize = true;
            _subtitle.Text = "把现在开着的程序关掉，像刚开机一样干净。";
            _subtitle.Font = new Font("Microsoft YaHei UI", 10.5F);
            _subtitle.ForeColor = Muted;
            _subtitle.Location = new Point(33, 97);
            Controls.Add(_subtitle);

            _card = new Panel();
            _card.BackColor = Color.White;
            _card.Location = new Point(32, 132);
            _card.Size = new Size(536, 112);
            _card.Paint += CardPaint;
            Controls.Add(_card);

            _statNumber = new Label();
            _statNumber.AutoSize = true;
            _statNumber.Text = "…";
            _statNumber.Font = new Font("Microsoft YaHei UI", 30F, FontStyle.Bold);
            _statNumber.ForeColor = Ink;
            _statNumber.BackColor = Color.White;
            _statNumber.Location = new Point(20, 24);
            _card.Controls.Add(_statNumber);

            _statUnit = new Label();
            _statUnit.AutoSize = true;
            _statUnit.Text = "个进程可以关闭";
            _statUnit.Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Regular);
            _statUnit.ForeColor = Color.FromArgb(51, 65, 85);
            _statUnit.BackColor = Color.White;
            _statUnit.Location = new Point(100, 58);
            _card.Controls.Add(_statUnit);

            _statDetail = new Label();
            _statDetail.AutoSize = true;
            _statDetail.Text = "正在扫描当前登录会话…";
            _statDetail.Font = new Font("Microsoft YaHei UI", 9.5F);
            _statDetail.ForeColor = Muted;
            _statDetail.BackColor = Color.White;
            _statDetail.Location = new Point(22, 80);
            _card.Controls.Add(_statDetail);

            _linkList = new LinkLabel();
            _linkList.Text = "查看名单 →";
            _linkList.AutoSize = false;
            _linkList.TextAlign = ContentAlignment.MiddleRight;
            _linkList.Size = new Size(110, 22);
            _linkList.Location = new Point(406, 13);
            _linkList.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _linkList.Font = new Font("Microsoft YaHei UI", 9.5F);
            _linkList.LinkBehavior = LinkBehavior.HoverUnderline;
            _linkList.LinkColor = Accent;
            _linkList.ActiveLinkColor = AccentDown;
            _linkList.VisitedLinkColor = Accent;
            _linkList.BackColor = Color.White;
            _linkList.TabStop = false;
            _linkList.LinkClicked += delegate { ShowTargets(); };
            _card.Controls.Add(_linkList);

            _action = new RoundedButton();
            _action.Text = "一键关闭，回到干净桌面";
            _action.Font = new Font("Microsoft YaHei UI", 17.5F, FontStyle.Bold);
            _action.ForeColor = Color.White;
            _action.BackColor = Accent;
            _action.FlatStyle = FlatStyle.Flat;
            _action.FlatAppearance.BorderSize = 0;
            _action.FlatAppearance.MouseOverBackColor = AccentHover;
            _action.FlatAppearance.MouseDownBackColor = AccentDown;
            _action.UseVisualStyleBackColor = false;
            _action.Location = new Point(32, 256);
            _action.Size = new Size(536, 76);
            _action.Cursor = Cursors.Hand;
            _action.Radius = 14;
            _action.Click += OnActionClick;
            Controls.Add(_action);
            AcceptButton = _action;

            _chkExplorer = new CheckBox();
            _chkExplorer.AutoSize = true;
            _chkExplorer.Text = "同时重启桌面（资源管理器），清掉任务栏残影";
            _chkExplorer.Font = new Font("Microsoft YaHei UI", 9.5F);
            _chkExplorer.ForeColor = Color.FromArgb(51, 65, 85);
            _chkExplorer.BackColor = PageBg;
            _chkExplorer.Location = new Point(34, 342);
            _chkExplorer.Checked = true;
            _chkExplorer.UseVisualStyleBackColor = false;
            Controls.Add(_chkExplorer);

            _footnote = new Label();
            _footnote.AutoSize = true;
            _footnote.MaximumSize = new Size(536, 0);
            _footnote.Text = "有窗口的程序会先收到关闭消息；5 秒后还没退出的，会被强制结束。\n未保存的文档、表单和聊天输入框内容会丢失。\n输入法、驱动、安全组件和 Windows 核心不会动。";
            _footnote.Font = new Font("Microsoft YaHei UI", 9.2F);
            _footnote.ForeColor = Muted;
            _footnote.BackColor = PageBg;
            _footnote.Location = new Point(34, 372);
            Controls.Add(_footnote);

            _linkKeep = new LinkLabel();
            _linkKeep.Text = "编辑保留名单";
            _linkKeep.AutoSize = true;
            _linkKeep.Font = new Font("Microsoft YaHei UI", 9.3F);
            _linkKeep.LinkBehavior = LinkBehavior.HoverUnderline;
            _linkKeep.LinkColor = Accent;
            _linkKeep.ActiveLinkColor = AccentDown;
            _linkKeep.VisitedLinkColor = Accent;
            _linkKeep.BackColor = PageBg;
            _linkKeep.Location = new Point(32, 482);
            _linkKeep.TabStop = false;
            _linkKeep.LinkClicked += delegate { OpenKeepFile(); };
            Controls.Add(_linkKeep);

            _linkLog = new LinkLabel();
            _linkLog.Text = "打开日志";
            _linkLog.AutoSize = true;
            _linkLog.Font = new Font("Microsoft YaHei UI", 9.3F);
            _linkLog.LinkBehavior = LinkBehavior.HoverUnderline;
            _linkLog.LinkColor = Accent;
            _linkLog.ActiveLinkColor = AccentDown;
            _linkLog.VisitedLinkColor = Accent;
            _linkLog.BackColor = PageBg;
            _linkLog.TabStop = false;
            _linkLog.LinkClicked += delegate { OpenLog(); };
            Controls.Add(_linkLog);
            _linkLog.Location = new Point(ClientSize.Width - 32 - _linkLog.PreferredSize.Width, 482);
            _linkLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            ResumeLayout(true);
        }

        private void SchedulePreviewShot()
        {
            var shotTimer = new System.Windows.Forms.Timer();
            shotTimer.Interval = 450;
            shotTimer.Tick += delegate
            {
                shotTimer.Stop();
                try
                {
                    using (var bmp = new Bitmap(Width, Height))
                    {
                        this.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(PreviewShotPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                Close();
            };
            shotTimer.Start();
        }

        // 仅用于截图验收：造一份“完成”状态的数据，不杀任何进程。
        internal void ShowPreviewDone()
        {
            var r = new CleanResult();
            r.InitialCount = 69;
            r.InitialBytes = 69L * 108L * 1048576L;
            r.ProtectedCount = 104;
            r.ClosedCount = 69;
            r.FailedCount = 0;
            r.RequestedExplorerRestart = true;
            r.ExplorerRestarted = true;
            ShowDone(r);
            _lastLogPath = "";
        }

        private void CardPaint(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(CardLine, 1F))
                e.Graphics.DrawRectangle(pen, 0, 0, _card.Width - 1, _card.Height - 1);
        }

        private ScanResult ScanNow()
        {
            Process me = Process.GetCurrentProcess();
            return Scanner.Scan(me.SessionId, me.Id, KeepList.Load());
        }

        private void ReloadScan()
        {
            if (_busy) return;
            try
            {
                ScanResult s = ScanNow();
                _scan = s;
                ShowIdle(s);
            }
            catch (Exception ex)
            {
                _statDetail.Text = "扫描失败：" + ex.Message;
            }
        }

        private void LayoutStatUnit()
        {
            _statNumber.PerformLayout();
            _statUnit.Location = new Point(_statNumber.Right + 6,
                _statNumber.Bottom - _statUnit.PreferredHeight - 7);
        }

        private void ShowIdle(ScanResult s)
        {
            _title.Text = "一键回到开机桌面";
            _subtitle.ForeColor = Muted;
            _subtitle.Text = "把现在开着的程序关掉，像刚开机一样干净。";
            _statNumber.Text = s.Targets.Count.ToString();
            _statUnit.Text = "个进程可以关闭";
            LayoutStatUnit();
            if (s.Targets.Count > 0)
                _statDetail.Text = "约占 " + Scanner.FormatBytes(s.TargetBytes) + " 内存 · 保留 " + s.Protected.Count + " 个系统组件";
            else
                _statDetail.Text = "现在是干净状态 · 保留 " + s.Protected.Count + " 个系统组件";
            _action.Text = "一键关闭，回到干净桌面";
            _action.BackColor = Accent;
        }

        private async void OnActionClick(object sender, EventArgs e)
        {
            if (_busy) return;

            ScanResult scan;
            try { scan = ScanNow(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "扫描进程时出错：\n" + ex.Message, "一键回到开机桌面",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (scan.Targets.Count == 0)
            {
                _scan = scan;
                ShowIdle(scan);
                MessageBox.Show(this, "现在没有可关闭的程序，桌面已经是干净状态。", "一键回到开机桌面",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _scan = scan;
            ShowIdle(scan);
            string extra = _chkExplorer.Checked ? "\n\n同时会重启资源管理器，任务栏会闪一下。" : "";
            string msg = string.Format("将关闭 {0} 个进程（约占 {1} 内存）。{2}\n\n未保存的文档、表单和聊天输入框内容会丢失。\n\n确定继续吗？",
                scan.Targets.Count, Scanner.FormatBytes(scan.TargetBytes), extra);
            DialogResult answer = MessageBox.Show(this, msg, "确认清理",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            bool wantExplorer = _chkExplorer.Checked;
            _busy = true;
            _action.Enabled = false;
            _chkExplorer.Enabled = false;
            _linkList.Enabled = false;
            _linkKeep.Enabled = false;
            _linkLog.Enabled = false;
            _action.Text = "正在清理…";
            _action.BackColor = Color.FromArgb(100, 116, 139);
            _subtitle.ForeColor = Accent;
            _subtitle.Text = "正在请程序正常退出，最多等 5 秒…";
            UseWaitCursor = true;

            CleanResult result;
            try
            {
                result = await Task.Run(new Func<CleanResult>(delegate
                {
                    return Cleaner.Run(wantExplorer, new Action<string>(SetProgress));
                }));
            }
            catch (Exception ex)
            {
                result = new CleanResult();
                result.Error = ex.ToString();
                result.InitialCount = scan.Targets.Count;
                result.InitialBytes = scan.TargetBytes;
                result.ProtectedCount = scan.Protected.Count;
            }

            _busy = false;
            UseWaitCursor = false;
            _action.Enabled = true;
            _chkExplorer.Enabled = true;
            _linkList.Enabled = true;
            _linkKeep.Enabled = true;
            _linkLog.Enabled = true;
            _subtitle.ForeColor = Muted;
            _action.BackColor = Accent;

            ShowDone(result);
            try { Activate(); } catch { }
        }

        private void SetProgress(string msg)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(SetProgress), msg); } catch { }
                return;
            }
            if (_busy) _subtitle.Text = msg;
        }

        private void ShowDone(CleanResult r)
        {
            _lastLogPath = r.LogPath ?? "";
            _action.Text = "再清理一次";

            if (!string.IsNullOrEmpty(r.Error))
            {
                _title.Text = "清理中途出了错";
                _subtitle.Text = "详情已经写进日志，点下面的「打开日志」看。";
                _statNumber.Text = r.ClosedCount.ToString();
                _statUnit.Text = "个进程已关闭";
                LayoutStatUnit();
                _statDetail.Text = "出错前已经关掉这些，剩下的可以再点一次按钮重试。";
                return;
            }

            if (r.AlreadyClean)
            {
                ShowIdle(_scan ?? new ScanResult());
                _lastLogPath = r.LogPath ?? "";
                return;
            }

            _title.Text = r.ExplorerRestarted ? "清理完成，桌面已刷新" : "清理完成";
            if (r.FailedCount > 0)
                _subtitle.Text = string.Format("还有 {0} 个进程没能关掉，详情看日志。", r.FailedCount);
            else if (r.RequestedExplorerRestart && !r.ExplorerRestarted)
                _subtitle.Text = "关闭完成，但资源管理器没能重启。";
            else
                _subtitle.Text = "和刚开机时一样干净。";

            _statNumber.Text = r.ClosedCount.ToString();
            _statUnit.Text = "个进程已关闭";
            LayoutStatUnit();

            string detail = "原先占用约 " + Scanner.FormatBytes(r.InitialBytes) + " 内存 · 保留 " + r.ProtectedCount + " 个系统组件";
            if (r.ExplorerRestarted) detail += " · 桌面已刷新";
            _statDetail.Text = detail;

            try { _scan = ScanNow(); } catch { }
        }

        private void ShowTargets()
        {
            ScanResult s;
            try { s = ScanNow(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "一键回到开机桌面", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (s.Targets.Count == 0)
            {
                MessageBox.Show(this, "现在没有可关闭的进程。", "查看名单", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var f = new TargetListForm(s.Targets)) f.ShowDialog(this);
        }

        private void OpenKeepFile()
        {
            try
            {
                if (!File.Exists(AppPaths.KeepFile))
                    File.WriteAllText(AppPaths.KeepFile, DefaultKeepText, new UTF8Encoding(true));
                Process.Start(new ProcessStartInfo { FileName = AppPaths.KeepFile, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开保留名单：\n" + AppPaths.KeepFile + "\n\n" + ex.Message,
                    "一键回到开机桌面", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        internal const string DefaultKeepText =
            "# 保留名单：每行写一个进程名（不区分大小写，不用写 .exe），开头不要加 #。\r\n" +
            "# 改完保存。下次点清理按钮时生效。\r\n" +
            "# 例：不想关微信，就把下面这行开头的 # 删掉。\r\n" +
            "# Weixin\r\n" +
            "# DeepSeek Harness\r\n";

        private void OpenLog()
        {
            try
            {
                if (!string.IsNullOrEmpty(_lastLogPath) && File.Exists(_lastLogPath))
                {
                    Process.Start(new ProcessStartInfo { FileName = _lastLogPath, UseShellExecute = true });
                }
                else
                {
                    Directory.CreateDirectory(AppPaths.LogDir);
                    Process.Start(new ProcessStartInfo { FileName = AppPaths.LogDir, UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打不开日志文件夹：\n" + AppPaths.LogDir + "\n\n" + ex.Message,
                    "一键回到开机桌面", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                _subtitle.Text = "正在清理，请稍等几秒。";
                return;
            }
            base.OnFormClosing(e);
        }
    }

    internal sealed class RoundedButton : Button
    {
        private int _radius = 12;

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; UpdateShape(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateShape();
        }

        private void UpdateShape()
        {
            if (Width <= 0 || Height <= 0) return;
            using (GraphicsPath path = CreateRoundRect(new Rectangle(0, 0, Width, Height), _radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        private static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class TargetListForm : Form
    {
        internal string PreviewShotPath { get; set; }

        public TargetListForm(System.Collections.Generic.List<ProcInfo> items)
        {
            Text = string.Format("将关闭的程序 · {0} 个进程", items.Count);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(780, 470);
            MinimumSize = new Size(640, 380);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Microsoft YaHei UI", 9.5F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var list = new ListView();
            list.View = View.Details;
            list.FullRowSelect = true;
            list.GridLines = true;
            list.HideSelection = false;
            list.MultiSelect = false;
            list.Location = new Point(16, 16);
            list.Size = new Size(748, 378);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.BackColor = Color.White;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.Columns.Add("程序", 190);
            list.Columns.Add("PID", 70);
            list.Columns.Add("内存", 90);
            list.Columns.Add("窗口标题", 380);
            foreach (ProcInfo t in items)
            {
                var row = new ListViewItem(t.Name);
                row.SubItems.Add(t.Pid.ToString());
                row.SubItems.Add(Scanner.FormatBytes(t.WorkingSet));
                string title = string.IsNullOrEmpty(t.Title) ? "（后台进程）" : t.Title.Replace("\r", " ").Replace("\n", " ");
                row.SubItems.Add(title);
                list.Items.Add(row);
            }
            Controls.Add(list);

            var footer = new Label();
            footer.AutoSize = true;
            footer.Text = string.Format("共 {0} 个进程，合计 {1}。写「后台进程」的是没有可见窗口的程序。", items.Count, Scanner.FormatBytes(TotalBytes(items)));
            footer.ForeColor = Color.FromArgb(100, 116, 139);
            footer.Location = new Point(18, 410);
            Controls.Add(footer);

            var ok = new Button();
            ok.Text = "知道了";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(676, 404);
            ok.Size = new Size(92, 32);
            ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            ok.UseVisualStyleBackColor = true;
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;

            Shown += delegate
            {
                if (string.IsNullOrEmpty(PreviewShotPath)) return;
                {
                    var shotTimer = new System.Windows.Forms.Timer();
                    shotTimer.Interval = 450;
                    shotTimer.Tick += delegate
                    {
                        shotTimer.Stop();
                        try
                        {
                            using (var bmp = new Bitmap(Width, Height))
                            {
                                this.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                bmp.Save(PreviewShotPath, System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                        catch { }
                        Close();
                    };
                    shotTimer.Start();
                }
            };
        }

        private static long TotalBytes(System.Collections.Generic.List<ProcInfo> items)
        {
            long total = 0;
            foreach (ProcInfo t in items) total += t.WorkingSet;
            return total;
        }
    }
}