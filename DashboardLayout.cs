using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using ATK_UT70DLL;

namespace UT70Dashboard
{
    internal sealed partial class DashboardForm
    {
        private void BuildDashboard()
        {
            SuspendLayout();
            /** 将操作栏、主读数和工作区分成三个清晰层次。 */
            TableLayoutPanel page = Grid(1, 3);
            /** 保留窗口边缘与内容之间的呼吸空间。 */
            page.Padding = new Padding(20, 14, 20, 16);
            /** 为顶部操作栏保留固定高度。 */
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
            /** 为三项主读数保留固定高度。 */
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
            /** 将剩余空间交给曲线和设备信息。 */
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(BuildHeader(), 0, 0);

            /** 三项主读数共用一整条表面，减少重复边框。 */
            TableLayoutPanel metrics = Grid(3, 1);
            /** 主读数条与下方工作区之间留出间距。 */
            metrics.Margin = new Padding(0, 0, 0, 12);
            /** 主读数使用统一的面板底色。 */
            metrics.BackColor = Theme.Surface;
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
            _voltageTile = new MetricTile("BUS VOLTAGE", "电压", "V", Theme.Cyan);
            _currentTile = new MetricTile("OUTPUT CURRENT", "电流", "A", Theme.Lime);
            _powerTile = new MetricTile("ACTIVE POWER", "功率", "W", Theme.Amber);
            /** 最后一项不需要右侧分隔线。 */
            _powerTile.ShowDivider = false;
            metrics.Controls.Add(_voltageTile, 0, 0);
            metrics.Controls.Add(_currentTile, 1, 0);
            metrics.Controls.Add(_powerTile, 2, 0);
            page.Controls.Add(metrics, 0, 1);

            /** 左侧用于观察曲线和协议，右侧用于累计值和设备状态。 */
            TableLayoutPanel workspace = Grid(2, 1);
            /** 曲线区域随窗口尺寸增长。 */
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            /** 侧栏保持适合读数和操作的宽度。 */
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
            /** 左侧上下排列曲线和快充协议。 */
            TableLayoutPanel left = Grid(1, 2);
            /** 在两个工作区之间留出间距。 */
            left.Margin = new Padding(0, 0, 12, 0);
            /** 曲线使用剩余的主要观察空间。 */
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            /** 协议区保留两行协议标签及结果。 */
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 196));
            /** 构建曲线并与协议区分开。 */
            Control chart = BuildChartCard();
            /** 在曲线下方保留间距。 */
            chart.Margin = new Padding(0, 0, 0, 12);
            /** 将曲线加入左侧工作区。 */
            left.Controls.Add(chart, 0, 0);
            /** 将协议检测加入左侧工作区。 */
            left.Controls.Add(BuildProtocolCard(), 0, 1);
            /** 右侧上下排列累计读数和设备活动。 */
            TableLayoutPanel right = Grid(1, 2);
            /** 累计区域保留固定高度，避免窗口缩小时挤压读数。 */
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 290));
            /** 设备信息与活动使用剩余高度。 */
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            /** 构建累计读数及操作区。 */
            Control energy = BuildEnergyCard();
            /** 在累计区与设备区之间保留间距。 */
            energy.Margin = new Padding(0, 0, 0, 12);
            /** 将累计区放在侧栏顶部。 */
            right.Controls.Add(energy, 0, 0);
            /** 将设备信息放在侧栏底部。 */
            right.Controls.Add(BuildDeviceLogCard(), 0, 1);
            /** 将两栏加入工作区。 */
            workspace.Controls.Add(left, 0, 0);
            /** 将侧栏加入工作区。 */
            workspace.Controls.Add(right, 1, 0);
            /** 将工作区加入主窗口。 */
            page.Controls.Add(workspace, 0, 2);
            Controls.Add(page);
            ResumeLayout(true);
        }

        private Control BuildHeader()
        {
            TableLayoutPanel header = Grid(2, 1);
            header.Margin = new Padding(0, 0, 0, 8);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Panel identity = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            Label logo = FillLabel("UT", 13F, Theme.Back, FontStyle.Bold);
            logo.BackColor = Theme.Cyan;
            logo.Dock = DockStyle.None;
            logo.Bounds = new Rectangle(0, 5, 38, 38);
            logo.TextAlign = ContentAlignment.MiddleCenter;
            Label brand = Ui.Label("UT70 电源监测", 15F, Theme.Text, FontStyle.Bold);
            brand.Location = new Point(51, 9);
            identity.Controls.Add(logo); identity.Controls.Add(brand);
            header.Controls.Add(identity, 0, 0);

            TableLayoutPanel actions = Grid(5, 1);
            actions.Padding = new Padding(4, 5, 0, 5);
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
            /** 为开机自启动状态和操作保留完整宽度。 */
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            _clockLabel = FillLabel(DateTime.Now.ToString("MM.dd  HH:mm:ss"), 9F, Theme.Muted, FontStyle.Regular);
            _clockLabel.TextAlign = ContentAlignment.MiddleRight;
            _clockLabel.Padding = new Padding(0, 0, 18, 0);
            actions.Controls.Add(_clockLabel, 0, 0);
            FlowLayoutPanel status = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty,
                Padding = new Padding(8, 9, 0, 0), BackColor = Theme.Back
            };
            _headerDot = new StatusDot { Size = new Size(14, 14), Margin = new Padding(0, 0, 6, 0) };
            _headerStateLabel = Ui.Label("设备未连接", 9F, Theme.Muted, FontStyle.Regular);
            _headerStateLabel.Margin = new Padding(0, 0, 0, 0);
            status.Controls.Add(_headerDot); status.Controls.Add(_headerStateLabel);
            actions.Controls.Add(status, 1, 0);
            /** 使用与现有按钮一致的外观显示开机自启动开关。 */
            _startupButton = new ActionButton
            {
                Text = "开机自启：关", AccessibleName = "开机自启动",
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0)
            };
            /** 单击时切换当前用户的登录启动项。 */
            _startupButton.Click += OnStartupClick;
            /** 将开关放在连接操作旁边。 */
            actions.Controls.Add(_startupButton, 2, 0);
            _fullscreenButton = new ActionButton { Text = "全屏 F11", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) };
            _fullscreenButton.Click += delegate { ToggleFullscreen(); };
            _connectButton = new ActionButton { Text = "连接设备", Accent = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            _connectButton.Click += OnConnectClick;
            actions.Controls.Add(_fullscreenButton, 3, 0);
            actions.Controls.Add(_connectButton, 4, 0);
            header.Controls.Add(actions, 1, 0);
            return header;
        }

        private Control BuildChartCard()
        {
            DashboardCard card = Card();
            TableLayoutPanel content = Grid(1, 3);
            content.BackColor = Theme.Surface;
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            TableLayoutPanel heading = Grid(2, 1);
            heading.BackColor = Theme.Surface;
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            /** 为测量指标、均值开关和时间选择器预留空间。 */
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 336));
            heading.Controls.Add(Heading("实时曲线"), 0, 0);
            FlowLayoutPanel selectors = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = false,
                BackColor = Theme.Surface, Padding = new Padding(0, 3, 0, 0), Margin = Padding.Empty
            };
            _voltageSelector = SmallButton("V", true);
            _currentSelector = SmallButton("I", false);
            _powerSelector = SmallButton("P", false);
            _voltageSelector.Click += delegate { SelectChart(ChartMetric.Voltage); };
            _currentSelector.Click += delegate { SelectChart(ChartMetric.Current); };
            _powerSelector.Click += delegate { SelectChart(ChartMetric.Power); };
            selectors.Controls.Add(_voltageSelector); selectors.Controls.Add(_currentSelector); selectors.Controls.Add(_powerSelector);
            /** 默认叠加最近一秒的移动平均曲线。 */
            _averageSelector = SmallButton("均值 1 秒", true);
            /** 为完整按钮文字预留足够宽度。 */
            _averageSelector.Width = 86;
            /** 鼠标提示说明紫色虚线与平均窗口。 */
            _tooltips.SetToolTip(_averageSelector, "紫色虚线：最近 1 秒原始样本的移动平均值；点击显示或隐藏");
            /** 使用按钮状态同步控制图表和下一次快照计算。 */
            _averageSelector.Click += delegate
            {
                /** 切换平均曲线显示状态。 */
                _chart.ShowAverage = !_chart.ShowAverage;
                /** 用按钮高亮表示曲线已启用。 */
                _averageSelector.Accent = _chart.ShowAverage;
                /** 下次刷新重新生成所需的平均数据。 */
                _renderedVersion = -1;
            };
            /** 将平均值开关放在指标和时间选择器之间。 */
            selectors.Controls.Add(_averageSelector);
            _windowCombo = DarkCombo();
            _windowCombo.Width = 76;
            _windowCombo.Margin = new Padding(7, 2, 0, 0);
            _windowCombo.Items.AddRange(new object[] { "10 秒", "30 秒", "60 秒" });
            _windowCombo.SelectedIndex = 1;
            _windowCombo.SelectedIndexChanged += delegate
            {
                if (_windowCombo.SelectedIndex < 0) return;
                _windowTicks = new long[] { 10, 30, 60 }[_windowCombo.SelectedIndex] * TimeSpan.TicksPerSecond;
                /** 实时状态下保存用户选择的时间跨度。 */
                if (!_reviewEndUtc.HasValue) _liveWindowTicks = _windowTicks;
                /** 切换时间跨度时移除旧选区。 */
                ClearChartSelection();
                _renderedVersion = -1;
            };
            selectors.Controls.Add(_windowCombo);
            heading.Controls.Add(selectors, 1, 0);
            _chart = new TelemetryChart { Dock = DockStyle.Fill, Margin = Padding.Empty };
            _chart.WindowScrollRequested += OnChartWindowScroll;
            /** 拖选开始后先禁用上一次选区的放大操作。 */
            _chart.SelectionStarted += delegate { _zoomSelectionButton.Enabled = false; };
            _chart.RangeSelected += OnChartRangeSelected;
            _chart.Resize += delegate { _renderedVersion = -1; };

            TableLayoutPanel footer = Grid(3, 1);
            footer.BackColor = Theme.Surface;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
            /** 导航按钮和选区放大按钮占用固定宽度。 */
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 235));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            FlowLayoutPanel live = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Theme.Surface, Margin = Padding.Empty, Padding = new Padding(2, 8, 0, 0) };
            _chartDot = new StatusDot { Size = new Size(12, 12), DotColor = Theme.Faint, Margin = new Padding(0, 0, 6, 0) };
            _chartStateLabel = Ui.Label("离线 · 等待连接", 9F, Theme.Muted, FontStyle.Regular);
            live.Controls.Add(_chartDot); live.Controls.Add(_chartStateLabel);
            /** 将历史导航按钮集中放在曲线下方。 */
            FlowLayoutPanel navigation = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = false, BackColor = Theme.Surface,
                Margin = Padding.Empty, Padding = new Padding(0, 2, 0, 0)
            };
            /** 向较早时间平移半个窗口。 */
            _panPreviousButton = SmallButton("◀", false);
            /** 缩小方向按钮以保留曲线摘要空间。 */
            _panPreviousButton.Width = 29;
            /** 为辅助技术提供明确的方向说明。 */
            _panPreviousButton.AccessibleName = "查看更早数据";
            /** 说明方向按钮的作用。 */
            _tooltips.SetToolTip(_panPreviousButton, "向前查看更早的数据");
            /** 点击后进入历史回看。 */
            _panPreviousButton.Click += delegate { PanChartWindow(-1); };
            /** 向较晚时间平移半个窗口。 */
            _panNextButton = SmallButton("▶", false);
            /** 保持两个方向按钮宽度一致。 */
            _panNextButton.Width = 29;
            /** 为辅助技术提供明确的方向说明。 */
            _panNextButton.AccessibleName = "查看较新数据";
            /** 说明向后浏览的作用。 */
            _tooltips.SetToolTip(_panNextButton, "向后查看较新的数据");
            /** 点击后向当前时刻移动。 */
            _panNextButton.Click += delegate { PanChartWindow(1); };
            /** 通过明确的按钮将选区放大至整个图表。 */
            _zoomSelectionButton = SmallButton("放大选区", false);
            /** 保证按钮文字完整显示。 */
            _zoomSelectionButton.Width = 76;
            /** 尚未拖选时不能放大。 */
            _zoomSelectionButton.Enabled = false;
            /** 说明选区操作的使用方法。 */
            _tooltips.SetToolTip(_zoomSelectionButton, "先在曲线上按住左键拖选，再点击放大");
            /** 点击后固定并放大当前选区。 */
            _zoomSelectionButton.Click += delegate { ZoomSelectedChartRange(); };
            /** 提供清晰的返回实时入口。 */
            _returnLiveButton = SmallButton("返回实时", false);
            /** 保证按钮文字完整显示。 */
            _returnLiveButton.Width = 76;
            /** 实时状态下无需再次返回。 */
            _returnLiveButton.Enabled = false;
            /** 说明返回后恢复此前的实时窗口。 */
            _tooltips.SetToolTip(_returnLiveButton, "恢复实时曲线和回看前的时间范围");
            /** 点击后重新跟随实时数据。 */
            _returnLiveButton.Click += delegate { ReturnChartToLive(); };
            /** 按时间方向排列导航与操作按钮。 */
            navigation.Controls.Add(_panPreviousButton);
            /** 向后按钮紧随向前按钮。 */
            navigation.Controls.Add(_panNextButton);
            /** 放大和返回按钮位于方向按钮之后。 */
            navigation.Controls.Add(_zoomSelectionButton);
            /** 返回实时按钮位于操作组末尾。 */
            navigation.Controls.Add(_returnLiveButton);
            /** 初始没有测量数据，不允许平移。 */
            _panPreviousButton.Enabled = _panNextButton.Enabled = false;
            _chartSummary = FillLabel("时间基准：电脑接收时间", 8.5F, Theme.Muted, FontStyle.Regular);
            _chartSummary.TextAlign = ContentAlignment.MiddleRight;
            footer.Controls.Add(live, 0, 0); footer.Controls.Add(navigation, 1, 0); footer.Controls.Add(_chartSummary, 2, 0);
            content.Controls.Add(heading, 0, 0); content.Controls.Add(_chart, 0, 1); content.Controls.Add(footer, 0, 2);
            card.Controls.Add(content);
            return card;
        }

        private Control BuildEnergyCard()
        {
            DashboardCard card = Card();
            /** 使用紧凑的内边距，为两项累计值留出稳定空间。 */
            card.Padding = new Padding(17, 10, 17, 10);
            TableLayoutPanel content = Grid(1, 5);
            content.BackColor = Theme.Surface;
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            /** 两项累计值共同占用一个独立的缓冲绘图区。 */
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            content.Controls.Add(Heading("测量累计"), 0, 0);
            /** 一次性绘制能量、电量及对应单位。 */
            _cumulativeReadout = new CumulativeReadout();
            /** 避免分别更新子标签引起父容器重新布局。 */
            content.Controls.Add(_cumulativeReadout, 0, 1);

            TableLayoutPanel measurements = Grid(3, 1);
            measurements.BackColor = Theme.Surface;
            for (int i = 0; i < 3; i++) measurements.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3));
            measurements.Controls.Add(Readout("阻值 / Ω", Theme.Muted, 11, out _resistanceValueLabel, out _resistanceCaptionLabel), 0, 0);
            measurements.Controls.Add(Readout("D+ / V", Theme.Muted, 11, out _dpValueLabel, out _dpCaptionLabel), 1, 0);
            measurements.Controls.Add(Readout("D− / V", Theme.Muted, 11, out _dmValueLabel, out _dmCaptionLabel), 2, 0);
            content.Controls.Add(measurements, 0, 2);

            TableLayoutPanel frequency = Grid(2, 1);
            frequency.BackColor = Theme.Surface;
            frequency.Padding = new Padding(0, 2, 0, 2);
            frequency.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            frequency.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            frequency.Controls.Add(FillLabel("设备采样率", 8.5F, Theme.Muted, FontStyle.Regular), 0, 0);
            _frequencyCombo = DarkCombo();
            _frequencyCombo.Dock = DockStyle.Fill;
            _frequencyCombo.Items.AddRange(new object[] { "4 SPS", "10 SPS", "50 SPS", "200 SPS", "500 SPS", "1000 SPS" });
            _frequencyCombo.SelectedIndexChanged += OnFrequencySelection;
            frequency.Controls.Add(_frequencyCombo, 1, 0);
            content.Controls.Add(frequency, 0, 3);

            TableLayoutPanel actions = Grid(2, 1);
            actions.BackColor = Theme.Surface;
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _monitorButton = new ActionButton { Text = "设备监控页", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 7, 0) };
            _monitorButton.Click += delegate { SetDeviceUi(DevUI.MONITOR); };
            _resetButton = new ActionButton { Text = "重置累计", Dock = DockStyle.Fill, Margin = Padding.Empty };
            _resetButton.Click += OnResetCounters;
            actions.Controls.Add(_monitorButton, 0, 0); actions.Controls.Add(_resetButton, 1, 0);
            content.Controls.Add(actions, 0, 4);
            card.Controls.Add(content);
            return card;
        }

        private Control BuildProtocolCard()
        {
            DashboardCard card = Card();
            /** 在紧凑窗口中为协议提示保留完整行高。 */
            card.Padding = new Padding(17, 11, 17, 10);
            TableLayoutPanel content = Grid(1, 5);
            content.BackColor = Theme.Surface;
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            TableLayoutPanel heading = Grid(2, 1);
            heading.BackColor = Theme.Surface;
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            heading.Controls.Add(Heading("快充协议检测"), 0, 0);
            _protocolScanButton = new ActionButton { Text = "自动检测", Accent = true, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 7) };
            _protocolScanButton.Click += OnProtocolScan;
            heading.Controls.Add(_protocolScanButton, 1, 0);
            content.Controls.Add(heading, 0, 0);
            FlowLayoutPanel chips = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, BackColor = Theme.Surface, Margin = Padding.Empty };
            string[] names = { "BC1.2", "QC2", "QC3", "FCP", "SCP", "AFC", "PE1", "PE2", "VOOC", "PD", "DASH", "E-Marker", "VFCP", "Apple 2.4A" };
            foreach (string name in names)
            {
                ProtocolChip chip = new ProtocolChip(name) { Margin = new Padding(0, 0, 6, 6) };
                _protocolChips.Add(name, chip); chips.Controls.Add(chip);
            }
            content.Controls.Add(chips, 0, 1);
            _protocolHeadline = FillLabel("等待协议检测", 9F, Theme.Text, FontStyle.Bold);
            _protocolValues = FillLabel("电压能力  —", 9F, Theme.Cyan, FontStyle.Regular);
            _protocolDescription = FillLabel("点击自动检测，查看设备返回的协议能力。", 9F, Theme.Muted, FontStyle.Regular);
            _protocolDescription.TextAlign = ContentAlignment.TopLeft;
            content.Controls.Add(_protocolHeadline, 0, 2);
            content.Controls.Add(_protocolValues, 0, 3);
            content.Controls.Add(_protocolDescription, 0, 4);
            card.Controls.Add(content);
            return card;
        }

        private Control BuildDeviceLogCard()
        {
            DashboardCard card = Card();
            TableLayoutPanel content = Grid(1, 4);
            content.BackColor = Theme.Surface;
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            TableLayoutPanel heading = Grid(2, 1);
            heading.BackColor = Theme.Surface;
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            heading.Controls.Add(Heading("设备与活动"), 0, 0);
            _refreshInfoButton = new ActionButton { Text = "刷新信息", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 7) };
            _refreshInfoButton.Click += delegate { RefreshDeviceInformation(); };
            heading.Controls.Add(_refreshInfoButton, 1, 0);
            content.Controls.Add(heading, 0, 0);
            TableLayoutPanel details = Grid(2, 2);
            details.BackColor = Theme.Surface;
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            _serialLabel = FillLabel("SN  —", 9F, Theme.Muted, FontStyle.Regular);
            _hardwareLabel = FillLabel("硬件  —", 9F, Theme.Muted, FontStyle.Regular);
            _deviceModeLabel = FillLabel("设备界面  —", 9F, Theme.Muted, FontStyle.Regular);
            _pinLabel = FillLabel("通讯  —", 9F, Theme.Muted, FontStyle.Regular);
            details.Controls.Add(_serialLabel, 0, 0); details.Controls.Add(_hardwareLabel, 1, 0);
            details.Controls.Add(_deviceModeLabel, 0, 1); details.Controls.Add(_pinLabel, 1, 1);
            content.Controls.Add(details, 0, 1);
            _sessionLabel = FillLabel("最近活动", 9F, Theme.Muted, FontStyle.Regular);
            content.Controls.Add(_sessionLabel, 0, 2);
            _logList = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoScroll = true, BackColor = Theme.Surface, Margin = Padding.Empty
            };
            _logList.SizeChanged += delegate { ResizeLogRows(); };
            content.Controls.Add(_logList, 0, 3);
            card.Controls.Add(content);
            return card;
        }

        private static TableLayoutPanel Grid(int columns, int rows)
        {
            TableLayoutPanel panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows, BackColor = Theme.Back, Margin = Padding.Empty, Padding = Padding.Empty };
            if (rows == 1) panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            if (columns == 1) panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return panel;
        }

        /// <summary>创建用于工作区内容的统一面板。</summary>
        /// <returns>填满布局单元格的面板。</returns>
        private static DashboardCard Card()
        {
            /** 间距由外层布局控制，避免不同面板重复留白。 */
            return new DashboardCard { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(17, 14, 17, 13) };
        }

        /// <summary>创建清晰的中文区域标题。</summary>
        /// <param name="title">需要显示的标题。</param>
        /// <returns>填充所在单元格的标题控件。</returns>
        private static Control Heading(string title)
        {
            /** 标题使用与内容相同的底色。 */
            Panel panel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = Padding.Empty };
            /** 区域标题采用统一的字号和字重。 */
            Label label = Ui.Label(title, 13F, Theme.Text, FontStyle.Bold);
            /** 使标题与右侧操作按钮垂直对齐。 */
            label.Location = new Point(0, 6);
            /** 将标题放入容器。 */
            panel.Controls.Add(label);
            /** 返回可直接加入布局的控件。 */
            return panel;
        }

        private static Control Readout(string caption, Color color, float size, out Label value, out Label captionLabel)
        {
            TableLayoutPanel panel = Grid(1, 2);
            panel.BackColor = Theme.Surface;
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            captionLabel = FillLabel(caption, 9F, color, FontStyle.Regular);
            captionLabel.BackColor = Theme.Surface;
            panel.Controls.Add(captionLabel, 0, 0);
            value = new ReadoutValueLabel { Text = "--.---", ForeColor = Theme.Text };
            value.Font = new Font("Consolas", size, FontStyle.Regular);
            panel.Controls.Add(value, 0, 1);
            return panel;
        }

        private static Label FillLabel(string text, float size, Color color, FontStyle style)
        {
            Label label = Ui.Label(text, size, color, style);
            label.AutoSize = false; label.AutoEllipsis = true;
            label.Dock = DockStyle.Fill; label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        private static DarkSelector DarkCombo()
        {
            return new DarkSelector { Font = new Font("Segoe UI", 8.5F), Margin = Padding.Empty };
        }

        private static ActionButton SmallButton(string title, bool active)
        {
            return new ActionButton { Text = title, Accent = active, Size = new Size(45, 29), Margin = new Padding(0, 0, 5, 0) };
        }

        private void SelectChart(ChartMetric metric)
        {
            _chart.Metric = metric;
            /** 指标改变后清除属于旧指标的选区统计。 */
            ClearChartSelection();
            _voltageSelector.Accent = metric == ChartMetric.Voltage;
            _currentSelector.Accent = metric == ChartMetric.Current;
            _powerSelector.Accent = metric == ChartMetric.Power;
            _renderedVersion = -1;
        }
    }

    internal sealed class MetricTile : DashboardCard
    {
        private string _value = "--.---", _subtitle = "等待设备数据";
        private long _nextPeakTimestamp;
        private bool _hasPeak;
        private readonly string _title, _baseUnit;
        private string _unit;
        private readonly Color _accent;
        private readonly Sparkline _spark;
        /// <summary>主读数右侧是否显示分隔线。</summary>
        public bool ShowDivider { get; set; }

        public MetricTile(string caption, string title, string unit, Color accent)
        {
            _title = title; _baseUnit = _unit = unit; _accent = accent;
            /** 保留读数的辅助说明。 */
            AccessibleName = title;
            /** 保留英文描述供辅助技术使用。 */
            AccessibleDescription = caption;
            /** 默认在读数之间显示分隔线。 */
            ShowDivider = true;
            Dock = DockStyle.Fill;
            _spark = new Sparkline { LineColor = accent, Size = new Size(92, 30) };
            Controls.Add(_spark);
            Resize += delegate
            {
                _spark.Visible = Width >= 355;
                _spark.Location = new Point(Width - 110, Height - 50);
            };
        }

        /// <summary>使用连续底色绘制主读数条，避免每项都出现独立卡片。</summary>
        /// <param name="e">当前绘图参数。</param>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            /** 填充与相邻读数一致的底色。 */
            using (SolidBrush background = new SolidBrush(Theme.Surface))
                e.Graphics.FillRectangle(background, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float scale = g.DpiX / 96F;
            using (SolidBrush accent = new SolidBrush(_accent))
            using (SolidBrush text = new SolidBrush(Theme.Text))
            using (SolidBrush muted = new SolidBrush(Theme.Muted))
            using (Font caption = new Font("Segoe UI", 8.5F, FontStyle.Regular))
            using (Font local = new Font("Segoe UI", 10F, FontStyle.Bold))
            using (Font value = new Font("Consolas", 29F))
            using (Font unit = new Font("Segoe UI", 11F, FontStyle.Bold))
            {
                /** 使用小色点标识对应的测量通道。 */
                g.FillEllipse(accent, 19 * scale, 14 * scale, 6 * scale, 6 * scale);
                /** 显示通道名称。 */
                g.DrawString(_title, local, text, 31 * scale, 8 * scale);
                /** 测量数值宽度以便紧随其后显示单位。 */
                SizeF number = g.MeasureString(_value, value);
                /** 显示当前测量值。 */
                g.DrawString(_value, value, text, 15 * scale, 29 * scale);
                /** 使用通道强调色显示单位。 */
                g.DrawString(_unit, unit, accent, 15 * scale + number.Width, 49 * scale);
                /** 在底部显示峰值或设备状态。 */
                g.DrawString(_subtitle, caption, muted, 19 * scale, Height - 23 * scale);
                /** 使用细线分隔相邻通道。 */
                if (ShowDivider)
                {
                    /** 将分隔线限制在读数条内部。 */
                    using (Pen divider = new Pen(Theme.Border))
                        g.DrawLine(divider, Width - 1, 16 * scale, Width - 1, Height - 16 * scale);
                }
            }
        }

        public void SetValue(double value, double peak)
        {
            long timestamp = Stopwatch.GetTimestamp();
            MeasurementText display = DisplayUnits.Format(value, _baseUnit);
            string subtitle = _subtitle;
            if (!_hasPeak || timestamp >= _nextPeakTimestamp)
            {
                subtitle = "峰值 " + DisplayUnits.Format(peak, _baseUnit).Text;
                _hasPeak = true;
                _nextPeakTimestamp = timestamp + Stopwatch.Frequency;
            }
            if (_value == display.Number && _unit == display.Unit && _subtitle == subtitle) return;
            _value = display.Number; _unit = display.Unit;
            _subtitle = subtitle;
            Invalidate();
        }
        public void AddSpark(float value) { _spark.Add(value); }
        public void SetSubtitle(string subtitle) { if (_subtitle == subtitle) return; _subtitle = subtitle; Invalidate(); }
        public void Clear()
        {
            _value = "--.---"; _unit = _baseUnit; _subtitle = "等待设备数据";
            _nextPeakTimestamp = 0;
            _hasPeak = false;
            _spark.Clear(); Invalidate();
        }
    }

    internal sealed class ProtocolChip : Control
    {
        private bool _active, _failed;
        public bool Active { get { return _active; } set { _active = value; Invalidate(); } }
        public bool Failed { get { return _failed; } set { _failed = value; Invalidate(); } }

        public ProtocolChip(string text)
        {
            Text = text; AccessibleName = text;
            Size = new Size(text.Length > 8 ? 87 : 61, 25);
            BackColor = Theme.Surface;
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color color = Failed ? Theme.Amber : Active ? Theme.Cyan : Theme.Muted;
            using (GraphicsPath path = Ui.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 6))
            using (SolidBrush brush = new SolidBrush(Active || Failed ? Color.FromArgb(24, 42, 45) : Theme.SurfaceRaised))
            using (Pen pen = new Pen(Active || Failed ? color : Theme.Border))
            {
                e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(pen, path);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
