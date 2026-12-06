using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("专注计时器")]
[assembly: AssemblyDescription("Windows 专注计时与历史统计")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace FocusTimer
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool firstInstance;
            using (var instance = new Mutex(true, @"Local\FocusTimer", out firstInstance))
            {
                if (!firstInstance) return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusTimer", "History");
                Application.Run(new TimerWindow(new FocusHistory(directory)));
            }
        }
    }

    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(246, 249, 247);
        public static readonly Color Ink = Color.FromArgb(25, 44, 39);
        public static readonly Color Muted = Color.FromArgb(77, 101, 94);
        public static readonly Color Accent = Color.FromArgb(15, 108, 85);
        public static readonly Color Tint = Color.FromArgb(222, 239, 231);
        public static readonly Color Line = Color.FromArgb(216, 227, 222);
        public static readonly Color Error = Color.FromArgb(156, 46, 43);
        public static readonly Font Body = new Font("Microsoft YaHei UI", 9.5f);

        public static Button Button(string text, Rectangle bounds, bool primary = false)
        {
            var button = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                ForeColor = primary ? Color.White : Ink,
                BackColor = primary ? Accent : Color.White,
                UseVisualStyleBackColor = false,
                UseCompatibleTextRendering = true,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = Line;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(11, 86, 68) : Tint;
            return button;
        }

        public static RadioButton Option(string text, Rectangle bounds)
        {
            var option = new RadioButton
            {
                Text = text,
                Bounds = bounds,
                Appearance = Appearance.Button,
                TextAlign = ContentAlignment.MiddleCenter,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Muted,
                UseVisualStyleBackColor = false,
                UseCompatibleTextRendering = true,
                Cursor = Cursors.Hand
            };
            option.FlatAppearance.BorderSize = 0;
            option.FlatAppearance.CheckedBackColor = Tint;
            option.FlatAppearance.MouseOverBackColor = Tint;
            option.CheckedChanged += (sender, args) => option.ForeColor = option.Checked ? Accent : Muted;
            return option;
        }

        public static Label Label(string text, Rectangle bounds, ContentAlignment align)
        {
            return new Label
            {
                Text = text, Bounds = bounds, TextAlign = align, ForeColor = Ink,
                UseCompatibleTextRendering = true, UseMnemonic = false
            };
        }
    }

    internal sealed class TimerWindow : Form
    {
        private readonly FocusHistory history;
        private readonly RadioButton countdown;
        private readonly RadioButton countUp;
        private readonly Label time;
        private readonly Label status;
        private readonly Panel durationPanel;
        private readonly NumericUpDown minutes;
        private readonly Button primary;
        private readonly Button finish;
        private readonly System.Windows.Forms.Timer refresh;
        private readonly ToolTip pinTip = new ToolTip();
        private FocusMode mode;
        private FocusSession current;
        private FocusRecord pendingRecord;
        private HistoryWindow statistics;
        private TimeSpan? finalTime;
        private string message = "";
        private string savedMessage = "";

        public TimerWindow(FocusHistory history)
        {
            this.history = history;
            SuspendLayout();
            Text = "专注计时器";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Body;
            ClientSize = new Size(306, 226);
            BackColor = Theme.Background;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            countdown = Theme.Option("倒计时", new Rectangle(16, 14, 78, 32));
            countUp = Theme.Option("正计时", new Rectangle(96, 14, 78, 32));
            countdown.Checked = true;
            countdown.CheckedChanged += (sender, args) => ChangeMode(FocusMode.Countdown, countdown.Checked);
            countUp.CheckedChanged += (sender, args) => ChangeMode(FocusMode.CountUp, countUp.Checked);

            Button historyButton = Theme.Button("统计", new Rectangle(232, 14, 58, 32));
            historyButton.Click += (sender, args) => ShowHistory();

            var pin = new CheckBox
            {
                Bounds = new Rectangle(190, 14, 34, 32),
                Appearance = Appearance.Button,
                Checked = TopMost,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                AccessibleName = "窗口置顶"
            };
            pin.FlatAppearance.BorderColor = Theme.Line;
            pin.FlatAppearance.CheckedBackColor = Theme.Tint;
            pin.FlatAppearance.MouseOverBackColor = Theme.Tint;
            pinTip.SetToolTip(pin, "取消置顶");
            pin.CheckedChanged += (sender, args) =>
            {
                TopMost = pin.Checked;
                pinTip.SetToolTip(pin, TopMost ? "取消置顶" : "置顶");
            };
            pin.Paint += (sender, args) => DrawPin(args.Graphics, pin.ClientSize, pin.Checked);

            var readout = new TableLayoutPanel
            {
                Bounds = new Rectangle(13, 51, 280, 128),
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty
            };
            readout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            readout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            readout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            readout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            time = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleCenter);
            time.Font = new Font("Segoe UI", 36, FontStyle.Bold);
            status = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleCenter);
            status.ForeColor = Theme.Accent;
            time.Dock = status.Dock = DockStyle.Fill;
            time.Margin = status.Margin = Padding.Empty;

            var duration = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = Padding.Empty
            };
            duration.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            duration.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            duration.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            duration.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            durationPanel = duration;

            Label durationLabel = Theme.Label("时长", Rectangle.Empty, ContentAlignment.MiddleRight);
            Label minuteLabel = Theme.Label("分钟", Rectangle.Empty, ContentAlignment.MiddleLeft);
            durationLabel.ForeColor = minuteLabel.ForeColor = Theme.Muted;
            durationLabel.Dock = minuteLabel.Dock = DockStyle.Fill;
            durationLabel.Margin = new Padding(0, 0, 8, 0);
            minuteLabel.Margin = new Padding(8, 0, 0, 0);
            minutes = new NumericUpDown
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10f),
                Minimum = 1,
                Maximum = 1440,
                Value = 25,
                TextAlign = HorizontalAlignment.Center,
                AccessibleName = "倒计时分钟数"
            };
            minutes.ValueChanged += (sender, args) => ClearResult();
            duration.Controls.Add(durationLabel, 0, 0);
            duration.Controls.Add(minutes, 1, 0);
            duration.Controls.Add(minuteLabel, 2, 0);
            readout.Controls.Add(time, 0, 0);
            readout.Controls.Add(status, 0, 1);
            readout.Controls.Add(duration, 0, 2);

            primary = Theme.Button("开始", new Rectangle(16, 183, 183, 33), true);
            finish = Theme.Button("结束", new Rectangle(207, 183, 83, 33));
            primary.Click += (sender, args) => PressPrimary();
            finish.Click += (sender, args) => FinishSession();
            AcceptButton = primary;

            Controls.AddRange(new Control[] { countdown, countUp, pin, historyButton, readout, primary, finish });
            refresh = new System.Windows.Forms.Timer { Interval = 100 };
            refresh.Tick += (sender, args) => Tick();
            ResumeLayout(false);
            UpdateControls();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int inset = (int)Math.Round(16 * DeviceDpi / 96.0);
            Location = new Point(Math.Max(area.Left, area.Right - Width - inset), area.Top + inset);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (current != null) FinishSession();
            else if (pendingRecord != null) SaveRecord();

            if (pendingRecord != null && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            refresh.Dispose();
            pinTip.Dispose();
            if (statistics != null) statistics.Close();
            base.OnFormClosed(e);
        }

        private static void DrawPin(Graphics graphics, Size size, bool pinned)
        {
            GraphicsState state = graphics.Save();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TranslateTransform(size.Width / 2f, size.Height / 2f);
            float scale = size.Height / 32f;
            graphics.ScaleTransform(scale, scale);
            if (!pinned) graphics.RotateTransform(36);

            PointF[] body =
            {
                new PointF(-4, -7), new PointF(4, -7), new PointF(2.5f, -4),
                new PointF(2.5f, -1), new PointF(5, 2), new PointF(-5, 2),
                new PointF(-2.5f, -1), new PointF(-2.5f, -4)
            };
            Color color = pinned ? Theme.Accent : Theme.Muted;
            using (var pen = new Pen(color, 1.3f) { LineJoin = LineJoin.Round, EndCap = LineCap.Round })
            {
                if (pinned)
                {
                    using (var brush = new SolidBrush(color)) graphics.FillPolygon(brush, body);
                }
                graphics.DrawPolygon(pen, body);
                graphics.DrawLine(pen, 0, 2, 0, 8);
            }
            graphics.Restore(state);
        }

        private void ChangeMode(FocusMode selected, bool isChecked)
        {
            if (!isChecked) return;

            mode = selected;
            ClearResult();
        }

        private void ClearResult()
        {
            if (current != null || pendingRecord != null) return;

            finalTime = null;
            message = "";
            UpdateControls();
        }

        private void PressPrimary()
        {
            if (pendingRecord != null)
            {
                SaveRecord();
            }
            else if (current == null)
            {
                current = new FocusSession(mode, TimeSpan.FromMinutes((double)minutes.Value));
                message = "";
                refresh.Start();
            }
            else if (current.TimeIsUp)
            {
                FinishSession();
                return;
            }
            else if (current.Running)
            {
                current.Pause();
                if (current.TimeIsUp)
                {
                    FinishSession();
                    return;
                }
                message = "暂停中";
                refresh.Stop();
            }
            else
            {
                current.Resume();
                message = "";
                refresh.Start();
            }
            UpdateControls();
        }

        private void Tick()
        {
            if (current.TimeIsUp) FinishSession();
            else UpdateTime();
        }

        private void FinishSession()
        {
            refresh.Stop();
            FocusRecord record = current.Finish();
            finalTime = current.DisplayTime;
            savedMessage = current.TimeIsUp ? "时间到" : "已记录 " + TimeText.Duration(current.Elapsed);
            current = null;
            pendingRecord = record.Intervals.Count == 0 ? null : record;
            message = pendingRecord == null ? "已结束" : savedMessage;
            if (pendingRecord != null) SaveRecord();
            UpdateControls();
        }

        private void SaveRecord()
        {
            try
            {
                history.Save(pendingRecord);
            }
            catch (IOException)
            {
                message = mode == FocusMode.Countdown && finalTime == TimeSpan.Zero ? "时间到 · 保存失败" : "记录保存失败";
                return;
            }
            catch (UnauthorizedAccessException)
            {
                message = mode == FocusMode.Countdown && finalTime == TimeSpan.Zero ? "时间到 · 保存失败" : "记录保存失败";
                return;
            }

            pendingRecord = null;
            message = savedMessage;
            if (statistics != null) statistics.Reload();
        }

        private void UpdateControls()
        {
            bool editing = current == null && pendingRecord == null;
            countdown.Enabled = countUp.Enabled = editing;
            durationPanel.Visible = mode == FocusMode.Countdown && current == null;
            minutes.Enabled = editing;
            finish.Visible = current != null;
            primary.Width = finish.Visible ? finish.Left - primary.Left - 8 * DeviceDpi / 96 : ClientSize.Width - 2 * primary.Left;
            primary.Text = pendingRecord != null ? "重试保存" : current == null ? "开始" : current.Running ? "暂停" : "继续";
            status.Text = message;
            status.ForeColor = pendingRecord == null ? Theme.Accent : Theme.Error;
            UpdateTime();
        }

        private void UpdateTime()
        {
            TimeSpan value = current != null ? current.DisplayTime
                : finalTime ?? (mode == FocusMode.Countdown ? TimeSpan.FromMinutes((double)minutes.Value) : TimeSpan.Zero);
            time.Text = TimeText.Clock(value, mode);
        }

        private void ShowHistory()
        {
            if (statistics == null)
            {
                statistics = new HistoryWindow(history);
                statistics.FormClosed += (sender, args) => statistics = null;
                statistics.Show();
                return;
            }

            if (statistics.WindowState == FormWindowState.Minimized) statistics.WindowState = FormWindowState.Normal;
            statistics.Activate();
        }
    }
}
