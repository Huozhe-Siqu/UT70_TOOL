using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Xml;

namespace UT70Dashboard
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(10, 16, 23);
        public static readonly Color Surface = Color.FromArgb(18, 27, 36);
        public static readonly Color SurfaceRaised = Color.FromArgb(28, 42, 52);
        public static readonly Color Border = Color.FromArgb(42, 60, 70);
        public static readonly Color Text = Color.FromArgb(235, 243, 244);
        public static readonly Color Muted = Color.FromArgb(158, 177, 187);
        public static readonly Color Faint = Color.FromArgb(115, 136, 146);
        public static readonly Color Cyan = Color.FromArgb(85, 225, 205);
        public static readonly Color Lime = Color.FromArgb(191, 230, 135);
        public static readonly Color Blue = Color.FromArgb(108, 167, 255);
        public static readonly Color Amber = Color.FromArgb(247, 177, 83);
        public static readonly Color Red = Color.FromArgb(255, 111, 111);
    }

    internal static class Ui
    {
        public static Label Label(string text, float size, Color color, FontStyle style)
        {
            return new BufferedLabel
            {
                Text = text,
                ForeColor = color,
                BackColor = Color.Empty,
                Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
                AutoSize = true,
                UseCompatibleTextRendering = false,
                Margin = Padding.Empty
            };
        }

        public static void DrawRoundRect(Graphics graphics, Rectangle rect, int radius, Color color)
        {
            using (GraphicsPath path = RoundRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
                graphics.FillPath(brush, path);
        }

        public static GraphicsPath RoundRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            radius = Math.Max(1, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class BufferedLabel : Label
    {
        private string _displayText = String.Empty;

        public BufferedLabel()
        {
            // 继承父容器的不透明底色，在同一缓冲中完成擦除与文字绘制。
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public override string Text
        {
            get { return _displayText ?? String.Empty; }
            set
            {
                string next = value ?? String.Empty;
                if (Text == next) return;
                // 只更新绘制缓存，避免原生标签在 WM_SETTEXT 时先擦除正在显示的文字。
                _displayText = next;
                OnTextChanged(EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(brush, ClientRectangle);
            base.OnPaint(e);
        }
    }

    internal sealed class ReadoutValueLabel : Label
    {
        private string _displayText = String.Empty;
        /// <summary>文字过长时是否缩小字号以保留完整读数。</summary>
        public bool ScaleToFit { get; set; }

        public ReadoutValueLabel()
        {
            BackColor = Theme.Surface;
            AutoSize = false;
            AutoEllipsis = true;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            TextAlign = ContentAlignment.MiddleLeft;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
        }

        public override string Text
        {
            get { return _displayText; }
            set
            {
                string next = value ?? String.Empty;
                if (_displayText == next) return;
                _displayText = next;
                OnTextChanged(EventArgs.Empty);
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush background = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(background, ClientRectangle);
            if (_displayText.Length == 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

            RectangleF bounds = new RectangleF(Padding.Left, Padding.Top,
                Math.Max(0, ClientSize.Width - Padding.Horizontal),
                Math.Max(0, ClientSize.Height - Padding.Vertical));
            using (SolidBrush text = new SolidBrush(ForeColor))
            using (StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.Alignment = StringAlignment.Near;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = AutoEllipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                format.FormatFlags = StringFormatFlags.NoWrap;
                /** 普通读数沿用原有字号，避免改变其他标签的显示。 */
                if (!ScaleToFit)
                {
                    /** 使用原有字号绘制文字。 */
                    e.Graphics.DrawString(_displayText, Font, text, bounds, format);
                    /** 当前标签已经绘制完成。 */
                    return;
                }
                /** 测量完整文字的自然大小。 */
                SizeF measured = e.Graphics.MeasureString(_displayText, Font, PointF.Empty, format);
                /** 根据可用宽度和高度计算缩放比例。 */
                float scale = Math.Min(1F, Math.Min(Math.Max(1F, bounds.Width - 2F) / Math.Max(1F, measured.Width),
                    Math.Max(1F, bounds.Height - 2F) / Math.Max(1F, measured.Height)));
                /** 空间充足时保留原有字号。 */
                if (scale >= 1F)
                {
                    /** 使用原有字号绘制完整读数。 */
                    e.Graphics.DrawString(_displayText, Font, text, bounds, format);
                    /** 当前标签已经绘制完成。 */
                    return;
                }
                /** 空间不足时按比例缩小字号，不修改读数内容。 */
                using (Font fitted = new Font(Font.FontFamily, Math.Max(1F, Font.Size * scale * 0.98F), Font.Style, Font.Unit))
                {
                    /** 使用适配后的字号绘制完整读数。 */
                    e.Graphics.DrawString(_displayText, fitted, text, bounds, format);
                }
            }
        }
    }

    /// <summary>在同一个双缓冲控件中显示累计能量和电量。</summary>
    internal sealed class CumulativeReadout : Control
    {
        /// <summary>当前显示的累计能量和单位。</summary>
        private MeasurementText _energy = new MeasurementText("--.---", "Wh");
        /// <summary>当前显示的累计电量和单位。</summary>
        private MeasurementText _charge = new MeasurementText("--.---", "Ah");

        /// <summary>获取当前显示的累计能量。</summary>
        public MeasurementText Energy { get { return _energy; } }
        /// <summary>获取当前显示的累计电量。</summary>
        public MeasurementText Charge { get { return _charge; } }

        /// <summary>创建不依赖子标签的累计读数区域。</summary>
        public CumulativeReadout()
        {
            /** 跟随所在区域填满可用空间。 */
            Dock = DockStyle.Fill;
            /** 消除布局默认外边距。 */
            Margin = Padding.Empty;
            /** 使用与周围面板相同的不透明底色。 */
            BackColor = Theme.Surface;
            /** 向辅助技术标识当前区域。 */
            AccessibleName = "累计能量和电量";
            /** 在等待数据时为辅助技术提供完整占位读数。 */
            AccessibleDescription = "累计能量 --.--- Wh；累计电量 --.--- Ah";
            /** 在同一缓冲中完成背景和两个读数的绘制。 */
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
        }

        /// <summary>使用同一批测量值更新累计读数。</summary>
        /// <param name="energy">累计能量，单位为 Wh。</param>
        /// <param name="charge">累计电量，单位为 Ah。</param>
        public void SetReadings(double energy, double charge)
        {
            /** 统一换算数值和单位后一次提交显示。 */
            SetDisplay(DisplayUnits.Format(energy, "Wh"), DisplayUnits.Format(charge, "Ah"));
        }

        /// <summary>同时提交两个已经完成单位换算的读数。</summary>
        /// <param name="energy">累计能量显示内容。</param>
        /// <param name="charge">累计电量显示内容。</param>
        internal void SetDisplay(MeasurementText energy, MeasurementText charge)
        {
            /** 显示内容不变时不请求重绘。 */
            if (_energy.Number == energy.Number && _energy.Unit == energy.Unit &&
                _charge.Number == charge.Number && _charge.Unit == charge.Unit) return;
            /** 更新完整的能量读数。 */
            _energy = energy;
            /** 更新完整的电量读数。 */
            _charge = charge;
            /** 同步辅助技术可读取的两项数值与单位。 */
            AccessibleDescription = "累计能量 " + _energy.Text + "；累计电量 " + _charge.Text;
            /** 一次请求重绘，避免更新文字时触发布局。 */
            Invalidate();
        }

        /// <summary>恢复等待测量时的默认读数。</summary>
        public void Clear()
        {
            /** 同时清除两个读数并恢复基础单位。 */
            SetDisplay(new MeasurementText("--.---", "Wh"), new MeasurementText("--.---", "Ah"));
        }

        /// <summary>在一帧内绘制背景、累计值和分隔线。</summary>
        /// <param name="e">当前绘图参数。</param>
        protected override void OnPaint(PaintEventArgs e)
        {
            /** 先在缓冲区绘制整个不透明底色。 */
            using (SolidBrush background = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(background, ClientRectangle);
            /** 空尺寸时无需绘制文字。 */
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            /** 将上下两行分别分配给能量和电量。 */
            float rowHeight = ClientSize.Height / 2F;
            /** 绘制累计能量。 */
            DrawRow(e.Graphics, "累计能量", _energy, 0, rowHeight, Theme.Cyan);
            /** 绘制累计电量。 */
            DrawRow(e.Graphics, "累计电量", _charge, rowHeight, rowHeight, Theme.Lime);
            /** 用细分隔线区分两个读数。 */
            using (Pen divider = new Pen(Theme.Border))
                e.Graphics.DrawLine(divider, 0, rowHeight, Width, rowHeight);
            /** 保留控件的标准绘制事件。 */
            base.OnPaint(e);
        }

        /// <summary>绘制一行名称、数值和单位。</summary>
        /// <param name="graphics">目标绘图画布。</param>
        /// <param name="title">当前读数的名称。</param>
        /// <param name="reading">已经换算的数值和单位。</param>
        /// <param name="top">当前行的顶部坐标。</param>
        /// <param name="height">当前行的高度。</param>
        /// <param name="accent">单位文字的强调色。</param>
        private void DrawRow(Graphics graphics, string title, MeasurementText reading, float top, float height, Color accent)
        {
            /** 根据显示缩放比例确定名称和单位的预留宽度。 */
            float scale = graphics.DpiX / 96F;
            /** 名称区域不超过控件宽度的三分之一。 */
            float titleWidth = Math.Min(76F * scale, Width * 0.32F);
            /** 为带前缀的单位预留固定空间。 */
            float unitWidth = Math.Min(46F * scale, Width * 0.20F);
            /** 数值使用剩余宽度，并保留少量间隔。 */
            RectangleF numberBounds = new RectangleF(titleWidth, top, Math.Max(1, Width - titleWidth - unitWidth - 8F * scale), height);
            /** 绘制左侧名称和右侧单位。 */
            using (SolidBrush muted = new SolidBrush(Theme.Muted))
            using (SolidBrush text = new SolidBrush(Theme.Text))
            using (SolidBrush colored = new SolidBrush(accent))
            using (Font captionFont = new Font("Segoe UI", 9F, FontStyle.Regular))
            using (Font unitFont = new Font("Segoe UI", 9F, FontStyle.Bold))
            using (Font numberFont = new Font("Consolas", 24F, FontStyle.Bold))
            using (StringFormat near = (StringFormat)StringFormat.GenericTypographic.Clone())
            using (StringFormat far = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                /** 所有文字都在当前行垂直居中。 */
                near.LineAlignment = far.LineAlignment = StringAlignment.Center;
                /** 数值靠右排列，方便比较变化。 */
                far.Alignment = StringAlignment.Far;
                /** 数值保持单行，不使用省略号。 */
                near.FormatFlags = far.FormatFlags = StringFormatFlags.NoWrap;
                /** 绘制读数名称。 */
                graphics.DrawString(title, captionFont, muted, new RectangleF(0, top, titleWidth, height), near);
                /** 绘制当前单位。 */
                graphics.DrawString(reading.Unit, unitFont, colored,
                    new RectangleF(Width - unitWidth, top, unitWidth, height), near);
                /** 测量数值以便在狭窄窗口中完整显示。 */
                SizeF measured = graphics.MeasureString(reading.Number, numberFont, PointF.Empty, far);
                /** 仅在宽度或高度不足时缩小字号。 */
                float fit = Math.Min(1F, Math.Min(Math.Max(1F, numberBounds.Width - 2F) / Math.Max(1F, measured.Width),
                    Math.Max(1F, numberBounds.Height - 2F) / Math.Max(1F, measured.Height)));
                /** 空间充足时使用正常字号。 */
                if (fit >= 1F) graphics.DrawString(reading.Number, numberFont, text, numberBounds, far);
                /** 空间不足时保持全部数字和符号可见。 */
                else
                {
                    /** 生成适配当前空间的字体。 */
                    using (Font fitted = new Font(numberFont.FontFamily, Math.Max(1F, numberFont.Size * fit * 0.98F), numberFont.Style))
                        graphics.DrawString(reading.Number, fitted, text, numberBounds, far);
                }
            }
        }
    }

    internal sealed class TaskbarReadoutForm : Form
    {
        private string _currentText = "-- A";
        private string _chargeText = "-- Ah";
        /// <summary>当前数据不可用时显示的状态；空字符串表示数据有效。</summary>
        private string _statusText = "未连接";
        private Point _dragStart;
        private Point _formStart;
        private bool _dragging;
        private bool _vertical;
        /// <summary>是否使用图标加电流的紧凑布局。</summary>
        private bool _compact = true;
        private bool _loadingSettings;
        private readonly ContextMenuStrip _opacityMenu;
        private readonly string _settingsPath;
        private bool _hasSavedLocation;
        /// <summary>用户选定的显示器接口标识。</summary>
        private string _savedScreenInterfaceId = String.Empty;
        /// <summary>旧设置或接口标识不可用时的显示设备名称。</summary>
        private string _savedScreenDeviceName = String.Empty;
        /// <summary>用户保存的原始屏幕坐标。</summary>
        private Point _savedLocation;
        /// <summary>相对于目标显示器左上角的保存位置。</summary>
        private Point _savedScreenOffset;
        /// <summary>设置中是否记录了相对显示器的坐标。</summary>
        private bool _hasSavedScreenOffset;
        /// <summary>目标暂时离线时正在使用临时显示位置。</summary>
        private bool _usingFallbackLocation;

        public string CurrentText { get { return _currentText; } }
        public string ChargeText { get { return _chargeText; } }
        public bool IsVertical { get { return _vertical; } }
        /// <summary>获取当前是否显示紧凑图标。</summary>
        public bool IsCompact { get { return _compact; } }
        /// <summary>获取紧凑图标实际显示的电流或状态。</summary>
        public string DisplayText { get { return _statusText.Length == 0 ? _currentText : _statusText; } }
        public int OpacityPercent { get { return (int)Math.Round(Opacity * 100); } }

        public TaskbarReadoutForm() : this(GetDefaultSettingsPath()) { }

        internal TaskbarReadoutForm(string settingsPath)
        {
            _settingsPath = settingsPath;
            FormBorderStyle = FormBorderStyle.None;
            /** 放宽系统最小窗口尺寸，防止紧凑图标在显示时被强制加宽。 */
            MinimumSize = new Size(1, 1);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Theme.Back;
            /** 为辅助技术提供悬浮窗的用途。 */
            AccessibleName = "UT70 电流";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _opacityMenu = new ContextMenuStrip
            {
                BackColor = Theme.SurfaceRaised,
                ForeColor = Theme.Text,
                ShowImageMargin = false
            };
            /** 右键菜单保留原有布局，并提供紧凑图标入口。 */
            ToolStripMenuItem compactOption = new ToolStripMenuItem("电流图标");
            /** 横向布局继续显示电流与累计电量。 */
            ToolStripMenuItem horizontalOption = new ToolStripMenuItem("横向布局");
            /** 纵向布局继续显示电流与累计电量。 */
            ToolStripMenuItem verticalOption = new ToolStripMenuItem("纵向布局");
            /** 通过菜单切换紧凑图标。 */
            compactOption.Click += delegate { SetCompact(); };
            /** 通过菜单切换横向布局。 */
            horizontalOption.Click += delegate { SetVertical(false); };
            /** 通过菜单切换纵向布局。 */
            verticalOption.Click += delegate { SetVertical(true); };
            /** 将布局选项加入悬浮窗菜单。 */
            _opacityMenu.Items.Add(compactOption);
            /** 添加横向布局选项。 */
            _opacityMenu.Items.Add(horizontalOption);
            /** 添加纵向布局选项。 */
            _opacityMenu.Items.Add(verticalOption);
            /** 将透明度选项放入子菜单，避免与布局选项混淆。 */
            ToolStripMenuItem opacityOption = new ToolStripMenuItem("透明度");
            foreach (int percent in new int[] { 100, 85, 70, 55 })
            {
                int selectedPercent = percent;
                ToolStripMenuItem item = new ToolStripMenuItem(percent + "%")
                {
                    Checked = percent == 100,
                    CheckOnClick = false
                };
                item.Click += delegate
                {
                    Opacity = selectedPercent / 100.0;
                    foreach (ToolStripItem menuItem in opacityOption.DropDownItems)
                    {
                        ToolStripMenuItem option = menuItem as ToolStripMenuItem;
                        if (option != null) option.Checked = option == item;
                    }
                    SaveSettings();
                };
                /** 每个透明度选项只影响悬浮窗。 */
                opacityOption.DropDownItems.Add(item);
            }
            /** 添加分隔线和透明度子菜单。 */
            _opacityMenu.Items.Add(new ToolStripSeparator());
            /** 添加透明度入口。 */
            _opacityMenu.Items.Add(opacityOption);
            /** 隐藏后仍可通过系统托盘图标重新显示。 */
            ToolStripMenuItem hideOption = new ToolStripMenuItem("隐藏悬浮窗");
            /** 隐藏操作不会关闭设备连接。 */
            hideOption.Click += delegate { Hide(); };
            /** 将隐藏入口加入菜单。 */
            _opacityMenu.Items.Add(hideOption);
            /** 打开菜单时反映当前布局及实际透明度。 */
            _opacityMenu.Opening += delegate
            {
                /** 标记紧凑图标是否正在显示。 */
                compactOption.Checked = _compact;
                /** 标记横向布局是否正在显示。 */
                horizontalOption.Checked = !_compact && !_vertical;
                /** 标记纵向布局是否正在显示。 */
                verticalOption.Checked = !_compact && _vertical;
                /** 根据当前透明度更新子菜单勾选。 */
                foreach (ToolStripItem menuItem in opacityOption.DropDownItems)
                {
                    /** 忽略非选项项目。 */
                    ToolStripMenuItem option = menuItem as ToolStripMenuItem;
                    /** 与当前透明度相同的选项显示勾选。 */
                    if (option != null) option.Checked = option.Text == OpacityPercent + "%";
                }
            };

            ActionButton orientationButton = new ActionButton
            {
                Text = "↕", Font = new Font("Segoe UI", 8F, FontStyle.Regular),
                Size = new Size(22, 20), Location = new Point(235, 5),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = Padding.Empty
            };
            orientationButton.Click += delegate { SetVertical(!_vertical); };
            Controls.Add(orientationButton);

            ActionButton closeButton = new ActionButton
            {
                Text = "×", Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Size = new Size(22, 20), Location = new Point(259, 5),
                Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = Padding.Empty
            };
            closeButton.Click += delegate { Hide(); };
            Controls.Add(closeButton);

            LoadSettings();
            /** 按已保存的布局初始化窗口尺寸和按钮。 */
            ApplyLayout();
            /** 初始化辅助技术可读取的状态。 */
            AccessibleDescription = DisplayText;
        }

        /// <summary>切换到保留电流和累计电量的原有布局。</summary>
        /// <param name="vertical">为真时选择纵向布局，否则选择横向布局。</param>
        public void SetVertical(bool vertical)
        {
            /** 布局未变化时不重复调整窗口。 */
            if (!_compact && _vertical == vertical) return;
            /** 选择原有布局时退出紧凑模式。 */
            _compact = false;
            _vertical = vertical;
            /** 根据新布局设置尺寸及按钮。 */
            ApplyLayout();
            if (!_loadingSettings) SaveSettings();
        }

        /// <summary>切换到只显示充电图标与电流的紧凑布局。</summary>
        public void SetCompact()
        {
            /** 当前已经是紧凑布局时不重复调整窗口。 */
            if (_compact) return;
            /** 启用紧凑布局并应用尺寸。 */
            _compact = true;
            /** 刷新窗口布局。 */
            ApplyLayout();
            /** 保存用户主动选择的显示模式。 */
            if (!_loadingSettings) SaveSettings();
        }

        /// <summary>应用当前模式对应的窗口尺寸、底色和按钮。</summary>
        private void ApplyLayout()
        {
            /** 紧凑图标采用接近系统状态栏的浅色背景。 */
            BackColor = _compact ? Color.FromArgb(235, 235, 237) : Theme.Back;
            /** 保留原有布局尺寸，并为图标留出横向电流文字。 */
            Size = _compact ? new Size(112, 88) : _vertical ? new Size(124, 228) : new Size(286, 68);
            /** 紧凑模式通过右键菜单操作，避免按钮遮挡图标。 */
            Control orientation = Controls[0];
            /** 获取原有关闭按钮。 */
            Control close = Controls[1];
            /** 仅在原有布局显示方向按钮。 */
            orientation.Visible = !_compact;
            /** 仅在原有布局显示关闭按钮。 */
            close.Visible = !_compact;
            /** 使原有方向按钮贴近右上角。 */
            orientation.Location = new Point(Width - 48, 5);
            /** 使原有关闭按钮贴近右上角。 */
            close.Location = new Point(Width - 24, 5);
            /** 重绘当前布局。 */
            Invalidate();
        }

        /// <summary>更新电流和累计电量读数。</summary>
        /// <param name="current">带单位的电流文字。</param>
        /// <param name="charge">带单位的累计电量文字。</param>
        public void SetReadings(string current, string charge)
        {
            current = current ?? String.Empty;
            charge = charge ?? String.Empty;
            if (_currentText == current && _chargeText == charge) return;
            _currentText = current;
            _chargeText = charge;
            /** 辅助技术读取与紧凑图标相同的有效文字。 */
            AccessibleDescription = DisplayText;
            Invalidate();
        }

        /// <summary>设置当前数据不可用的原因。</summary>
        /// <param name="status">状态文字；空字符串表示数据有效。</param>
        public void SetStatus(string status)
        {
            /** 将空引用统一视为有效数据状态。 */
            string next = status ?? String.Empty;
            /** 状态未变化时避免重复重绘。 */
            if (_statusText == next) return;
            /** 保存最新状态。 */
            _statusText = next;
            /** 同步辅助技术可读取的文字。 */
            AccessibleDescription = DisplayText;
            /** 立即替换可能过期的屏幕文字。 */
            Invalidate();
        }

        public void ShowAboveTaskbar(Rectangle workingArea)
        {
            /** 先按目标显示器或临时回退区域确定位置。 */
            PositionAboveTaskbar(workingArea);
            /** 尚未显示时显示悬浮窗。 */
            if (!Visible) Show();
        }

        /// <summary>恢复已保存的显示器位置，目标离线时使用临时位置。</summary>
        /// <param name="workingArea">目标离线或尚未保存位置时使用的工作区。</param>
        private void PositionAboveTaskbar(Rectangle workingArea)
        {
            /** 首次显示时使用调用方所在的工作区。 */
            if (!_hasSavedLocation)
            {
                /** 保持默认位置靠近任务栏。 */
                Location = new Point(workingArea.Right - Width - 16, workingArea.Bottom - Height - 12);
                /** 首次显示不属于已保存目标的临时回退。 */
                _usingFallbackLocation = false;
                /** 无需继续恢复保存位置。 */
                return;
            }
            /** 判断保存的设置是否包含明确的显示器目标。 */
            bool hasPreferred = !String.IsNullOrEmpty(_savedScreenInterfaceId) ||
                !String.IsNullOrEmpty(_savedScreenDeviceName);
            /** 优先使用物理显示器接口标识查找原目标。 */
            Screen target = hasPreferred
                ? TaskbarWidget.FindPreferredScreen(_savedScreenInterfaceId, _savedScreenDeviceName)
                : Screen.FromRectangle(new Rectangle(_savedLocation, Size));
            /** 原目标离线时只临时显示在当前工作区。 */
            if (target == null)
            {
                /** 标记临时回退，防止保存时覆盖目标与原始位置。 */
                _usingFallbackLocation = true;
                /** 将悬浮窗放在可用工作区内。 */
                Location = new Point(Math.Max(workingArea.Left, workingArea.Right - Width - 16),
                    Math.Max(workingArea.Top, workingArea.Bottom - Height - 12));
                /** 等待目标显示器重新连接。 */
                return;
            }
            /** 原目标可用时恢复相对于该显示器的保存位置。 */
            _usingFallbackLocation = false;
            /** 新设置使用相对坐标，旧设置继续使用原始绝对坐标。 */
            Point desired = _hasSavedScreenOffset
                ? new Point(target.Bounds.Left + _savedScreenOffset.X, target.Bounds.Top + _savedScreenOffset.Y)
                : _savedLocation;
            /** 将窗口限制在目标显示器的完整范围内。 */
            RestoreVisibleLocation(target.Bounds, desired);
        }

        /// <summary>显示器拓扑变化后恢复悬浮窗的原目标位置。</summary>
        internal void RestorePreferredScreenIfNeeded()
        {
            /** 用户正在拖动时不干扰其操作。 */
            if (_dragging || !_hasSavedLocation) return;
            /** 旧设置尚未识别显示器时保持原有行为。 */
            if (String.IsNullOrEmpty(_savedScreenInterfaceId) && String.IsNullOrEmpty(_savedScreenDeviceName)) return;
            /** 以当前可用工作区作为目标离线时的临时位置。 */
            PositionAboveTaskbar(Screen.FromControl(this).WorkingArea);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _dragStart = Cursor.Position;
                _formStart = Location;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                Point cursor = Cursor.Position;
                Location = new Point(_formStart.X + cursor.X - _dragStart.X,
                    _formStart.Y + cursor.Y - _dragStart.Y);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                /** 用户主动拖到其他位置时允许更新保存的目标显示器。 */
                if (_dragging && Location != _formStart)
                {
                    /** 将接下来的保存操作视为用户重新选择目标。 */
                    _hasSavedLocation = false;
                    /** 不再将当前位置视为自动回退。 */
                    _usingFallbackLocation = false;
                }
                _dragging = false;
                SaveSettings();
            }
            else if (e.Button == MouseButtons.Right) _opacityMenu.Show(this, e.Location);
            base.OnMouseUp(e);
        }

        private static string GetDefaultSettingsPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "UT70Dashboard", "taskbar-readout.xml");
        }

        private void LoadSettings()
        {
            if (String.IsNullOrEmpty(_settingsPath) || !File.Exists(_settingsPath)) return;
            _loadingSettings = true;
            try
            {
                XmlDocument document = new XmlDocument();
                document.Load(_settingsPath);
                XmlElement root = document.DocumentElement;
                if (root == null || root.Name != "taskbarReadout") return;

                bool vertical;
                /** 旧设置继续保存方向，但默认升级到紧凑图标。 */
                if (Boolean.TryParse(root.GetAttribute("vertical"), out vertical)) _vertical = vertical;

                /** 新设置显式记录用户选择的显示模式。 */
                bool compact;
                /** 缺少该字段时采用默认紧凑模式。 */
                if (Boolean.TryParse(root.GetAttribute("compact"), out compact)) _compact = compact;

                int opacityPercent;
                if (Int32.TryParse(root.GetAttribute("opacity"), out opacityPercent))
                {
                    opacityPercent = Math.Max(30, Math.Min(100, opacityPercent));
                    Opacity = opacityPercent / 100.0;
                }

                int x, y;
                if (Int32.TryParse(root.GetAttribute("x"), out x) && Int32.TryParse(root.GetAttribute("y"), out y))
                {
                    Location = new Point(x, y);
                    /** 保留目标原始坐标，避免离线时被临时位置覆盖。 */
                    _savedLocation = Location;
                    _hasSavedLocation = true;
                }
                /** 读取保存的显示器接口标识。 */
                _savedScreenInterfaceId = root.GetAttribute("screenInterfaceId");
                /** 读取旧设置或接口标识不可用时使用的设备名称。 */
                _savedScreenDeviceName = root.GetAttribute("screenDeviceName");
                /** 新设置记录相对于显示器边界的坐标。 */
                int offsetX, offsetY;
                /** 仅在两个坐标均有效时启用相对坐标恢复。 */
                if (Int32.TryParse(root.GetAttribute("screenOffsetX"), out offsetX) &&
                    Int32.TryParse(root.GetAttribute("screenOffsetY"), out offsetY))
                {
                    /** 保存相对位置以适应屏幕排列变化。 */
                    _savedScreenOffset = new Point(offsetX, offsetY);
                    /** 后续优先使用相对位置。 */
                    _hasSavedScreenOffset = true;
                }
            }
            catch (Exception) { }
            finally { _loadingSettings = false; }
        }

        /// <summary>将保存位置限制在目标显示器的完整范围内。</summary>
        /// <param name="screenBounds">目标显示器的完整屏幕范围。</param>
        /// <param name="desired">需要恢复的原始或相对位置。</param>
        private void RestoreVisibleLocation(Rectangle screenBounds, Point desired)
        {
            /** 限制横坐标，避免更换显示器后窗口移出屏幕。 */
            int maxX = Math.Max(screenBounds.Left, screenBounds.Right - Width);
            /** 限制纵坐标，避免更换显示器后窗口移出屏幕。 */
            int maxY = Math.Max(screenBounds.Top, screenBounds.Bottom - Height);
            /** 恢复可见位置，同时保留任务栏区域内的已保存位置。 */
            Location = new Point(Math.Max(screenBounds.Left, Math.Min(maxX, desired.X)),
                Math.Max(screenBounds.Top, Math.Min(maxY, desired.Y)));
        }

        private void SaveSettings()
        {
            if (_loadingSettings || String.IsNullOrEmpty(_settingsPath) || IsDisposed) return;
            try
            {
                /** 目标离线或窗口被系统迁走时也要保护原有设置。 */
                if (!_usingFallbackLocation && _hasSavedLocation &&
                    (!String.IsNullOrEmpty(_savedScreenInterfaceId) || !String.IsNullOrEmpty(_savedScreenDeviceName)))
                {
                    /** 查询原目标显示器当前是否可用。 */
                    Screen preferred = TaskbarWidget.FindPreferredScreen(_savedScreenInterfaceId, _savedScreenDeviceName);
                    /** 查询当前窗口实际所在的显示器。 */
                    Screen current = Screen.FromRectangle(new Rectangle(Location, Size));
                    /** 系统移动窗口或目标离线均不能改写原目标。 */
                    if (preferred == null || !String.Equals(preferred.DeviceName, current.DeviceName,
                        StringComparison.OrdinalIgnoreCase)) _usingFallbackLocation = true;
                }
                /** 仅用户选择的位置可以更新长期保存的目标。 */
                if (!_usingFallbackLocation)
                {
                    /** 保存当前屏幕坐标。 */
                    _savedLocation = Location;
                    /** 获取窗口所在的显示器。 */
                    Screen screen = Screen.FromRectangle(new Rectangle(Location, Size));
                    /** 使用接口标识区分可能重新编号的显示器。 */
                    _savedScreenInterfaceId = TaskbarWidget.GetScreenInterfaceIdentifier(screen);
                    /** 保存旧系统兼容的设备名称。 */
                    _savedScreenDeviceName = screen.DeviceName;
                    /** 保存相对于显示器左上角的位置。 */
                    _savedScreenOffset = new Point(Location.X - screen.Bounds.Left, Location.Y - screen.Bounds.Top);
                    /** 标记相对位置可供后续恢复。 */
                    _hasSavedScreenOffset = true;
                    /** 保存后该窗口已有明确位置。 */
                    _hasSavedLocation = true;
                }
                string directory = Path.GetDirectoryName(_settingsPath);
                if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                XmlDocument document = new XmlDocument();
                XmlElement root = document.CreateElement("taskbarReadout");
                root.SetAttribute("vertical", _vertical.ToString());
                /** 保存紧凑模式，以便下次启动恢复用户选择。 */
                root.SetAttribute("compact", _compact.ToString());
                root.SetAttribute("opacity", OpacityPercent.ToString());
                root.SetAttribute("x", _savedLocation.X.ToString());
                root.SetAttribute("y", _savedLocation.Y.ToString());
                /** 保存用于识别目标显示器的接口标识。 */
                root.SetAttribute("screenInterfaceId", _savedScreenInterfaceId);
                /** 同时保存兼容旧系统的设备名称。 */
                root.SetAttribute("screenDeviceName", _savedScreenDeviceName);
                /** 只有原设置包含相对坐标时才写入。 */
                if (_hasSavedScreenOffset)
                {
                    /** 保存相对目标显示器的横坐标。 */
                    root.SetAttribute("screenOffsetX", _savedScreenOffset.X.ToString());
                    /** 保存相对目标显示器的纵坐标。 */
                    root.SetAttribute("screenOffsetY", _savedScreenOffset.Y.ToString());
                }
                document.AppendChild(root);
                document.Save(_settingsPath);
            }
            catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            /** 紧凑布局绘制与示例相似的图标和单行电流。 */
            if (_compact)
            {
                /** 将图标和有效读数绘制到双缓冲窗口。 */
                PaintCompactReadout(e.Graphics);
                /** 完成基础绘制事件并跳过原有大布局。 */
                base.OnPaint(e);
                /** 当前绘制已完成。 */
                return;
            }
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Ui.RoundRect(bounds, 10))
            using (SolidBrush background = new SolidBrush(Theme.Surface))
            using (Pen border = new Pen(Theme.Border))
            using (SolidBrush muted = new SolidBrush(Theme.Muted))
            using (SolidBrush currentBrush = new SolidBrush(Theme.Lime))
            using (SolidBrush chargeBrush = new SolidBrush(Theme.Cyan))
            using (Font heading = new Font("Segoe UI", 7.5F, FontStyle.Bold))
            using (Font caption = new Font("Segoe UI", 7F, FontStyle.Regular))
            using (Font value = new Font("Consolas", 12F, FontStyle.Bold))
            {
                graphics.FillPath(background, path);
                graphics.DrawPath(border, path);
                if (_vertical)
                {
                    graphics.DrawString("I", heading, muted, 14, 7);
                    graphics.DrawString("Ah", heading, muted, 67, 7);
                    DrawVerticalText(graphics, "电流", caption, muted, 12, 36, 14);
                    DrawVerticalText(graphics, _currentText, value, currentBrush, 34, 36, 15);
                    DrawVerticalText(graphics, "电量", caption, muted, 65, 36, 14);
                    DrawVerticalText(graphics, _chargeText, value, chargeBrush, 87, 36, 15);
                }
                else
                {
                    graphics.DrawString("UT70", heading, muted, 10, 7);
                    graphics.DrawString("电流", caption, muted, 10, 37);
                    graphics.DrawString(_currentText, value, currentBrush, 44, 33);
                    graphics.DrawString("电量", caption, muted, 151, 37);
                    graphics.DrawString(_chargeText, value, chargeBrush, 185, 33);
                }
            }
            base.OnPaint(e);
        }

        /// <summary>绘制充电图标和当前电流或连接状态。</summary>
        /// <param name="graphics">悬浮窗绘图上下文。</param>
        private void PaintCompactReadout(Graphics graphics)
        {
            /** 清理上一帧文字，避免读数变化时留下残影。 */
            graphics.Clear(BackColor);
            /** 图标边缘使用平滑绘制。 */
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            /** 设置接近系统状态图标的深色。 */
            Color ink = Color.FromArgb(24, 24, 25);
            /** 电池轮廓位于文字上方中央。 */
            Rectangle battery = new Rectangle((ClientSize.Width - 25) / 2, 9, 25, 31);
            /** 创建圆角电池轮廓。 */
            using (GraphicsPath outline = Ui.RoundRect(battery, 4))
            /** 使用统一深色绘制轮廓。 */
            using (Pen pen = new Pen(ink, 2F))
            /** 使用统一深色填充电极和闪电。 */
            using (SolidBrush brush = new SolidBrush(ink))
            {
                /** 绘制电池外框。 */
                graphics.DrawPath(pen, outline);
                /** 绘制电池顶部电极。 */
                graphics.FillRectangle(brush, battery.X + 8, battery.Y - 4, 9, 4);
                /** 用闪电表示正在观察充电电流。 */
                Point[] bolt = new Point[]
                {
                    new Point(battery.X + 14, battery.Y + 5),
                    new Point(battery.X + 8, battery.Y + 17),
                    new Point(battery.X + 12, battery.Y + 17),
                    new Point(battery.X + 10, battery.Y + 26),
                    new Point(battery.X + 18, battery.Y + 13),
                    new Point(battery.X + 14, battery.Y + 13)
                };
                /** 填充闪电图案。 */
                graphics.FillPolygon(brush, bolt);
                /** 为较长的数值和单位选择适合窗口的字体。 */
                float fontSize = 12F;
                /** 在有限宽度内缩小文字，保留完整单位。 */
                while (fontSize > 7F)
                {
                    /** 用当前字号测量显示内容。 */
                    using (Font measured = new Font("Segoe UI", fontSize, FontStyle.Regular))
                    {
                        /** 文字能够放下时停止缩小。 */
                        if (graphics.MeasureString(DisplayText, measured).Width <= ClientSize.Width - 8) break;
                    }
                    /** 每次缩小半磅以兼顾可读性。 */
                    fontSize -= 0.5F;
                }
                /** 创建最终的电流文字字体。 */
                using (Font font = new Font("Segoe UI", fontSize, FontStyle.Regular))
                /** 将电流水平和垂直居中显示。 */
                using (StringFormat format = new StringFormat())
                {
                    /** 水平方向居中。 */
                    format.Alignment = StringAlignment.Center;
                    /** 垂直方向居中。 */
                    format.LineAlignment = StringAlignment.Center;
                    /** 单行显示，避免数字与单位断行。 */
                    format.FormatFlags = StringFormatFlags.NoWrap;
                    /** 在电池图标下方绘制数值或状态。 */
                    graphics.DrawString(DisplayText, font, brush,
                        new RectangleF(2, 45, ClientSize.Width - 4, ClientSize.Height - 47), format);
                }
            }
        }

        private static void DrawVerticalText(Graphics graphics, string text, Font font, Brush brush,
            float x, float y, float lineHeight)
        {
            if (text == null) return;
            for (int i = 0; i < text.Length; i++)
            {
                if (Char.IsWhiteSpace(text[i])) continue;
                graphics.DrawString(text[i].ToString(), font, brush, x, y);
                y += lineHeight;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SaveSettings();
                if (_opacityMenu != null) _opacityMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal class DashboardCard : Panel
    {
        public DashboardCard()
        {
            BackColor = Theme.Surface;
            Padding = new Padding(18);
            Margin = Padding.Empty;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            using (SolidBrush background = new SolidBrush(Parent == null ? Theme.Back : Parent.BackColor))
                e.Graphics.FillRectangle(background, ClientRectangle);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Ui.RoundRect(bounds, 12))
            using (SolidBrush brush = new SolidBrush(Theme.Surface))
            using (Pen pen = new Pen(Theme.Border, 1))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal class ActionButton : Button
    {
        private bool _accent;
        public bool Accent { get { return _accent; } set { if (_accent != value) { _accent = value; Invalidate(); } } }
        private bool _hot;

        public ActionButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Theme.SurfaceRaised;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            /** 圆角外侧需要先绘制父容器背景，避免残留上一帧颜色。 */
            SetStyle(ControlStyles.Opaque, false);
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(Parent == null ? Theme.Surface : Parent.BackColor))
                e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Accent ? Theme.Cyan : Theme.SurfaceRaised;
            Color text = Accent ? Theme.Back : Theme.Text;
            if (_hot)
            {
                fill = Accent ? Color.FromArgb(112, 244, 228) : Color.FromArgb(29, 43, 49);
                if (!Accent) text = Color.White;
            }
            if (!Enabled)
            {
                fill = Color.FromArgb(24, 33, 38);
                text = Theme.Faint;
            }
            Ui.DrawRoundRect(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), 8, fill);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5), text, fill);
        }
    }

    internal class StatusDot : Control
    {
        private Color _dotColor;
        public Color DotColor { get { return _dotColor; } set { if (_dotColor != value) { _dotColor = value; Invalidate(); } } }

        public StatusDot()
        {
            DotColor = Theme.Faint;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(14, 14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(35, DotColor)))
            using (SolidBrush dot = new SolidBrush(DotColor))
            {
                e.Graphics.FillEllipse(halo, 0, 0, Width - 1, Height - 1);
                e.Graphics.FillEllipse(dot, 4, 4, Math.Max(2, Width - 9), Math.Max(2, Height - 9));
            }
        }
    }

    internal sealed class DarkSelector : ActionButton
    {
        private readonly ContextMenuStrip _menu;
        private int _selectedIndex = -1;
        public readonly List<object> Items = new List<object>();
        public event EventHandler SelectedIndexChanged;

        public DarkSelector()
        {
            Text = "选择 ▾";
            _menu = new ContextMenuStrip
            {
                BackColor = Theme.SurfaceRaised, ForeColor = Theme.Text,
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false
            };
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException("value");
                if (_selectedIndex == value) return;
                _selectedIndex = value;
                Text = (value < 0 ? "选择" : Items[value].ToString()) + " ▾";
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public void SetCustomText(string text)
        {
            if (_selectedIndex != -1) SelectedIndex = -1;
            Text = text + " ▾";
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _menu.Items.Clear();
            for (int i = 0; i < Items.Count; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(Items[i].ToString())
                {
                    Checked = i == _selectedIndex, ForeColor = Theme.Text,
                    BackColor = Theme.SurfaceRaised
                };
                item.Click += delegate { SelectedIndex = index; };
                _menu.Items.Add(item);
            }
            if (_menu.Items.Count > 0) _menu.Show(this, new Point(0, Height));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Items.Count > 0 && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                SelectedIndex = Math.Max(0, Math.Min(Items.Count - 1, _selectedIndex + (e.KeyCode == Keys.Down ? 1 : -1)));
                e.Handled = true; e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _menu != null) _menu.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.SurfaceRaised; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemSelected { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Cyan; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Border; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Border; } }
    }

    internal class Sparkline : Control
    {
        private readonly System.Collections.Generic.List<float> _values = new System.Collections.Generic.List<float>();
        public Color LineColor { get; set; }

        public Sparkline()
        {
            LineColor = Theme.Cyan;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            BackColor = Theme.Surface;
        }

        public void Add(float value)
        {
            _values.Add(value);
            if (_values.Count > 42) _values.RemoveAt(0);
            Invalidate();
        }

        public void Clear()
        {
            _values.Clear();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(brush, ClientRectangle);
            base.OnPaint(e);
            if (_values.Count < 2 || Width < 4 || Height < 4) return;
            double min = _values[0], max = _values[0];
            foreach (float value in _values) { min = Math.Min(min, value); max = Math.Max(max, value); }
            if (Math.Abs(max - min) < 0.00001f) { min -= 0.5f; max += 0.5f; }
            using (Pen pen = new Pen(LineColor, 1.8f))
            {
                pen.LineJoin = LineJoin.Round;
                PointF[] points = new PointF[_values.Count];
                for (int i = 0; i < _values.Count; i++)
                {
                    float x = 2 + (Width - 4) * i / (float)(_values.Count - 1);
                    float y = (float)(Height - 3 - (_values[i] - min) / (max - min) * (Height - 7));
                    points[i] = new PointF(x, y);
                }
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(pen, points);
            }
        }
    }
}
