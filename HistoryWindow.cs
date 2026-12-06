using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FocusTimer
{
    internal sealed class HistoryWindow : Form
    {
        private readonly FocusHistory history;
        private readonly TableLayoutPanel layout;
        private readonly RadioButton day;
        private readonly RadioButton week;
        private readonly RadioButton month;
        private readonly Button next;
        private readonly Button currentPeriod;
        private readonly Label range;
        private readonly Label total;
        private readonly Label count;
        private readonly DailyChart chart;
        private readonly DataGridView grid;
        private readonly Label empty;
        private readonly Label notes;
        private List<FocusRecord> records = new List<FocusRecord>();
        private DateTime anchor = DateTime.Today;
        private Period period = Period.Week;
        private FocusReport report;

        public HistoryWindow(FocusHistory history)
        {
            this.history = history;
            SuspendLayout();
            Text = "专注统计";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.Body;
            ForeColor = Theme.Ink;
            BackColor = Theme.Background;
            ClientSize = new Size(626, 526);
            MinimumSize = new Size(518, 430);

            layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(18, 14, 18, 14)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 141));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var controls = new Panel { Size = new Size(590, 34), Dock = DockStyle.Fill, Margin = Padding.Empty };
            day = Theme.Option("日", new Rectangle(0, 0, 49, 32));
            week = Theme.Option("周", new Rectangle(51, 0, 49, 32));
            month = Theme.Option("月", new Rectangle(102, 0, 49, 32));
            week.Checked = true;
            day.CheckedChanged += (sender, args) => ChangePeriod(Period.Day, day.Checked);
            week.CheckedChanged += (sender, args) => ChangePeriod(Period.Week, week.Checked);
            month.CheckedChanged += (sender, args) => ChangePeriod(Period.Month, month.Checked);

            var previous = Theme.Button("‹", new Rectangle(450, 0, 33, 32));
            currentPeriod = Theme.Button("本周", new Rectangle(488, 0, 64, 32));
            next = Theme.Button("›", new Rectangle(557, 0, 33, 32));
            previous.AccessibleName = "上一时间段";
            next.AccessibleName = "下一时间段";
            previous.Anchor = currentPeriod.Anchor = next.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            previous.Click += (sender, args) => MovePeriod(false);
            next.Click += (sender, args) => MovePeriod(true);
            currentPeriod.Click += (sender, args) => { anchor = DateTime.Today; UpdateReport(); };
            controls.Controls.AddRange(new Control[] { day, week, month, previous, currentPeriod, next });

            range = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleLeft);
            range.Font = new Font(Theme.Body.FontFamily, 13, FontStyle.Bold);
            range.Dock = DockStyle.Fill;
            range.Margin = Padding.Empty;

            var metrics = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 0, 0, 9)
            };
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 59));
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 41));
            total = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleLeft);
            count = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleLeft);
            AddMetric(metrics, "专注时长", total, 0);
            AddMetric(metrics, "专注轮次", count, 1);

            chart = new DailyChart { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 9) };
            chart.DateSelected += selected =>
            {
                anchor = selected;
                day.Checked = true;
            };

            var detail = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Margin = Padding.Empty };
            detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            detail.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var detailHeader = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty
            };
            detailHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            detailHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            detailHeader.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Label detailLabel = Theme.Label("专注记录", Rectangle.Empty, ContentAlignment.MiddleLeft);
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.Margin = Padding.Empty;
            detailLabel.Font = new Font(Theme.Body, FontStyle.Bold);
            Button delete = Theme.Button("删除所选", Rectangle.Empty);
            delete.Dock = DockStyle.Fill;
            delete.AutoSize = true;
            delete.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            delete.Padding = new Padding(7, 1, 7, 1);
            delete.Margin = new Padding(0, 0, 0, 5);
            delete.ForeColor = Theme.Error;
            delete.Enabled = false;
            delete.Click += (sender, args) => DeleteSelectedRecords();
            detailHeader.Controls.Add(detailLabel, 0, 0);
            detailHeader.Controls.Add(delete, 1, 0);

            var listPanel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White };
            grid = CreateGrid();
            grid.SelectionChanged += (sender, args) => delete.Enabled = grid.SelectedRows.Count > 0;
            empty = Theme.Label("这段时间还没有专注记录", Rectangle.Empty, ContentAlignment.MiddleCenter);
            empty.Dock = DockStyle.Fill;
            empty.ForeColor = Theme.Muted;
            listPanel.Controls.Add(grid);
            listPanel.Controls.Add(empty);

            notes = Theme.Label("", Rectangle.Empty, ContentAlignment.MiddleLeft);
            notes.ForeColor = Theme.Error;
            notes.AutoSize = true;
            notes.Margin = new Padding(0, 5, 0, 0);
            detail.Controls.Add(detailHeader, 0, 0);
            detail.Controls.Add(listPanel, 0, 1);
            detail.Controls.Add(notes, 0, 2);

            layout.Controls.Add(controls, 0, 0);
            layout.Controls.Add(range, 0, 1);
            layout.Controls.Add(metrics, 0, 2);
            layout.Controls.Add(chart, 0, 3);
            layout.Controls.Add(detail, 0, 4);
            Controls.Add(layout);
            ResumeLayout(false);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Reload();
        }

        public void Reload()
        {
            try
            {
                int unreadable;
                records = history.Read(out unreadable);
                notes.Text = unreadable == 0 ? "" : "无法读取 " + unreadable + " 条专注记录";
            }
            catch (IOException) { notes.Text = "无法读取历史记录"; }
            catch (UnauthorizedAccessException) { notes.Text = "无法读取历史记录"; }

            notes.Visible = notes.Text.Length > 0;
            UpdateReport();
        }

        private static void AddMetric(TableLayoutPanel metrics, string title, Label value, int column)
        {
            var card = new TableLayoutPanel
            {
                ColumnCount = 1,
                RowCount = 2,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.White,
                Padding = new Padding(13, 9, 13, 11),
                Margin = new Padding(0, 0, column == 0 ? 9 : 0, 0)
            };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Label label = Theme.Label(title, Rectangle.Empty, ContentAlignment.MiddleLeft);
            label.ForeColor = Theme.Muted;
            label.AutoSize = value.AutoSize = true;
            label.Margin = new Padding(0, 0, 0, 4);
            value.Margin = Padding.Empty;
            value.Font = new Font(Theme.Body.FontFamily, 15, FontStyle.Bold);
            card.Controls.Add(label, 0, 0);
            card.Controls.Add(value, 0, 1);
            metrics.Controls.Add(card, column, 0);
        }

        private static DataGridView CreateGrid()
        {
            var table = new DataGridView
            {
                Dock = DockStyle.Fill,
                AccessibleName = "专注记录",
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                MultiSelect = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BorderStyle = BorderStyle.None,
                BackgroundColor = Color.White,
                GridColor = Theme.Line,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
            };
            table.ColumnHeadersDefaultCellStyle.BackColor = Theme.Tint;
            table.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Ink;
            table.DefaultCellStyle.ForeColor = Theme.Ink;
            table.DefaultCellStyle.SelectionBackColor = Theme.Tint;
            table.DefaultCellStyle.SelectionForeColor = Theme.Ink;
            table.DefaultCellStyle.Padding = new Padding(7, 4, 7, 4);
            table.ColumnHeadersDefaultCellStyle.Padding = new Padding(7, 3, 7, 3);
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "开始时间", FillWeight = 38, SortMode = DataGridViewColumnSortMode.NotSortable });
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "模式", FillWeight = 22, SortMode = DataGridViewColumnSortMode.NotSortable });
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "时段内专注时长", FillWeight = 40, SortMode = DataGridViewColumnSortMode.NotSortable });
            return table;
        }

        private void DeleteSelectedRecords()
        {
            Guid[] selected = grid.SelectedRows.Cast<DataGridViewRow>().Select(row => (Guid)row.Tag).ToArray();
            if (selected.Length == 0) return;

            DialogResult answer = MessageBox.Show(this, "删除选中的 " + selected.Length + " 条专注记录？", "删除专注记录",
                MessageBoxButtons.YesNo, MessageBoxIcon.None, MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Yes) DeleteRecords(selected);
        }

        private void DeleteRecords(Guid[] selected)
        {
            var deleted = new HashSet<Guid>();
            foreach (Guid id in selected)
            {
                try
                {
                    history.Delete(id);
                    deleted.Add(id);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            records.RemoveAll(record => deleted.Contains(record.Id));
            Reload();

            int failed = selected.Length - deleted.Count;
            if (failed > 0)
            {
                if (notes.Text.Length > 0) notes.Text += Environment.NewLine;
                notes.Text += failed + " 条记录删除失败，可重新选择后重试。";
                notes.Visible = true;
            }
        }

        private void ChangePeriod(Period selected, bool isChecked)
        {
            if (!isChecked) return;

            period = selected;
            UpdateReport();
        }

        private void MovePeriod(bool forward)
        {
            anchor = forward ? report.End : report.Start.AddDays(-1);
            if (anchor > DateTime.Today) anchor = DateTime.Today;
            UpdateReport();
        }

        private void UpdateReport()
        {
            report = new FocusReport(anchor, period, records);
            DateTime last = report.End.AddDays(-1);
            if (period == Period.Week)
            {
                range.Text = DateLabel(report.Start, "yyyy年M月d日") + " – "
                    + DateLabel(last, last.Year == report.Start.Year ? "M月d日" : "yyyy年M月d日");
            }
            else
            {
                range.Text = DateLabel(report.Start, period == Period.Month ? "yyyy年M月" : "yyyy年M月d日");
            }

            currentPeriod.Text = period == Period.Day ? "今天" : period == Period.Week ? "本周" : "本月";
            next.Enabled = report.End <= DateTime.Today;
            total.Text = TimeText.Duration(report.Total);
            count.Text = report.Entries.Count + " 轮";
            bool showChart = period != Period.Day;
            chart.Visible = showChart;
            layout.RowStyles[3].Height = showChart ? 141 * DeviceDpi / 96f : 0;
            chart.SetReport(report);

            grid.Rows.Clear();
            foreach (ReportEntry entry in report.Entries)
            {
                DateTime start = entry.Record.StartUtc.ToLocalTime();
                string dateFormat = period == Period.Day && start.Date == report.Start ? "HH:mm:ss" : "M月d日 HH:mm";
                int row = grid.Rows.Add(DateLabel(start, dateFormat), entry.Record.Mode == FocusMode.Countdown ? "倒计时" : "正计时",
                    TimeText.Duration(entry.Duration));
                grid.Rows[row].Tag = entry.Record.Id;
            }
            grid.ClearSelection();
            grid.Visible = report.Entries.Count > 0;
            empty.Visible = report.Entries.Count == 0;
        }

        private static string DateLabel(DateTime date, string format)
        {
            return date.ToString(format, CultureInfo.InvariantCulture);
        }
    }

    internal sealed class DailyChart : Control
    {
        private static readonly string[] Weekdays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        private readonly ToolTip tooltip = new ToolTip();
        private FocusReport report;
        private int hovered = -1;

        public event Action<DateTime> DateSelected;

        public DailyChart()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            AccessibleName = "每日专注时长，点击日期查看当天记录";
        }

        public void SetReport(FocusReport value)
        {
            report = value;
            hovered = -1;
            tooltip.SetToolTip(this, null);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (report == null || Width < 1 || Height < 1) return;

            float scale = DeviceDpi / 96f;
            float padding = 12 * scale;
            float baseline = Height - 26 * scale;
            float plotHeight = Math.Max(1, baseline - 33 * scale);
            float slot = (Width - 2 * padding) / report.Days.Length;
            float barWidth = Math.Min(25 * scale, slot * 0.58f);
            double maximum = Math.Max(1, report.Days.Max().TotalSeconds);

            using (var line = new Pen(Theme.Line))
            using (var bar = new SolidBrush(Theme.Accent))
            using (var highlight = new SolidBrush(Theme.Tint))
            using (var caption = new SolidBrush(Theme.Muted))
            using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                e.Graphics.DrawString("每日专注时长", Font, caption, padding, 7 * scale);
                e.Graphics.DrawLine(line, padding, baseline, Width - padding, baseline);
                if (hovered >= 0)
                {
                    e.Graphics.FillRectangle(highlight, padding + hovered * slot, baseline - plotHeight,
                        slot, plotHeight + 1);
                }

                for (int i = 0; i < report.Days.Length; i++)
                {
                    float middle = padding + (i + 0.5f) * slot;
                    double seconds = report.Days[i].TotalSeconds;
                    if (seconds > 0)
                    {
                        float height = Math.Max(2 * scale, (float)(seconds / maximum) * plotHeight);
                        e.Graphics.FillRectangle(bar, middle - barWidth / 2, baseline - height, barWidth, height);
                    }

                    string label = report.Days.Length == 7 ? Weekdays[i] : (i + 1).ToString();
                    if (report.Days.Length <= 7 || i == 0 || (i + 1) % 5 == 0)
                    {
                        var placement = new RectangleF(middle - slot / 2, baseline + 1, slot, Height - baseline - 1);
                        e.Graphics.DrawString(label, Font, caption, placement, centered);
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = DayAt(e.Location);
            if (index == hovered) return;

            hovered = index;
            string tip = index < 0 ? null : report.Start.AddDays(index).ToString("M月d日") + "  " + TimeText.Duration(report.Days[index]);
            tooltip.SetToolTip(this, tip);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = DayAt(e.Location);
            if (index < 0 || e.Button != MouseButtons.Left || DateSelected == null) return;

            DateTime selected = report.Start.AddDays(index);
            if (selected <= DateTime.Today) DateSelected(selected);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tooltip.Dispose();
            base.Dispose(disposing);
        }

        private int DayAt(Point point)
        {
            float scale = DeviceDpi / 96f;
            float padding = 12 * scale;
            if (report == null || point.X < padding || point.X >= Width - padding || point.Y < 29 * scale) return -1;

            return (int)((point.X - padding) / (Width - 2 * padding) * report.Days.Length);
        }
    }
}
