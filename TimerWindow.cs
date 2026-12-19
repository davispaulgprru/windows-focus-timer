using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("专注计时器")]
[assembly: AssemblyDescription("Windows 专注计时与历史统计")]
[assembly: AssemblyVersion("1.3.4.0")]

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
        private readonly Button compact;
        private readonly CheckBox pin;
        private readonly Button historyButton;
        private readonly Label time;
        private readonly Label status;
        private readonly TableLayoutPanel readout;
        private readonly Panel durationPanel;
        private readonly NumericUpDown minutes;
        private readonly Button primary;
        private readonly Button finish;
        private readonly System.Windows.Forms.Timer refresh;
        private readonly ToolTip pinTip = new ToolTip();
        private readonly ContextMenuStrip compactMenu = new ContextMenuStrip();
        private float maximumTimeFontSize;
        private Size detailedClientSize = new Size(320, 226);
        private bool minimalView;
        private bool changingView;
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
            ClientSize = detailedClientSize;
            BackColor = Theme.Background;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(252, 244);
            MaximizeBox = false;
            MinimizeBox = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            countdown = Theme.Option("倒计时", new Rectangle(16, 14, 66, 32));
            countUp = Theme.Option("正计时", new Rectangle(84, 14, 66, 32));
            countdown.Checked = true;
            countdown.CheckedChanged += (sender, args) => ChangeMode(FocusMode.Countdown, countdown.Checked);
            countUp.CheckedChanged += (sender, args) => ChangeMode(FocusMode.CountUp, countUp.Checked);

            compact = Theme.Button("极简", new Rectangle(156, 14, 46, 32));
            compact.AccessibleName = "切换到极简模式";
            pinTip.SetToolTip(compact, "只显示计时，双击时间或按 Esc 返回");
            compact.Click += (sender, args) => SetMinimalView(true);

            historyButton = Theme.Button("统计", new Rectangle(246, 14, 58, 32));
            historyButton.Click += (sender, args) => ShowHistory();

            pin = new CheckBox
            {
                Bounds = new Rectangle(208, 14, 32, 32),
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

            readout = new TableLayoutPanel
            {
                Bounds = new Rectangle(13, 51, 294, 128),
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty
            };
            readout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            readout.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            readout.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            readout.RowStyles.Add(new RowStyle(SizeType.Percent, 22));

            time = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleCenter);
            time.Font = new Font("Segoe UI", 36, FontStyle.Bold);
            maximumTimeFontSize = time.Font.SizeInPoints;
            status = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleCenter);
            status.ForeColor = Theme.Accent;
            time.Dock = status.Dock = DockStyle.Fill;
            time.Margin = status.Margin = Padding.Empty;
            time.MouseDoubleClick += (sender, args) => SetMinimalView(false);
            time.ContextMenuStrip = compactMenu;
            pinTip.SetToolTip(time, "双击时间或按 Esc 返回详细模式");
            var showDetails = new ToolStripMenuItem("显示详细模式");
            showDetails.Click += (sender, args) => SetMinimalView(false);
            compactMenu.Items.Add(showDetails);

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
            primary.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            finish.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            primary.Click += (sender, args) => PressPrimary();
            finish.Click += (sender, args) => FinishSession();
            AcceptButton = primary;

            KeyDown += (sender, args) =>
            {
                if (args.KeyCode == Keys.F2 || (minimalView && args.KeyCode == Keys.Escape))
                {
                    SetMinimalView(!minimalView);
                    args.Handled = true;
                    args.SuppressKeyPress = true;
                }
            };

            Controls.AddRange(new Control[] { countdown, countUp, compact, pin, historyButton, readout, primary, finish });
            refresh = new System.Windows.Forms.Timer { Interval = 100 };
            refresh.Tick += (sender, args) => Tick();
            ResumeLayout(false);
            UpdateControls();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (readout == null || time == null) return;

            if (!minimalView && !changingView && IsHandleCreated && WindowState == FormWindowState.Normal)
                detailedClientSize = ClientSize;

            LayoutContents();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginInvoke((MethodInvoker)ApplyStartupLayout);
        }

        private void ApplyStartupLayout()
        {
            if (IsDisposed || !IsHandleCreated) return;
            MinimumSize = ScaleLogical(new Size(252, 244));
            Size targetClientSize = ScaleLogical(new Size(320, 226));
            if (ClientSize.Width < targetClientSize.Width || ClientSize.Height < targetClientSize.Height)
                ClientSize = new Size(Math.Max(ClientSize.Width, targetClientSize.Width), Math.Max(ClientSize.Height, targetClientSize.Height));
            detailedClientSize = ClientSize;
            LayoutContents();
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int inset = ScaleLogical(16);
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
            compactMenu.Dispose();
            if (time.Font != null) time.Font.Dispose();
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
            bool detailed = !minimalView;
            countdown.Visible = countUp.Visible = compact.Visible = pin.Visible = historyButton.Visible = detailed;
            status.Visible = detailed;
            primary.Visible = detailed;
            readout.SetRowSpan(time, minimalView ? 3 : 1);
            countdown.Enabled = countUp.Enabled = editing;
            durationPanel.Visible = detailed && mode == FocusMode.Countdown && current == null;
            minutes.Enabled = editing;
            finish.Visible = detailed && current != null;
            primary.Width = current != null ? finish.Left - primary.Left - ScaleLogical(8) : ClientSize.Width - 2 * primary.Left;
            primary.Text = pendingRecord != null ? "重试保存" : current == null ? "开始" : current.Running ? "暂停" : "继续";
            status.Text = message;
            status.ForeColor = pendingRecord == null ? Theme.Accent : Theme.Error;
            UpdateTime();
            LayoutContents();
        }

        private void UpdateTime()
        {
            TimeSpan value = current != null ? current.DisplayTime
                : finalTime ?? (mode == FocusMode.Countdown ? TimeSpan.FromMinutes((double)minutes.Value) : TimeSpan.Zero);
            time.Text = TimeText.Clock(value, mode);
            FitTimeFont();
        }

        private void SetMinimalView(bool enabled)
        {
            if (minimalView == enabled) return;

            changingView = true;
            if (enabled)
            {
                if (WindowState == FormWindowState.Normal) detailedClientSize = ClientSize;
                minimalView = true;
                MinimumSize = ScaleLogical(new Size(200, 112));
                ClientSize = ScaleLogical(new Size(220, 72));
            }
            else
            {
                minimalView = false;
                MinimumSize = ScaleLogical(new Size(252, 244));
                detailedClientSize.Width = Math.Max(ScaleLogical(240), detailedClientSize.Width);
                detailedClientSize.Height = Math.Max(ScaleLogical(208), detailedClientSize.Height);
                ClientSize = detailedClientSize;
            }

            UpdateControls();
            changingView = false;
            LayoutContents();
            if (!minimalView && WindowState == FormWindowState.Normal) detailedClientSize = ClientSize;
        }

        private void LayoutContents()
        {
            if (readout == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            if (minimalView)
            {
                readout.RowStyles[0].SizeType = SizeType.Percent;
                readout.RowStyles[0].Height = 100;
                readout.RowStyles[1].SizeType = readout.RowStyles[2].SizeType = SizeType.Percent;
                readout.RowStyles[1].Height = readout.RowStyles[2].Height = 0;
                readout.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            }
            else
            {
                bool compactLayout = ClientSize.Width < ScaleLogical(320);
                LayoutHeader(compactLayout);
                readout.RowStyles[0].Height = compactLayout ? 52 : 58;
                readout.RowStyles[1].Height = compactLayout ? 22 : 20;
                readout.RowStyles[2].Height = compactLayout ? 26 : 22;
                int margin = ScaleLogical(13);
                int top = ScaleLogical(compactLayout ? 82 : 51);
                int bottom = primary.Top - ScaleLogical(4);
                readout.Bounds = new Rectangle(margin, top, Math.Max(1, ClientSize.Width - 2 * margin), Math.Max(1, bottom - top));
            }

            FitTimeFont();
        }

        private void LayoutHeader(bool compactLayout)
        {
            if (compactLayout)
            {
                countdown.Location = new Point(ScaleLogical(16), ScaleLogical(8));
                countUp.Location = new Point(ScaleLogical(84), ScaleLogical(8));
                pin.Location = new Point(ScaleLogical(16), ScaleLogical(44));
                compact.Location = new Point(ScaleLogical(56), ScaleLogical(44));
                historyButton.Location = new Point(ScaleLogical(108), ScaleLogical(44));
            }
            else
            {
                int y = ScaleLogical(14);
                int gap = ScaleLogical(6);
                countdown.Location = new Point(ScaleLogical(16), y);
                countUp.Location = new Point(ScaleLogical(84), y);
                historyButton.Location = new Point(ClientSize.Width - ScaleLogical(16) - historyButton.Width, y);
                pin.Location = new Point(historyButton.Left - gap - pin.Width, y);
                compact.Location = new Point(pin.Left - gap - compact.Width, y);
            }
        }

        private int ScaleLogical(int value)
        {
            return (int)Math.Round(value * LayoutScale);
        }

        private Size ScaleLogical(Size value)
        {
            return new Size(ScaleLogical(value.Width), ScaleLogical(value.Height));
        }

        private float LayoutScale
        {
            get
            {
                if (IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(Handle);
                    if (dpi > 0) return dpi / 96f;
                }

                return countdown == null ? 1f : countdown.Width / 66f;
            }
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr windowHandle);

        private void FitTimeFont()
        {
            if (time == null || time.IsDisposed || string.IsNullOrEmpty(time.Text) || time.ClientSize.Width <= 0 || time.ClientSize.Height <= 0)
                return;

            float size = maximumTimeFontSize;
            Size available = new Size(Math.Max(1, time.ClientSize.Width - 8), Math.Max(1, time.ClientSize.Height - 4));
            using (var candidate = new Font("Segoe UI", size, FontStyle.Bold))
            {
                Size measured = TextRenderer.MeasureText(time.Text, candidate, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                if (measured.Width > available.Width) size *= (float)available.Width / measured.Width;
                if (measured.Height > available.Height) size *= (float)available.Height / measured.Height;
            }

            size = Math.Max(12, Math.Min(maximumTimeFontSize, size));
            if (Math.Abs(time.Font.SizeInPoints - size) < 0.5f) return;
            Font previous = time.Font;
            time.Font = new Font("Segoe UI", size, FontStyle.Bold);
            previous.Dispose();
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
