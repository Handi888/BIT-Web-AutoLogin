using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BitWeb
{
    internal sealed class Settings : Form
    {
        static readonly Color Ink = Color.FromArgb(22, 43, 55);
        static readonly Color Muted = Color.FromArgb(76, 96, 109);
        static readonly Color Teal = Color.FromArgb(0, 103, 101);
        static readonly Color Alert = Color.FromArgb(157, 54, 31);
        static readonly Color Line = Color.FromArgb(181, 196, 204);
        const string Intro = "请在 Windows 中为 BIT-Web 勾选“自动连接”。\n以后登录 Windows 或重新连上该网络时，程序会自动认证。";

        readonly TextBox account = new TextBox();
        readonly TextBox password = new TextBox();
        readonly Timer timer = new Timer { Interval = 2000 };
        readonly Label badge, status, note;
        readonly Button save, check, disable;
        bool busy, enabled;
        string previous;

        internal Settings()
        {
            SuspendLayout();
            Text = "BIT-Web 自动登录";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScroll = true;
            BackColor = Color.White;
            ForeColor = Ink;
            Font = new Font("Microsoft YaHei UI", 10);
            ClientSize = new Size(492, 504);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;

            var icon = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, TabStop = false };
            using (var data = typeof(Settings).Assembly.GetManifestResourceStream("bitweb.png"))
            using (var logo = Image.FromStream(data)) icon.Image = new Bitmap(logo);
            icon.Disposed += delegate { icon.Image.Dispose(); };
            icon.SetBounds(28, 26, 46, 46);
            Controls.Add(icon);
            Caption("BIT-Web 自动登录", 85, 18, 267, 36, 17, Ink, true);
            Caption("北京理工大学 · 非官方工具", 87, 54, 267, 23, 9, Muted, false);
            badge = Caption("未启用", 369, 33, 95, 32, 9.5F, Muted, true);
            badge.TextAlign = ContentAlignment.MiddleCenter;
            badge.BackColor = Color.FromArgb(237, 242, 245);

            status = Caption("", 28, 95, 436, 72, 10, Ink, false);
            status.Padding = new Padding(13, 4, 13, 4);
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AccessibleRole = AccessibleRole.StatusBar;
            status.AutoEllipsis = true;
            Message(Intro, false);

            Caption("学号", 28, 185, 120, 24, 10, Ink, true);
            note = Caption("", 155, 185, 309, 24, 9, Muted, false);
            note.TextAlign = ContentAlignment.TopRight;
            AddField(account, "学号", 212, 0, 19);
            Caption("校园网密码", 28, 267, 135, 24, 10, Ink, true);
            AddField(password, "校园网密码", 294, 1, 257);
            password.UseSystemPasswordChar = true;

            save = ActionButton("保存并启用", 28, 354, 436, 44, 2);
            save.BackColor = Teal;
            save.ForeColor = Color.White;
            save.FlatAppearance.BorderSize = 0;
            save.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 88, 87);
            save.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 73, 72);
            save.Click += SaveClicked;
            check = ActionButton("立即检查", 326, 354, 138, 44, 3);
            check.ForeColor = Teal;
            check.Visible = false;
            check.Click += delegate {
                Run(AppControl.Check, "正在检查 BIT-Web 连接…", "已请求检查，请稍候。", false);
            };
            AcceptButton = save;

            Caption("学号和密码仅由当前 Windows 账户加密保存在本机。\n学校认证使用 HTTP，存在被监听或仿冒的风险。", 28, 418, 436, 43, 9.5F, Muted, false);
            Caption("请仅在可信的校园网环境中启用。", 28, 462, 283, 30, 9.5F, Muted, false);
            disable = ActionButton("停用并清除账户", 317, 459, 147, 32, 4);
            disable.Font = new Font(Font.FontFamily, 9);
            disable.FlatAppearance.BorderSize = 0;
            disable.ForeColor = Alert;
            disable.Visible = false;
            disable.Click += DisableClicked;

            timer.Tick += delegate { RefreshStatus(false); };
            Shown += delegate {
                // Never decrypt saved credentials just to populate the form.
                RefreshStatus(true);
                if (enabled) check.Focus(); else account.Focus();
                timer.Start();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
            ResumeLayout(true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromControl(this).WorkingArea;
            if (Height > area.Height || Width > area.Width)
            {
                Size = new Size(Math.Min(Width + SystemInformation.VerticalScrollBarWidth, area.Width),
                                Math.Min(Height, area.Height));
                CenterToScreen();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        Label Caption(string text, int x, int y, int w, int h, float pt, Color color, bool bold)
        {
            var l = new Label {
                Text = text, ForeColor = color, UseMnemonic = false,
                Font = new Font(Font.FontFamily, pt, bold ? FontStyle.Bold : FontStyle.Regular)
            };
            l.SetBounds(x, y, w, h);
            Controls.Add(l);
            return l;
        }

        Button ActionButton(string caption, int x, int y, int w, int h, int index)
        {
            var b = new Button {
                Text = caption, FlatStyle = FlatStyle.Flat, TabIndex = index,
                BackColor = Color.White, Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Line;
            b.SetBounds(x, y, w, h);
            Controls.Add(b);
            return b;
        }

        void AddField(TextBox box, string label, int y, int index, int limit)
        {
            var frame = new Panel { TabIndex = index, TabStop = false, BackColor = Color.White };
            frame.SetBounds(28, y, 436, 41);
            box.Font = new Font(Font.FontFamily, 11.5F);
            box.BorderStyle = BorderStyle.None;
            box.AccessibleName = label;
            box.ImeMode = ImeMode.Disable;
            box.MaxLength = limit;
            box.ForeColor = Ink;
            box.TabIndex = 0;
            frame.Layout += delegate {
                int inset = Math.Max(6, frame.Width / 40);
                box.SetBounds(inset, Math.Max(1, (frame.Height - box.PreferredHeight) / 2),
                              Math.Max(1, frame.Width - 2 * inset), box.PreferredHeight);
            };
            box.GotFocus += delegate { frame.Invalidate(); };
            box.LostFocus += delegate { frame.Invalidate(); };
            frame.MouseDown += delegate { box.Focus(); };
            frame.Paint += delegate(object sender, PaintEventArgs e) {
                using (var pen = new Pen(box.Focused ? Teal : Line, box.Focused ? 2 : 1))
                {
                    pen.Alignment = PenAlignment.Inset;
                    e.Graphics.DrawRectangle(pen, 0, 0, frame.Width - 1, frame.Height - 1);
                }
            };
            frame.Controls.Add(box);
            Controls.Add(frame);
        }

        void Message(string text, bool warning)
        {
            status.BackColor = warning ? Color.FromArgb(255, 242, 234) : Color.FromArgb(235, 246, 245);
            status.ForeColor = warning ? Alert : Ink;
            status.Text = text;
        }

        void RefreshStatus(bool force)
        {
            if (busy || IsDisposed) return;
            try
            {
                if (force) enabled = AppControl.Enabled;
                bool configured = Storage.HasLogin;
                bool paused = File.Exists(Storage.Pause);
                bool active = configured && enabled && !paused;
                badge.Text = paused ? "已暂停" : active ? "已启用" : "未启用";
                badge.ForeColor = paused ? Alert : active ? Teal : Muted;
                badge.BackColor = paused ? Color.FromArgb(255, 242, 234)
                    : active ? Color.FromArgb(220, 244, 236) : Color.FromArgb(237, 242, 245);
                note.Text = configured ? "更新时请重新输入学号和密码" : "";
                check.Visible = active;
                disable.Visible = enabled || configured;
                save.Width = active ? check.Left - save.Left - Math.Max(8, status.Width / 36) : status.Width;
                string next = paused ? "学校未通过账号验证，已暂停自动提交。\n请核对学号和密码，然后重新保存。"
                    : active ? AppControl.LatestStatus() : Intro;
                if (String.IsNullOrWhiteSpace(next)) next = "已启用。连接 BIT-Web 时会自动检查网络。";
                if (force || next != previous) Message(next, paused);
                previous = next;
            }
            catch { Message("读取本机设置失败，请检查当前账户的文件权限。", true); }
        }

        void SaveClicked(object sender, EventArgs e)
        {
            string id = account.Text.Trim();
            if (!Storage.IsAccount(id))
            {
                Message("请输入 6 至 18 位数字学号。", true);
                account.Focus();
                return;
            }
            if (password.TextLength == 0 || password.TextLength > 256)
            {
                Message("请填写校园网网页登录密码，最多 256 个字符。", true);
                password.Focus();
                return;
            }
            if (AppControl.LegacyInstalled)
            {
                Message("已检测到另一版 BIT-Web 自动登录。请先停用旧版，避免重复登录。", true);
                return;
            }
            string secret = password.Text;
            password.Clear();
            Run(delegate { AppControl.Enable(id, secret); }, "正在加密保存并启用自动登录…",
                "已保存。当前已联网时会跳过登录，密码将在下次认证时验证。");
        }

        void DisableClicked(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "确定要停用自动登录并清除本机保存的学号和密码吗？\n当前校园网连接会保留。",
                "停用并清除账户", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Run(AppControl.Disable, "正在停用自动登录…", "已停用并清除本机登录信息。");
        }

        async void Run(Action action, string pending, string complete, bool clearInputs = true)
        {
            if (busy) return;
            busy = true;
            account.Enabled = password.Enabled = check.Enabled = save.Enabled = disable.Enabled = false;
            Message(pending, false);
            bool succeeded = false;
            try
            {
                await Task.Run(action);
                succeeded = true;
            }
            catch (Exception) { /* Never echo OS error text or credentials to the UI. */ }
            busy = false;
            if (IsDisposed) return;
            account.Enabled = password.Enabled = check.Enabled = save.Enabled = disable.Enabled = true;
            RefreshStatus(true);
            if (!succeeded) Message("操作未完成。请检查本机文件和启动文件夹权限，关闭其他版本后重试。", true);
            else
            {
                if (clearInputs)
                {
                    account.Clear();
                    password.Clear();
                }
                if (!File.Exists(Storage.Pause)) Message(complete, false);
                if (enabled) previous = null;
            }
        }
    }
}
