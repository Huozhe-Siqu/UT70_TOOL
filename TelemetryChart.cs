using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace UT70Dashboard
{
    internal enum ChartMetric { Voltage, Current, Power }

    internal sealed class TelemetryChart : Control
    {
        /// <summary>与原始电压、电流及功率曲线区分的均值颜色。</summary>
        private static readonly Color AverageColor = Color.FromArgb(230, 165, 255);
        private TelemetrySnapshot _data;
        /// <summary>拖选期间收到的最新快照，待鼠标释放后显示。</summary>
        private TelemetrySnapshot _pendingData;
        private ChartMetric _metric;
        /// <summary>是否在图表中显示移动平均曲线。</summary>
        private bool _showAverage = true;
        private MeasurementUnit _displayUnit = DisplayUnits.Select(0, "V");
        private int _hoverX = -1;
        private int _selectionStartX = -1, _selectionEndX = -1;
        private bool _selecting;
        private RangeStatistics _rangeStatistics;
        /// <summary>当前选区需要展示的统计项目。</summary>
        private string[] _selectionItems = new string[0];
        private string _emptyHint = "连接 UT70，开始实时测量";

        public TelemetryChart()
        {
            BackColor = Theme.Surface;
            TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public ChartMetric Metric
        {
            get { return _metric; }
            set { _metric = value; Invalidate(); }
        }

        /// <summary>获取或设置移动平均曲线的显示状态。</summary>
        public bool ShowAverage
        {
            /** 返回当前曲线显示状态。 */
            get { return _showAverage; }
            /** 只有状态变化时才请求重绘。 */
            set { if (_showAverage != value) { _showAverage = value; Invalidate(); } }
        }

        public void SetEmptyHint(string value)
        {
            if (_emptyHint == value) return;
            _emptyHint = value; Invalidate();
        }

        /// <summary>更新图表数据，并在拖选期间保持当前时间轴稳定。</summary>
        /// <param name="data">最新接收到的绘图快照。</param>
        public void SetData(TelemetrySnapshot data)
        {
            /** 拖选时暂存新快照，避免鼠标起点和终点使用不同时间轴。 */
            if (_selecting) { _pendingData = data; return; }
            /** 未拖选时立即显示新快照。 */
            _data = data;
            /** 请求重绘可见曲线。 */
            Invalidate();
        }

        /// <summary>清除图表数据及当前选区。</summary>
        public void Clear()
        {
            /** 清除当前显示的快照。 */
            _data = null;
            /** 丢弃拖选期间暂存的快照。 */
            _pendingData = null;
            /** 同时移除旧选区。 */
            ClearSelection();
        }

        /// <summary>清除选区和对应统计。</summary>
        public void ClearSelection()
        {
            /** 不再将鼠标移动解释为选区拖动。 */
            _selecting = false;
            /** 释放鼠标捕获。 */
            Capture = false;
            /** 中途取消拖选时也要显示期间到来的最新快照。 */
            if (_pendingData != null)
            {
                /** 应用最后一次暂存的实时数据。 */
                _data = _pendingData;
                /** 防止后续拖选误用旧快照。 */
                _pendingData = null;
            }
            /** 隐藏选区边界。 */
            _selectionStartX = _selectionEndX = -1;
            /** 清除选区统计。 */
            _rangeStatistics = null;
            /** 清除已缓存的选区显示项目。 */
            _selectionItems = new string[0];
            /** 不再向辅助技术暴露旧选区统计。 */
            AccessibleDescription = String.Empty;
            /** 立即更新图表。 */
            Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _data != null && _data.Points != null && _data.Points.Length > 0)
            {
                Rectangle plot = PlotBounds;
                if (plot.Contains(e.Location))
                {
                    Focus();
                    Capture = true;
                    _selecting = true;
                    _selectionStartX = _selectionEndX = Clamp(e.X, plot.Left, plot.Right);
                    _rangeStatistics = null;
                    /** 新拖选尚未完成时移除旧统计的显示和辅助说明。 */
                    _selectionItems = new string[0];
                    /** 清除上一选区的无障碍文字。 */
                    AccessibleDescription = String.Empty;
                    /** 新的拖选尚未完成时清除旧选区对应的操作状态。 */
                    if (SelectionStarted != null) SelectionStarted();
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            _hoverX = e.X;
            if (_selecting)
            {
                Rectangle plot = PlotBounds;
                _selectionEndX = Clamp(e.X, plot.Left, plot.Right);
            }
            Invalidate();
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_selecting && e.Button == MouseButtons.Left)
            {
                _selectionEndX = Clamp(e.X, PlotBounds.Left, PlotBounds.Right);
                _selecting = false;
                Capture = false;
                DateTime startUtc, endUtc;
                GetSelectionTimes(out startUtc, out endUtc);
                if (endUtc > startUtc && RangeSelected != null)
                    RangeSelected(startUtc, endUtc, _metric);
                /** 拖选完成后再切换到期间收到的最新快照。 */
                if (_pendingData != null)
                {
                    /** 恢复实时曲线更新。 */
                    _data = _pendingData;
                    /** 清除已经应用的暂存快照。 */
                    _pendingData = null;
                }
                /** 按选区的实际时间重新绘制。 */
                Invalidate();
            }
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta != 0 && WindowScrollRequested != null)
                WindowScrollRequested(e.Delta / 120 == 0 ? (e.Delta > 0 ? 1 : -1) : e.Delta / 120);
        }
        protected override void OnMouseLeave(EventArgs e) { _hoverX = -1; Invalidate(); base.OnMouseLeave(e); }

        public event Action<int> WindowScrollRequested;
        /// <summary>用户开始绘制新的时间选区。</summary>
        public event Action SelectionStarted;
        public event Action<DateTime, DateTime, ChartMetric> RangeSelected;

        public RangeStatistics SelectedStatistics { get { return _rangeStatistics; } }

        public void SetRangeStatistics(RangeStatistics statistics)
        {
            _rangeStatistics = statistics;
            /** 仅在选区改变时格式化统计，避免实时刷新重复生成文字。 */
            _selectionItems = BuildSelectionItems(statistics, _metric);
            /** 向辅助技术提供与画面一致的完整选区信息。 */
            AccessibleDescription = String.Join("，", _selectionItems);
            Invalidate();
        }

        /// <summary>生成选区时长、累计值及原有测量统计的显示项目。</summary>
        /// <param name="statistics">实际选区的样本统计。</param>
        /// <param name="metric">当前曲线的测量指标。</param>
        /// <returns>按显示顺序排列的选区信息。</returns>
        private static string[] BuildSelectionItems(RangeStatistics statistics, ChartMetric metric)
        {
            /** 没有选区时不显示统计项目。 */
            if (statistics == null) return new string[0];
            /** 按重要性依次添加统计项目。 */
            List<string> items = new List<string>();
            /** 历史边界不精确时明确提示整组选区统计。 */
            items.Add(statistics.IsApproximate ? "选区（边界近似）" : "选区");
            /** 显示用户拖选的完整时间长度。 */
            items.Add("时长 " + FormatSelectionDuration(statistics.EndUtc - statistics.StartUtc));
            /** 电量使用设备累计读数的首尾差值。 */
            items.Add("电量 " + FormatSelectedCounter(statistics.ChargeAh, statistics.Count, "Ah"));
            /** 能量单独判断可靠性并选择合适单位。 */
            items.Add("能量 " + FormatSelectedCounter(statistics.EnergyWh, statistics.Count, "Wh"));
            /** 显示参与统计的实际样本数。 */
            items.Add(statistics.Count + " 点");
            /** 没有样本时不虚构平均值或极值。 */
            if (statistics.Count == 0) { items.Add("无数据"); return items.ToArray(); }
            /** 单个样本无法形成可靠的累计差值。 */
            if (statistics.Count == 1) items.Add("数据不足");
            /** 按当前曲线指标选择统计单位。 */
            string baseUnit = metric == ChartMetric.Current ? "A" : metric == ChartMetric.Power ? "W" : "V";
            /** 保留原先的平均值、最大值和最小值。 */
            items.Add("平均 " + DisplayUnits.Format(statistics.Average, baseUnit).Text);
            /** 最大值与平均值可以采用不同前缀。 */
            items.Add("最大 " + DisplayUnits.Format(statistics.Maximum, baseUnit).Text);
            /** 最小值同样保留真实读数。 */
            items.Add("最小 " + DisplayUnits.Format(statistics.Minimum, baseUnit).Text);
            /** 返回固定顺序的显示项目。 */
            return items.ToArray();
        }

        /// <summary>格式化可靠的累计差值或相应的不可用状态。</summary>
        /// <param name="value">可用时为设备累计值首尾差。</param>
        /// <param name="count">选区包含的样本数。</param>
        /// <param name="unit">累计值的基本单位。</param>
        /// <returns>适合直接显示的累计值或状态文字。</returns>
        private static string FormatSelectedCounter(double? value, long count, string unit)
        {
            /** 可靠差值沿用主界面的自动单位换算。 */
            if (value.HasValue) return DisplayUnits.Format(value.Value, unit).Text;
            /** 样本不足时显示占位符，出现异常或重置时明确显示不可用。 */
            return count < 2 ? "—" : "不可用";
        }

        /// <summary>按选区长度选择易读的时间单位。</summary>
        /// <param name="duration">用户拖选的时间跨度。</param>
        /// <returns>带时间单位的选区时长。</returns>
        private static string FormatSelectionDuration(TimeSpan duration)
        {
            /** 使用绝对值兼容反向拖动形成的时间范围。 */
            double seconds = Math.Abs(duration.TotalSeconds);
            /** 亚毫秒范围使用微秒显示，避免变成零。 */
            if (seconds < 0.001) return (seconds * 1000000).ToString("0.##", CultureInfo.InvariantCulture) + " μs";
            /** 一秒以内使用毫秒显示。 */
            if (seconds < 1) return (seconds * 1000).ToString("0.##", CultureInfo.InvariantCulture) + " ms";
            /** 一分钟以内使用秒显示。 */
            if (seconds < 60) return seconds.ToString("0.##", CultureInfo.InvariantCulture) + " 秒";
            /** 一小时以内使用分钟显示。 */
            if (seconds < 3600) return (seconds / 60).ToString("0.##", CultureInfo.InvariantCulture) + " 分";
            /** 一天以内使用小时显示。 */
            if (seconds < 86400) return (seconds / 3600).ToString("0.##", CultureInfo.InvariantCulture) + " 小时";
            /** 更长的选区使用天数显示。 */
            return (seconds / 86400).ToString("0.##", CultureInfo.InvariantCulture) + " 天";
        }

        private Rectangle PlotBounds
        {
            get { return new Rectangle(64, 22, Math.Max(1, Width - 91), Math.Max(1, Height - 57)); }
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private void GetSelectionTimes(out DateTime startUtc, out DateTime endUtc)
        {
            Rectangle plot = PlotBounds;
            double ticks = (_data.EndUtc - _data.StartUtc).Ticks;
            double startOffset = Math.Max(0, Math.Min(1, (_selectionStartX - plot.Left) / (double)plot.Width)) * ticks;
            double endOffset = Math.Max(0, Math.Min(1, (_selectionEndX - plot.Left) / (double)plot.Width)) * ticks;
            DateTime first = _data.StartUtc.AddTicks((long)Math.Min(startOffset, endOffset));
            DateTime last = _data.StartUtc.AddTicks((long)Math.Max(startOffset, endOffset));
            startUtc = first;
            endUtc = last;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 130 || Height < 100) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle plot = PlotBounds;
            Color trace = _metric == ChartMetric.Current ? Theme.Lime : _metric == ChartMetric.Power ? Theme.Amber : Theme.Cyan;
            string baseUnit = _metric == ChartMetric.Current ? "A" : _metric == ChartMetric.Power ? "W" : "V";
            ChartSample[] samples = _data == null ? new ChartSample[0] : _data.Points;
            /** 指标切换后不绘制属于上一个指标的均值。 */
            AveragePoint[] averages = _showAverage && _data != null && _data.AverageMetric == _metric &&
                _data.AveragePoints != null ? _data.AveragePoints : new AveragePoint[0];
            double min = Double.MaxValue, max = Double.MinValue;
            foreach (ChartSample sample in samples)
            {
                double value = sample.Value(_metric);
                min = Math.Min(min, value); max = Math.Max(max, value);
            }
            /** 可见均值可能受窗口外历史样本影响，需要纳入纵轴范围。 */
            foreach (AveragePoint point in averages)
            {
                /** 保证平均线不会被原始样本范围裁掉。 */
                min = Math.Min(min, point.Value);
                /** 同时容纳高于原始样本的平均值。 */
                max = Math.Max(max, point.Value);
            }
            double lower = 0, upper = 1;
            if (samples.Length > 0 && (min != 0 || max != 0))
            {
                double span = max - min;
                // 按实际量级扩展恒定读数，避免固定跨度淹没 μA、mV 级信号。
                if (span == 0) span = Math.Abs(max) * 0.06;
                lower = min - span * 0.2; upper = max + span * 0.2;
                if (min >= 0) lower = Math.Max(0, lower);
            }
            // 同一张曲线按整个可见范围选择单位，坐标和悬停值共用此倍率。
            _displayUnit = DisplayUnits.Select(samples.Length == 0 ? 0 : Math.Max(Math.Abs(lower), Math.Abs(upper)), baseUnit);
            using (Pen grid = new Pen(Color.FromArgb(29, 45, 52)))
            using (SolidBrush text = new SolidBrush(Theme.Muted))
            using (Font font = new Font("Segoe UI", 9F))
            {
                g.DrawString(_displayUnit.Symbol, font, text, plot.Left - 20, 0);
                for (int row = 0; row <= 4; row++)
                {
                    float y = plot.Top + plot.Height * row / 4F;
                    g.DrawLine(grid, plot.Left, y, plot.Right, y);
                    string value = samples.Length == 0 ? "—" : _displayUnit.FormatNumber(upper - (upper - lower) * row / 4, true);
                    SizeF size = g.MeasureString(value, font);
                    g.DrawString(value, font, text, plot.Left - size.Width - 10, y - size.Height / 2);
                }
                for (int col = 0; col <= 6; col++)
                {
                    float x = plot.Left + plot.Width * col / 6F;
                    g.DrawLine(grid, x, plot.Top, x, plot.Bottom);
                    string time = _data == null ? "--:--:--" : _data.StartUtc.AddTicks(
                        (_data.EndUtc - _data.StartUtc).Ticks * col / 6).ToLocalTime().ToString("HH:mm:ss");
                    SizeF size = g.MeasureString(time, font);
                    g.DrawString(time, font, text, x - size.Width / 2, plot.Bottom + 10);
                }
            }
            /** 在绘图区上方标明紫色虚线的含义。 */
            if (_showAverage) DrawAverageLegend(g, plot);
            if (samples.Length == 0)
            {
                /** 当前窗口没有曲线时保留空数据提示。 */
                DrawEmpty(g, plot, trace);
                /** 已选区间离开当前窗口后仍保留其统计结果。 */
                if (_selectionStartX >= 0 && _selectionEndX >= 0) DrawSelection(g, plot, trace);
                /** 没有曲线点时无需继续绘制。 */
                return;
            }
            PointF[] points = new PointF[samples.Length];
            double ticks = Math.Max(1, (_data.EndUtc - _data.StartUtc).Ticks);
            for (int i = 0; i < samples.Length; i++)
            {
                points[i] = new PointF(
                    plot.Left + (float)((samples[i].TimeUtc - _data.StartUtc).Ticks / ticks * plot.Width),
                    plot.Bottom - (float)((samples[i].Value(_metric) - lower) / (upper - lower) * plot.Height));
            }
            GraphicsState state = g.Save();
            g.SetClip(Rectangle.Inflate(plot, 5, 5));
            /** 统计原始曲线在屏幕上的纵向行程，识别高频密集波动。 */
            double verticalTravel = 0;
            /** 相邻点之间的纵向跨度越大，抗锯齿填充的开销越高。 */
            for (int i = 1; i < points.Length; i++)
                verticalTravel += Math.Abs(points[i].Y - points[i - 1].Y);
            /** 判断曲线是否存在大量高频波动。 */
            bool denseTrace = verticalTravel > plot.Height * 96.0;
            /** 密集曲线使用快速绘制，平缓曲线继续保持原有抗锯齿效果。 */
            if (denseTrace) g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush dot = new SolidBrush(trace))
            {
                if (points.Length > 1)
                {
                    using (GraphicsPath area = new GraphicsPath())
                    using (LinearGradientBrush fill = new LinearGradientBrush(plot,
                        Color.FromArgb(52, trace), Color.FromArgb(0, trace), LinearGradientMode.Vertical))
                    using (Pen line = new Pen(trace, 1.8F))
                    using (Pen glow = new Pen(Color.FromArgb(24, trace), 6F))
                    {
                        area.AddLines(points);
                        area.AddLine(points[points.Length - 1], new PointF(points[points.Length - 1].X, plot.Bottom));
                        area.AddLine(new PointF(points[0].X, plot.Bottom), points[0]);
                        area.CloseFigure();
                        g.FillPath(fill, area);
                        line.LineJoin = LineJoin.Round;
                        /** 密集曲线省去重复覆盖的光晕，保留全部原始曲线点。 */
                        if (!denseTrace) g.DrawLines(glow, points);
                        /** 无论密度如何都绘制原始曲线。 */
                        g.DrawLines(line, points);
                    }
                }
                PointF last = points[points.Length - 1];
                g.FillEllipse(dot, last.X - 3, last.Y - 3, 6, 6);
            }
            /** 平均线始终保持原有抗锯齿效果。 */
            g.SmoothingMode = SmoothingMode.AntiAlias;
            /** 在原始曲线上方叠加按原始样本计算的平均线。 */
            if (averages.Length > 0) DrawAverageLine(g, plot, averages, lower, upper, ticks);
            g.Restore(state);
            /** 鼠标读数先绘制，避免遮住后续显示的选区统计。 */
            if (_hoverX >= plot.Left && _hoverX <= plot.Right) DrawCursor(g, points, samples, plot, trace);
            if (_selectionStartX >= 0 && _selectionEndX >= 0)
                DrawSelection(g, plot, trace);
        }

        /// <summary>绘制移动平均线的颜色和时间窗口图例。</summary>
        /// <param name="graphics">图表绘图上下文。</param>
        /// <param name="plot">曲线绘图区。</param>
        private static void DrawAverageLegend(Graphics graphics, Rectangle plot)
        {
            /** 使用与曲线一致的紫色虚线。 */
            using (Pen line = new Pen(AverageColor, 2F) { DashStyle = DashStyle.Dash })
            /** 图例文字与平均线保持相同颜色。 */
            using (SolidBrush text = new SolidBrush(AverageColor))
            /** 使用较小字号避免占用绘图空间。 */
            using (Font font = new Font("Segoe UI", 8F))
            {
                /** 在右上角绘制虚线示例。 */
                graphics.DrawLine(line, plot.Right - 105, 10, plot.Right - 84, 10);
                /** 标注移动平均时间窗口。 */
                graphics.DrawString("均值 1 秒", font, text, plot.Right - 80, 1);
            }
        }

        /// <summary>在原始曲线上方绘制移动平均值。</summary>
        /// <param name="graphics">图表绘图上下文。</param>
        /// <param name="plot">曲线绘图区。</param>
        /// <param name="averages">按接收时间排列的平均点。</param>
        /// <param name="lower">纵轴下限。</param>
        /// <param name="upper">纵轴上限。</param>
        /// <param name="ticks">横轴表示的时间跨度。</param>
        private void DrawAverageLine(Graphics graphics, Rectangle plot, AveragePoint[] averages,
            double lower, double upper, double ticks)
        {
            /** 只为实际需要绘制的压缩结果分配坐标。 */
            PointF[] points = new PointF[averages.Length];
            /** 使用与原始曲线相同的时间轴和纵轴。 */
            for (int index = 0; index < averages.Length; index++)
            {
                /** 将接收时间和平均值转换为绘图坐标。 */
                points[index] = new PointF(
                    plot.Left + (float)((averages[index].TimeUtc - _data.StartUtc).Ticks / ticks * plot.Width),
                    plot.Bottom - (float)((averages[index].Value - lower) / (upper - lower) * plot.Height));
            }
            /** 虚线样式可与实线原始曲线区分。 */
            using (Pen line = new Pen(AverageColor, 2.2F) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round })
            /** 末尾圆点提示最新平均值。 */
            using (SolidBrush dot = new SolidBrush(AverageColor))
            {
                /** 至少有两个时间点时绘制平均曲线。 */
                if (points.Length > 1) graphics.DrawLines(line, points);
                /** 标记最后一个平均点。 */
                PointF last = points[points.Length - 1];
                /** 绘制最新平均值的位置。 */
                graphics.FillEllipse(dot, last.X - 2.5F, last.Y - 2.5F, 5, 5);
            }
        }

        private void DrawSelection(Graphics graphics, Rectangle plot, Color color)
        {
            int left = Clamp(Math.Min(_selectionStartX, _selectionEndX), plot.Left, plot.Right);
            int right = Clamp(Math.Max(_selectionStartX, _selectionEndX), plot.Left, plot.Right);
            /** 选区可能已随实时曲线移出当前时间窗口。 */
            bool selectionVisible = true;
            /** 松开鼠标后根据选区时间重算位置，使实时滚动时阴影跟随实际样本。 */
            if (!_selecting && _rangeStatistics != null && _data != null)
            {
                /** 当前窗口完全离开选区时隐藏阴影，但继续显示统计。 */
                selectionVisible = _rangeStatistics.EndUtc >= _data.StartUtc && _rangeStatistics.StartUtc <= _data.EndUtc;
                /** 使用当前快照的完整时间跨度。 */
                double ticks = Math.Max(1, (_data.EndUtc - _data.StartUtc).Ticks);
                /** 将选区起点映射到当前绘图区。 */
                double first = (_rangeStatistics.StartUtc - _data.StartUtc).Ticks / ticks;
                /** 将选区终点映射到当前绘图区。 */
                double last = (_rangeStatistics.EndUtc - _data.StartUtc).Ticks / ticks;
                /** 将越过窗口边缘的起点限制在绘图区。 */
                left = plot.Left + (int)(Math.Max(0, Math.Min(1, first)) * plot.Width);
                /** 将越过窗口边缘的终点限制在绘图区。 */
                right = plot.Left + (int)(Math.Max(0, Math.Min(1, last)) * plot.Width);
            }
            if (selectionVisible && (_selecting || _rangeStatistics != null))
            {
                using (SolidBrush shade = new SolidBrush(Color.FromArgb(32, color)))
                using (Pen edge = new Pen(Color.FromArgb(170, color)) { DashStyle = DashStyle.Dash })
                {
                    graphics.FillRectangle(shade, left, plot.Top, Math.Max(1, right - left), plot.Height);
                    graphics.DrawLine(edge, left, plot.Top, left, plot.Bottom);
                    graphics.DrawLine(edge, right, plot.Top, right, plot.Bottom);
                }
            }

            /** 尚未完成选区时不显示统计面板。 */
            if (_selectionItems.Length == 0) return;
            /** 使用较大字号，避免累计信息难以辨认。 */
            using (Font font = new Font("Segoe UI", 10F, FontStyle.Bold))
            using (SolidBrush text = new SolidBrush(Theme.Text))
            using (SolidBrush background = new SolidBrush(Theme.SurfaceRaised))
            {
                /** 逐项换行，避免小窗口中单行统计被截断。 */
                List<string> rows = new List<string>();
                /** 为面板左右边距预留空间。 */
                int availableWidth = Math.Max(1, plot.Width - 28);
                /** 保存当前正在组合的文字行。 */
                string current = String.Empty;
                /** 依次将统计项目放入合适的行。 */
                foreach (string item in _selectionItems)
                {
                    /** 项目之间使用适当间距。 */
                    string candidate = current.Length == 0 ? item : current + "   " + item;
                    /** 当前行放不下新项目时先结束这一行。 */
                    if (current.Length > 0 && graphics.MeasureString(candidate, font).Width > availableWidth)
                    {
                        /** 保存已经排好的整行。 */
                        rows.Add(current);
                        /** 新项目从下一行开始。 */
                        current = item;
                    }
                    /** 当前行仍有空间时继续合并项目。 */
                    else current = candidate;
                }
                /** 保存最后一行。 */
                if (current.Length > 0) rows.Add(current);
                /** 根据每行实际换行后的尺寸计算面板大小。 */
                float height = 0;
                /** 保存最宽的一行，避免面板过度遮挡曲线。 */
                float width = 0;
                /** 逐行测量显示区域。 */
                foreach (string row in rows)
                {
                    /** 过长的单个项目也允许在限定宽度内换行。 */
                    SizeF size = graphics.MeasureString(row, font, availableWidth);
                    /** 累计该行高度。 */
                    height += size.Height;
                    /** 记录所有行中的最大宽度。 */
                    width = Math.Max(width, size.Width);
                }
                /** 将背景限制在绘图区内。 */
                RectangleF badge = new RectangleF(plot.Left + 7, plot.Top + 7,
                    Math.Min(plot.Width - 14, width + 14), Math.Min(plot.Height - 14, height + 10));
                /** 绘制不透明背景以保持文字清晰。 */
                using (GraphicsPath path = Ui.RoundRect(Rectangle.Round(badge), 4))
                    graphics.FillPath(background, path);
                /** 从面板顶部开始绘制每行。 */
                float y = badge.Y + 5;
                /** 各行使用测量时相同的限定宽度。 */
                foreach (string row in rows)
                {
                    /** 获取该行可能自动换行后的高度。 */
                    float rowHeight = graphics.MeasureString(row, font, availableWidth).Height;
                    /** 将文字限制在面板内部，避免覆盖坐标轴。 */
                    RectangleF area = new RectangleF(badge.X + 7, y, availableWidth,
                        Math.Max(0, Math.Min(rowHeight, badge.Bottom - y - 5)));
                    /** 仍有可用高度时绘制整行。 */
                    if (area.Height > 0) graphics.DrawString(row, font, text, area);
                    /** 移动到下一行。 */
                    y += rowHeight;
                }
            }
        }

        private void DrawEmpty(Graphics g, Rectangle plot, Color color)
        {
            int x = plot.Left + plot.Width / 2, y = plot.Top + plot.Height / 2 - 15;
            /** 已有测量数据但当前历史区间为空时显示明确提示。 */
            string hint = _data != null && _data.Latest != null ? "当前时间范围没有数据" : _emptyHint;
            using (Pen pen = new Pen(Color.FromArgb(65, color), 1))
            using (SolidBrush dot = new SolidBrush(color))
            using (SolidBrush brush = new SolidBrush(Theme.Muted))
            using (Font font = new Font("Segoe UI", 10F))
            {
                g.DrawEllipse(pen, x - 21, y - 21, 42, 42);
                g.DrawEllipse(pen, x - 12, y - 12, 24, 24);
                g.FillEllipse(dot, x - 3, y - 3, 6, 6);
                SizeF size = g.MeasureString(hint, font);
                g.DrawString(hint, font, brush, x - size.Width / 2, y + 32);
            }
        }

        private void DrawCursor(Graphics g, PointF[] points, ChartSample[] samples, Rectangle plot, Color color)
        {
            int nearest = 0;
            for (int i = 1; i < points.Length; i++)
                if (Math.Abs(points[i].X - _hoverX) < Math.Abs(points[nearest].X - _hoverX)) nearest = i;
            PointF point = points[nearest];
            using (Pen cross = new Pen(Color.FromArgb(100, color)) { DashStyle = DashStyle.Dash })
            using (SolidBrush dot = new SolidBrush(color))
            using (SolidBrush text = new SolidBrush(Theme.Text))
            using (Font font = new Font("Segoe UI", 8.5F))
            {
                g.DrawLine(cross, point.X, plot.Top, point.X, plot.Bottom);
                g.FillEllipse(dot, point.X - 4, point.Y - 4, 8, 8);
                string label = samples[nearest].TimeUtc.ToLocalTime().ToString("HH:mm:ss.fff") +
                    "   " + _displayUnit.FormatNumber(samples[nearest].Value(_metric), false) + " " + _displayUnit.Symbol;
                SizeF size = g.MeasureString(label, font);
                int x = Math.Max(plot.Left, Math.Min(plot.Right - (int)size.Width - 18, (int)point.X - 70));
                Rectangle bubble = new Rectangle(x, plot.Top + 7, (int)size.Width + 18, (int)size.Height + 13);
                Ui.DrawRoundRect(g, bubble, 5, Theme.SurfaceRaised);
                g.DrawString(label, font, text, bubble.X + 9, bubble.Y + 6);
            }
        }

    }
}
