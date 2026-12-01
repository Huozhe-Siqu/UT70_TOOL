using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using ATK_UT70DLL;

namespace UT70Dashboard
{
    internal sealed partial class DashboardForm : Form
    {
        private readonly ATKUT70 _device;
        private readonly object _apiLock = new object();
        private readonly System.Windows.Forms.Timer _clockTimer;
        private readonly ToolTip _tooltips = new ToolTip();
        private readonly NotifyIcon _taskbarNotifyIcon;
        private readonly TaskbarReadoutForm _taskbarReadout;
        /// <summary>当前用户的开机自启动设置。</summary>
        private readonly StartupRegistration _startupRegistration;
        /// <summary>直接嵌入系统任务栏的电流读数。</summary>
        private TaskbarWidget _taskbarWidget;
        /// <summary>窗口显示后允许创建和恢复任务栏读数。</summary>
        private bool _taskbarWidgetRequested;
        /// <summary>原有悬浮窗是否因任务栏不可用而自动显示。</summary>
        private bool _fallbackReadout;
        /// <summary>下一次尝试恢复任务栏读数的时间。</summary>
        private long _nextTaskbarAttempt;
        /// <summary>任务栏读数首次所在显示器的接口标识。</summary>
        private string _taskbarScreenInterfaceId = String.Empty;
        /// <summary>接口标识缺失时使用的任务栏显示设备名称。</summary>
        private string _taskbarScreenDeviceName = String.Empty;
        private TelemetryBuffer _buffer = new TelemetryBuffer();
        private TelemetrySnapshot _snapshot;
        private volatile bool _acceptData;
        private bool _connected, _connectionBusy, _commandBusy, _exitReady;
        private volatile bool _closing;
        private bool _loadingFrequency, _fullScreen;
        private int _confirmedFrequencyIndex = -1;
        private long _windowTicks = 30L * TimeSpan.TicksPerSecond;
        /// <summary>进入历史回看前的实时曲线时间跨度。</summary>
        private long _liveWindowTicks = 30L * TimeSpan.TicksPerSecond;
        /// <summary>历史回看时固定的窗口结束时间；为空时跟随实时数据。</summary>
        private DateTime? _reviewEndUtc;
        private long _renderedVersion = -1, _clockSecond, _ratePreviousTotal, _rateStarted;
        private long _readoutVersion = -1, _nextReadoutAt;
        private long _nextCounterReadoutAt;
        private double _receiveRate;
        private Rectangle _savedBounds;
        private FormWindowState _savedWindowState;
        private System.Windows.Forms.Timer _shutdownTimer;

        private Label _clockLabel, _headerStateLabel, _chartStateLabel, _chartSummary, _sessionLabel;
        /// <summary>在同一绘制缓冲中显示能量和电量。</summary>
        private CumulativeReadout _cumulativeReadout;
        private Label _resistanceValueLabel, _dpValueLabel, _dmValueLabel;
        private Label _resistanceCaptionLabel, _dpCaptionLabel, _dmCaptionLabel;
        private Label _hardwareLabel, _serialLabel, _deviceModeLabel, _pinLabel;
        private Label _protocolHeadline, _protocolValues, _protocolDescription;
        private StatusDot _headerDot, _chartDot;
        private ActionButton _connectButton, _fullscreenButton, _monitorButton, _resetButton, _protocolScanButton;
        /// <summary>显示和切换开机自启动状态。</summary>
        private ActionButton _startupButton;
        private ActionButton _refreshInfoButton;
        private ActionButton _voltageSelector, _currentSelector, _powerSelector;
        /// <summary>控制实时曲线中的移动平均线。</summary>
        private ActionButton _averageSelector;
        /// <summary>将当前选区放大至整个曲线。</summary>
        private ActionButton _zoomSelectionButton;
        /// <summary>将曲线向较早的时间平移。</summary>
        private ActionButton _panPreviousButton;
        /// <summary>将曲线向较晚的时间平移。</summary>
        private ActionButton _panNextButton;
        /// <summary>结束历史回看并恢复实时曲线。</summary>
        private ActionButton _returnLiveButton;
        private MetricTile _voltageTile, _currentTile, _powerTile;
        private TelemetryChart _chart;
        private DarkSelector _frequencyCombo, _windowCombo;
        private FlowLayoutPanel _logList;
        private readonly Dictionary<string, ProtocolChip> _protocolChips = new Dictionary<string, ProtocolChip>();

        /// <summary>使用用户设置初始化监控窗口。</summary>
        public DashboardForm() : this(null, null) { }

        /// <summary>使用指定的悬浮窗设置初始化监控窗口。</summary>
        /// <param name="taskbarSettingsPath">设置文件路径；空字符串表示不持久化。</param>
        internal DashboardForm(string taskbarSettingsPath) : this(taskbarSettingsPath, null) { }

        /// <summary>使用指定的悬浮窗和开机自启动设置初始化窗口。</summary>
        /// <param name="taskbarSettingsPath">设置文件路径；空字符串表示不持久化。</param>
        /// <param name="startupRegistration">自启动设置；为空时使用当前用户的设置。</param>
        internal DashboardForm(string taskbarSettingsPath, StartupRegistration startupRegistration)
        {
            Text = "UT70 Power Lab | 实时监控";
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1440, 900);
            MinimumSize = new Size(1120, 720);
            BackColor = Theme.Back; ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            KeyPreview = true;
            _device = new ATKUT70();
            /** 默认管理当前程序和当前 Windows 用户的启动项。 */
            _startupRegistration = startupRegistration ?? new StartupRegistration();
            /** 默认读取用户设置，检查程序可使用独立设置路径。 */
            _taskbarReadout = taskbarSettingsPath == null ? new TaskbarReadoutForm() : new TaskbarReadoutForm(taskbarSettingsPath);
            /** 从可执行文件提取主窗口图标，未找到时使用系统默认图标。 */
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            /** 通知区域与主窗口共用相同的应用图标。 */
            _taskbarNotifyIcon = new NotifyIcon { Icon = this.Icon, Text = "UT70 Power Lab" };
            _taskbarNotifyIcon.MouseDoubleClick += delegate
            {
                /** 双击通知区域图标时恢复主窗口。 */
                ShowDashboardWindow();
                /** 未能嵌入任务栏时继续提供原有悬浮窗。 */
                if (_taskbarWidget == null || !_taskbarWidget.IsEmbedded) ShowTaskbarReadout();
            };
            SubscribeDeviceEvents();
            BuildDashboard();
            /** 界面建立后读取已经保存的自启动状态。 */
            RefreshStartupButton();
            _clockTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _clockTimer.Tick += OnRefreshTick;
            _clockTimer.Start();
            _rateStarted = Stopwatch.GetTimestamp();
            FormClosing += OnFormClosing;
            Shown += delegate
            {
                _taskbarNotifyIcon.Visible = true;
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
                Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
                /** 优先将电流直接显示在系统任务栏。 */
                _taskbarWidgetRequested = true;
                /** 首次创建失败时自动回退到原有悬浮窗。 */
                EnsureTaskbarWidget(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond);
                AppendLog("正在自动连接 UT70…", Theme.Amber);
                OnConnectClick(this, EventArgs.Empty);
            };
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Escape && _fullScreen))
                {
                    ToggleFullscreen(); e.Handled = true; e.SuppressKeyPress = true;
                }
            };
            UpdateConnectionUi(false, "设备未连接");
            AppendLog("面板已就绪，连接 UT70 开始测量", Theme.Muted);
        }

        private void SubscribeDeviceEvents()
        {
            _device.ReceCVDataEvent += OnReceiveData;
            _device.DevSNEvent += OnDeviceSerial;
            _device.DevUIChanageEvent += OnDeviceUiChanged;
            _device.FrequencyEvent += OnFrequencyChanged;
            _device.PinEvent += OnPinChanged;
            _device.FastChargeEvent += OnFastCharge;
            _device.FastChargeDescEvent += OnFastChargeDescription;
        }

        /// <summary>根据实际启动项刷新顶部开关。</summary>
        private void RefreshStartupButton()
        {
            try
            {
                /** 从注册表读取当前用户的自启动状态。 */
                ShowStartupState(_startupRegistration.IsEnabled());
                /** 读取成功后允许用户切换。 */
                _startupButton.Enabled = true;
            }
            catch (Exception error)
            {
                /** 注册表不可访问时保留程序运行并禁用错误的操作。 */
                _startupButton.Enabled = false;
                /** 清除可能过期的高亮状态。 */
                _startupButton.Accent = false;
                /** 直接提示自启动设置不可用。 */
                _startupButton.Text = "自启不可用";
                /** 在提示中保留具体错误以便排查。 */
                _tooltips.SetToolTip(_startupButton, "无法读取开机自启动设置：" + error.Message);
                /** 在设备活动区域记录读取失败。 */
                AppendLog("无法读取开机自启动设置：" + error.Message, Theme.Amber);
            }
        }

        /// <summary>显示当前用户的开机自启动状态。</summary>
        /// <param name="enabled">当前是否已开启自启动。</param>
        private void ShowStartupState(bool enabled)
        {
            /** 使用按钮颜色表示开启状态。 */
            _startupButton.Accent = enabled;
            /** 通过文字明确显示开启或关闭。 */
            _startupButton.Text = enabled ? "开机自启：开" : "开机自启：关";
            /** 为辅助技术提供按钮状态与操作说明。 */
            _startupButton.AccessibleDescription = enabled ? "已开启，点击关闭" : "已关闭，点击开启";
            /** 说明登录当前 Windows 账户后的行为。 */
            _tooltips.SetToolTip(_startupButton, enabled
                ? "登录当前 Windows 账户时自动运行；点击关闭"
                : "登录当前 Windows 账户时自动运行；点击开启");
        }

        /// <summary>切换当前用户的开机自启动设置。</summary>
        /// <param name="sender">触发操作的按钮。</param>
        /// <param name="e">按钮事件参数。</param>
        private void OnStartupClick(object sender, EventArgs e)
        {
            try
            {
                /** 重新读取注册表，兼容程序运行期间发生的外部修改。 */
                bool enabled = !_startupRegistration.IsEnabled();
                /** 只修改本程序对应的启动项。 */
                _startupRegistration.SetEnabled(enabled);
                /** 设置成功后更新按钮状态。 */
                ShowStartupState(enabled);
                /** 在活动区域提示操作结果。 */
                AppendLog(enabled ? "已开启开机自启动" : "已关闭开机自启动", Theme.Muted);
            }
            catch (Exception error)
            {
                /** 设置失败后重新读取真实状态。 */
                RefreshStartupButton();
                /** 明确告诉用户设置未能完成。 */
                MessageBox.Show(this, "无法修改开机自启动设置：\r\n" + error.Message,
                    "开机自启动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void UnsubscribeDeviceEvents()
        {
            _device.ReceCVDataEvent -= OnReceiveData;
            _device.DevSNEvent -= OnDeviceSerial;
            _device.DevUIChanageEvent -= OnDeviceUiChanged;
            _device.FrequencyEvent -= OnFrequencyChanged;
            _device.PinEvent -= OnPinChanged;
            _device.FastChargeEvent -= OnFastCharge;
            _device.FastChargeDescEvent -= OnFastChargeDescription;
        }

        private void OnRefreshTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            long second = now.Ticks / TimeSpan.TicksPerSecond;
            bool updateStatus = _clockSecond != second;
            if (updateStatus)
            {
                _clockSecond = second;
                /** 任务栏重启后自动恢复读数，避免永久消失。 */
                if (_taskbarWidgetRequested) EnsureTaskbarWidget(second);
                /** 悬浮窗可见时也跟随原目标显示器的离线与恢复。 */
                if (_taskbarReadout.Visible) _taskbarReadout.RestorePreferredScreenIfNeeded();
                _clockLabel.Text = now.ToLocalTime().ToString("MM.dd  HH:mm:ss");
                double elapsed = (Stopwatch.GetTimestamp() - _rateStarted) / (double)Stopwatch.Frequency;
                long total = _buffer.Total;
                _receiveRate = elapsed > 0 ? Math.Max(0, total - _ratePreviousTotal) / elapsed : 0;
                _ratePreviousTotal = total; _rateStarted = Stopwatch.GetTimestamp();
                if (_connected && !_connectionBusy && !_commandBusy && !_device.ConnState)
                {
                    _acceptData = false;
                    UpdateConnectionUi(false, "连接已断开");
                    AppendLog("设备连接已断开，请检查 USB", Theme.Amber);
                }
            }
            if (_renderedVersion != _buffer.Version)
            {
                // 接收线程只入缓冲，曲线最多每秒刷新 20 次。
                /** 关闭平均线时跳过对应计算，开启后按当前指标重新生成。 */
                _snapshot = _buffer.Capture(_reviewEndUtc ?? now, _windowTicks, _chart.Metric,
                    Math.Max(200, _chart.Width * 2), _chart.ShowAverage);
                _renderedVersion = _snapshot.Version;
                _chart.SetData(_snapshot);
                /** 根据是否有数据更新历史浏览按钮。 */
                UpdateChartNavigation();
                ChartSample latest = _snapshot.Latest;
                if (latest != null)
                {
                    _voltageTile.AddSpark(latest.Voltage);
                    _currentTile.AddSpark(latest.Current);
                    _powerTile.AddSpark(latest.Power);
                }
            }
            long timestamp = Stopwatch.GetTimestamp();
            if (_snapshot != null && _snapshot.Latest != null)
            {
                ChartSample latest = _snapshot.Latest;
                UpdatePrimaryMeasurements(_snapshot);
                UpdateMeasurementCounters(latest, timestamp);
                if (_readoutVersion != _snapshot.Version && timestamp >= _nextReadoutAt)
                {
                    // 电阻与 D+/D- 等辅助读数每秒更新；原始样本和峰值仍完整统计。
                    UpdateReadout(_resistanceValueLabel, _resistanceCaptionLabel, "阻值", latest.Resistance, "Ω");
                    UpdateReadout(_dpValueLabel, _dpCaptionLabel, "D+", latest.Dp, "V");
                    UpdateReadout(_dmValueLabel, _dmCaptionLabel, "D−", latest.Dm, "V");
                    _readoutVersion = _snapshot.Version;
                    _nextReadoutAt = timestamp + Stopwatch.Frequency;
                }
                if (updateStatus)
                {
                    _tooltips.SetToolTip(_sessionLabel, "本次接收 " + _snapshot.Total.ToString("N0") + " 点" +
                        (_snapshot.Rejected > 0 ? " · 无效 " + _snapshot.Rejected : ""));
                }
            }
            string chartSummary = (_reviewEndUtc.HasValue ? "回看 · " : "") +
                FormatWindowDuration(_windowTicks) + "窗口  ·  接收时间";
            if (_chartSummary.Text != chartSummary) _chartSummary.Text = chartSummary;
            UpdateFreshness(now);
        }

        private void UpdatePrimaryMeasurements(TelemetrySnapshot snapshot)
        {
            ChartSample latest = snapshot.Latest;
            if (latest == null) return;

            // 主卡片直接显示最新有效样本，峰值按缓冲区中的原始样本统计。
            _voltageTile.SetValue(latest.Voltage, snapshot.PeakV);
            _currentTile.SetValue(latest.Current, snapshot.PeakI);
            _powerTile.SetValue(latest.Power, snapshot.PeakP);
        }

        private void UpdateMeasurementCounters(ChartSample latest, long timestamp)
        {
            if (timestamp < _nextCounterReadoutAt) return;
            _nextCounterReadoutAt = timestamp + Stopwatch.Frequency / 2;
            // 只节流可见读数；原始样本仍完整写入缓冲并参与峰值统计。
            _cumulativeReadout.SetReadings(latest.Wh, latest.Ah);
            UpdateTaskbarMeasurementSummary(latest);
        }

        private void UpdateTaskbarMeasurementSummary(ChartSample latest)
        {
            MeasurementText current = DisplayUnits.Format(latest.Current, "A");
            MeasurementText charge = DisplayUnits.Format(latest.Ah, "Ah");
            string title = "UT70 | I:" + current.Text + " | Ah:" + charge.Text;
            if (Text != title) Text = title;
            _taskbarReadout.SetReadings(current.Text, charge.Text);
            /** 同步任务栏内的实时电流和累计电量。 */
            if (_taskbarWidget != null && !_taskbarWidget.IsDisposed) _taskbarWidget.SetReadings(current.Text, charge.Text);
        }

        /// <summary>恢复 UT70 主窗口。</summary>
        private void ShowDashboardWindow()
        {
            /** 最小化时先恢复窗口。 */
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            /** 显示主窗口。 */
            Show();
            /** 将主窗口切换到前台。 */
            Activate();
        }

        private void ShowTaskbarReadout()
        {
            _taskbarReadout.ShowAboveTaskbar(Screen.FromControl(this).WorkingArea);
        }

        /// <summary>通过任务栏菜单主动显示原有悬浮窗。</summary>
        private void ShowFloatingReadout()
        {
            /** 用户主动打开的悬浮窗不属于自动回退。 */
            _fallbackReadout = false;
            /** 显示原有悬浮窗。 */
            ShowTaskbarReadout();
        }

        /// <summary>创建任务栏读数并在任务栏重启后恢复。</summary>
        /// <param name="second">当前 UTC 秒数，用于限制重试频率。</param>
        private void EnsureTaskbarWidget(long second)
        {
            /** 目标任务栏已恢复且当前宿主迁移时需要重新附着。 */
            if (_taskbarWidget != null &&
                _taskbarWidget.IsUsableOnPreferredScreen(_taskbarScreenInterfaceId, _taskbarScreenDeviceName)) return;
            /** 限制重试频率，避免任务栏不可用时频繁创建窗口。 */
            if (second < _nextTaskbarAttempt) return;
            /** 五秒后才允许下一次尝试。 */
            _nextTaskbarAttempt = second + 5;
            /** 释放任务栏重启前失效的窗口。 */
            if (_taskbarWidget != null) _taskbarWidget.Dispose();
            /** 在系统任务栏创建读数窗口。 */
            _taskbarWidget = TaskbarWidget.TryCreate(Handle, ShowDashboardWindow, ShowFloatingReadout,
                _taskbarScreenInterfaceId, _taskbarScreenDeviceName);
            /** 创建成功后同步已有读数。 */
            if (_taskbarWidget != null)
            {
                /** 仅首次成功时记录目标，临时回退不能覆盖原显示器。 */
                if (String.IsNullOrEmpty(_taskbarScreenInterfaceId) && String.IsNullOrEmpty(_taskbarScreenDeviceName))
                {
                    /** 获取任务栏最初所在的显示器。 */
                    Screen screen = _taskbarWidget.TaskbarScreen;
                    /** 保存可跨显示器编号变化匹配的接口标识。 */
                    _taskbarScreenInterfaceId = TaskbarWidget.GetScreenInterfaceIdentifier(screen);
                    /** 接口标识缺失时保留显示设备名称作为兼容回退。 */
                    _taskbarScreenDeviceName = screen.DeviceName;
                }
                /** 继续显示现有电流和累计电量。 */
                _taskbarWidget.SetReadings(_taskbarReadout.CurrentText, _taskbarReadout.ChargeText);
                /** 仅隐藏因任务栏不可用而自动打开的悬浮窗。 */
                if (_fallbackReadout) _taskbarReadout.Hide();
                /** 清除自动回退标记。 */
                _fallbackReadout = false;
                /** 数据有效性将在本次刷新中同步。 */
                return;
            }
            /** 嵌入失败时保留原有悬浮窗作为可用的回退显示。 */
            if (!_taskbarReadout.Visible)
            {
                /** 标记该窗口为自动回退。 */
                _fallbackReadout = true;
                /** 显示原有悬浮窗。 */
                ShowTaskbarReadout();
            }
        }

        private void OnChartWindowScroll(int direction)
        {
            // 只在 DateTime 可表示范围与 100ns 分辨率处饱和，不限制为固定秒数区间。
            double scaledTicks = _windowTicks * Math.Pow(1.25, direction);
            long nextTicks = scaledTicks >= DateTime.MaxValue.Ticks ? DateTime.MaxValue.Ticks :
                scaledTicks <= 1 ? 1 : (long)Math.Round(scaledTicks);
            if (nextTicks == _windowTicks) return;
            _windowTicks = nextTicks;
            /** 实时模式下记住窗口长度，供结束回看后恢复。 */
            if (!_reviewEndUtc.HasValue) _liveWindowTicks = nextTicks;
            _renderedVersion = -1;
            /** 时间范围变化后清除旧选区。 */
            ClearChartSelection();
            /** 同步预设选择器和自定义时长。 */
            UpdateChartWindowSelector();
        }

        private void OnChartRangeSelected(DateTime startUtc, DateTime endUtc, ChartMetric metric)
        {
            _chart.SetRangeStatistics(_buffer.CalculateRangeStatistics(startUtc, endUtc, metric));
            /** 任何非空时间范围都可以放大查看。 */
            _zoomSelectionButton.Enabled = endUtc > startUtc;
        }

        /// <summary>根据当前时间跨度同步预设选择器。</summary>
        private void UpdateChartWindowSelector()
        {
            /** 识别三个常用时间跨度。 */
            int presetIndex = _windowTicks == 10L * TimeSpan.TicksPerSecond ? 0 :
                _windowTicks == 30L * TimeSpan.TicksPerSecond ? 1 :
                _windowTicks == 60L * TimeSpan.TicksPerSecond ? 2 : -1;
            /** 与预设完全一致时显示对应预设。 */
            if (presetIndex >= 0) _windowCombo.SelectedIndex = presetIndex;
            /** 其他跨度显示为自定义时长。 */
            else _windowCombo.SetCustomText(FormatWindowDuration(_windowTicks));
        }

        /// <summary>清除图表选区并关闭选区放大按钮。</summary>
        private void ClearChartSelection()
        {
            /** 清除图表上的选区和统计。 */
            _chart.ClearSelection();
            /** 没有选区时不能重复放大。 */
            _zoomSelectionButton.Enabled = false;
        }

        /// <summary>将鼠标选择的时间区间放大至整个绘图区。</summary>
        private void ZoomSelectedChartRange()
        {
            /** 读取拖选时计算的实际时间边界。 */
            RangeStatistics selection = _chart.SelectedStatistics;
            /** 无有效选区时保持当前曲线。 */
            if (selection == null || selection.EndUtc <= selection.StartUtc) return;
            /** 按选区宽度设置历史窗口。 */
            _windowTicks = (selection.EndUtc - selection.StartUtc).Ticks;
            /** 固定窗口结束时间，避免新样本推动历史区间。 */
            _reviewEndUtc = selection.EndUtc;
            /** 放大后移除旧选区。 */
            ClearChartSelection();
            /** 同步窗口时长显示。 */
            UpdateChartWindowSelector();
            /** 即使没有新样本也立即刷新图表。 */
            _renderedVersion = -1;
            /** 更新浏览及返回实时按钮。 */
            UpdateChartNavigation();
        }

        /// <summary>向较早或较晚时间平移当前曲线窗口。</summary>
        /// <param name="direction">负数向过去，正数向现在移动。</param>
        private void PanChartWindow(int direction)
        {
            /** 没有快照或没有移动方向时无需处理。 */
            if (_snapshot == null || direction == 0) return;
            /** 以半个窗口为每次平移距离。 */
            long step = Math.Max(1, _windowTicks / 2);
            /** 以当前显示的窗口终点作为平移基准。 */
            long current = (_reviewEndUtc ?? _snapshot.EndUtc).Ticks;
            /** 不允许平移到当前时刻之后。 */
            long latest = DateTime.UtcNow.Ticks;
            /** 保证窗口起点仍在 DateTime 可表示范围内。 */
            long earliest = Math.Min(_windowTicks, latest);
            /** 向过去移动时防止减法超出时间边界。 */
            long target = direction < 0 ? Math.Max(earliest, current - Math.Min(current, step)) :
                current >= latest - Math.Min(latest, step) ? latest : current + step;
            /** 从实时状态向过去移动后进入固定回看。 */
            _reviewEndUtc = new DateTime(target, DateTimeKind.Utc);
            /** 时间范围改变时清除旧选区。 */
            ClearChartSelection();
            /** 下一次刷新按新位置生成曲线。 */
            _renderedVersion = -1;
            /** 显示可用的历史浏览操作。 */
            UpdateChartNavigation();
        }

        /// <summary>结束历史回看并恢复进入回看前的实时窗口长度。</summary>
        private void ReturnChartToLive()
        {
            /** 清除固定的历史结束时间。 */
            _reviewEndUtc = null;
            /** 恢复用户此前选择的实时窗口长度。 */
            _windowTicks = _liveWindowTicks;
            /** 清除历史选区。 */
            ClearChartSelection();
            /** 同步时间选择器。 */
            UpdateChartWindowSelector();
            /** 下一次刷新重新跟随当前时间。 */
            _renderedVersion = -1;
            /** 更新导航按钮状态。 */
            UpdateChartNavigation();
        }

        /// <summary>根据数据和回看状态更新图表导航按钮。</summary>
        private void UpdateChartNavigation()
        {
            /** 有可绘制的会话数据时允许向过去浏览。 */
            _panPreviousButton.Enabled = _snapshot != null && _snapshot.Latest != null;
            /** 固定历史窗口后允许向较晚时间浏览。 */
            _panNextButton.Enabled = _reviewEndUtc.HasValue;
            /** 仅在回看时提供返回实时操作。 */
            _returnLiveButton.Enabled = _reviewEndUtc.HasValue;
        }

        private static string FormatWindowDuration(long ticks)
        {
            double seconds = ticks / (double)TimeSpan.TicksPerSecond;
            if (seconds < 0.001) return (seconds * 1000000).ToString("0.#", CultureInfo.InvariantCulture) + " μs ";
            if (seconds < 1) return (seconds * 1000).ToString("0.#", CultureInfo.InvariantCulture) + " ms ";
            if (seconds < 60) return seconds.ToString("0.##", CultureInfo.InvariantCulture) + " 秒 ";
            if (seconds < 3600) return (seconds / 60).ToString("0.##", CultureInfo.InvariantCulture) + " 分 ";
            if (seconds < 86400) return (seconds / 3600).ToString("0.##", CultureInfo.InvariantCulture) + " 小时 ";
            if (seconds < 31536000) return (seconds / 86400).ToString("0.##", CultureInfo.InvariantCulture) + " 天 ";
            return (seconds / 31536000).ToString("0.##", CultureInfo.InvariantCulture) + " 年 ";
        }

        private void UpdateFreshness(DateTime now)
        {
            string state;
            /** 悬浮窗只在数据新鲜时显示电流，其他情况显示连接状态。 */
            string readoutStatus;
            Color color;
            if (_connectionBusy) { state = "正在连接或断开…"; readoutStatus = "连接处理中"; color = Theme.Amber; }
            else if (!_connected) { state = "离线 · 保留最后读数"; readoutStatus = "未连接"; color = Theme.Muted; }
            else if (_snapshot == null || _snapshot.Latest == null) { state = "已连接 · 等待数据"; readoutStatus = "等待数据"; color = Theme.Amber; }
            else
            {
                double age = Math.Max(0, (now - _snapshot.Latest.TimeUtc).TotalSeconds);
                state = age > 2 ? "数据超时 · " + age.ToString("0") + " 秒" : "实时 · " + _receiveRate.ToString("0") + " SPS";
                /** 超时后不再将历史电流显示为当前值。 */
                readoutStatus = age > 2 ? "数据超时" : String.Empty;
                color = age > 2 ? Theme.Amber : Theme.Cyan;
            }
            /** 悬浮窗与托盘提示共用相同的数据有效状态。 */
            _taskbarReadout.SetStatus(readoutStatus);
            /** 系统任务栏读数使用相同的数据有效状态。 */
            if (_taskbarWidget != null && !_taskbarWidget.IsDisposed) _taskbarWidget.SetStatus(readoutStatus);
            /** 在线时保留完整测量值，离线或超时时显示状态。 */
            string tooltip = readoutStatus.Length == 0
                ? "电流 " + _taskbarReadout.CurrentText + " | 电量 " + _taskbarReadout.ChargeText
                : "UT70 · " + readoutStatus;
            /** Windows 通知图标提示文本最多接受 63 个字符。 */
            if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
            /** 内容不变时不重复更新系统通知区域。 */
            if (_taskbarNotifyIcon.Text != tooltip) _taskbarNotifyIcon.Text = tooltip;
            _chartStateLabel.Text = state;
            _chartStateLabel.ForeColor = color;
            _chartDot.DotColor = color;
            string activity = !_connected ? "最近活动  /  等待连接" :
                _snapshot == null || _snapshot.Latest == null ? "最近活动  /  等待测量数据" :
                (_snapshot.Latest.TimeUtc.AddSeconds(2) < now ? "最近活动  /  数据超时" : "最近活动  /  正在接收");
            if (_sessionLabel.Text != activity) _sessionLabel.Text = activity;
        }

        private void OnReceiveData(List<CVDataModel> models)
        {
            if (!_acceptData || models == null || models.Count == 0) return;
            TelemetryBuffer destination = _buffer;
            DateTime receivedUtc = DateTime.UtcNow;
            ChartSample[] copy = new ChartSample[models.Count];
            for (int i = 0; i < models.Count; i++)
            {
                CVDataModel item = models[i];
                if (item != null) copy[i] = new ChartSample(receivedUtc, item.V, item.I, item.P, item.Wh, item.AH, item.R, item.Dp, item.Dm);
            }
            destination.Append(copy);
        }

        private void OnConnectClick(object sender, EventArgs e)
        {
            if (_connectionBusy || _commandBusy || _closing) return;
            bool disconnect = _connected;
            if (!disconnect) ClearTelemetry();
            _acceptData = !disconnect;
            _connectionBusy = true;
            UpdateConnectionUi(_connected, disconnect ? "正在断开…" : "正在连接…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                bool connected = false;
                try
                {
                    lock (_apiLock)
                    {
                        if (disconnect) _device.Disconnect();
                        else _device.ConnDev();
                        connected = _device.ConnState;
                    }
                }
                catch (Exception ex) { failure = ex; connected = _device.ConnState; }
                bool result = connected;
                Exception error = failure;
                PostToUi(delegate
                {
                    _connectionBusy = false;
                    _acceptData = result;
                    UpdateConnectionUi(result, result ? "设备已连接" : "设备未连接");
                    if (error != null) AppendLog("连接操作异常：" + error.Message, Theme.Red);
                    else if (disconnect) AppendLog(result ? "设备仍处于连接状态" : "已断开 UT70 连接", result ? Theme.Amber : Theme.Muted);
                    else AppendLog(result ? "UT70 已连接，等待测量数据" : "未检测到 UT70，请检查 USB", result ? Theme.Cyan : Theme.Amber);
                    if (result && !disconnect) RefreshDeviceInformation();
                    if (!result)
                    {
                        _chart.SetEmptyHint(disconnect ? "设备已断开" : "未检测到设备，请检查 USB 连接");
                        _voltageTile.SetSubtitle("已断开 · 保留最后读数");
                        _currentTile.SetSubtitle("已断开 · 保留最后读数");
                        _powerTile.SetSubtitle("已断开 · 保留最后读数");
                    }
                });
            });
        }

        private void UpdateConnectionUi(bool connected, string text)
        {
            _connected = connected;
            _headerStateLabel.Text = text;
            _headerStateLabel.ForeColor = connected ? Theme.Cyan : Theme.Muted;
            _headerDot.DotColor = connected ? Theme.Cyan : Theme.Faint;
            _connectButton.Text = _connectionBusy ? "请稍候…" : connected ? "断开设备" : "连接设备";
            _connectButton.Accent = !connected;
            SetControlAvailability();
        }

        private void SetControlAvailability()
        {
            bool idle = !_connectionBusy && !_commandBusy && !_closing;
            _connectButton.Enabled = idle;
            _monitorButton.Enabled = _resetButton.Enabled = _protocolScanButton.Enabled = _frequencyCombo.Enabled = _refreshInfoButton.Enabled = _connected && idle;
        }

        private void OnDeviceSerial(byte version, string serial)
        {
            ConfirmDeviceInfoReply(DeviceInfoKind.Serial);
            PostToUi(delegate
            {
                _serialLabel.Text = "SN  " + (String.IsNullOrWhiteSpace(serial) ? "未提供" : serial);
                _tooltips.SetToolTip(_serialLabel, _serialLabel.Text);
                _hardwareLabel.Text = "硬件  V" + (version / 10F).ToString("0.0", CultureInfo.InvariantCulture);
                AppendLog("设备序列号：" + serial, Theme.Cyan);
            });
        }

        private void OnDeviceUiChanged(DevUI mode)
        {
            ConfirmDeviceInfoReply(DeviceInfoKind.Screen);
            PostToUi(delegate { _deviceModeLabel.Text = "界面  " + UiName(mode); AppendLog("设备界面：" + UiName(mode), Theme.Muted); });
        }

        private void OnFrequencyChanged(Frequency frequency)
        {
            if ((int)frequency >= 0 && (int)frequency < 6) ConfirmDeviceInfoReply(DeviceInfoKind.Frequency);
            PostToUi(delegate
            {
                int index = (int)frequency;
                _confirmedFrequencyIndex = index >= 0 && index < 6 ? index : -1;
                RestoreFrequencySelection();
                AppendLog("设备采样率：" + FrequencyText(frequency), Theme.Muted);
            });
        }

        private void RestoreFrequencySelection()
        {
            _loadingFrequency = true;
            _frequencyCombo.SelectedIndex = _confirmedFrequencyIndex;
            _loadingFrequency = false;
        }

        private void OnPinChanged(bool ok)
        {
            ConfirmDeviceInfoReply(DeviceInfoKind.Pin);
            PostToUi(delegate
            {
                _pinLabel.Text = ok ? "通讯  正常" : "通讯  异常";
                _pinLabel.ForeColor = ok ? Theme.Cyan : Theme.Amber;
                AppendLog(ok ? "设备通讯握手正常" : "设备通讯握手未通过", ok ? Theme.Cyan : Theme.Amber);
            });
        }

        private void OnFastCharge(FastChargeType type, int mask)
        {
            string name = ProtocolName(type);
            int[] voltages = { 5, 6, 7, 8, 9, 10, 11, 12, 15, 16, 18, 20, 25, 28, 30, 36, 48 };
            List<string> supported = new List<string>();
            // 电压能力位按 DLL 文档从 0x80 连续排列。
            for (int i = 0; i < voltages.Length; i++) if ((mask & (0x80 << i)) != 0) supported.Add(voltages[i] + "V");
            string text = supported.Count == 0 ? "未返回固定电压点" : String.Join("  ·  ", supported.ToArray());
            PostToUi(delegate
            {
                _protocolHeadline.Text = "最近识别  /  " + name;
                _protocolValues.Text = "电压能力  " + text;
                _tooltips.SetToolTip(_protocolValues, _protocolValues.Text);
                MarkProtocol(name, true);
                AppendLog("识别到 " + name + "：" + text, Theme.Cyan);
            });
        }

        private void OnFastChargeDescription(FastChargeType type, bool success, string description)
        {
            PostToUi(delegate
            {
                _protocolDescription.Text = String.IsNullOrEmpty(description) ? "设备未返回协议说明。" : description;
                _tooltips.SetToolTip(_protocolDescription, _protocolDescription.Text);
                _protocolDescription.ForeColor = success ? Theme.Muted : Theme.Amber;
                MarkProtocol(ProtocolName(type), success);
                if (!success) _protocolHeadline.Text = ProtocolName(type) + "  /  检测未通过";
                AppendLog(ProtocolName(type) + (success ? " 检测通过" : " 检测未通过"), success ? Theme.Cyan : Theme.Amber);
            });
        }

        private void MarkProtocol(string name, bool success)
        {
            ProtocolChip chip;
            if (_protocolChips.TryGetValue(name, out chip)) { chip.Active = success; chip.Failed = !success; }
        }

        private void OnFrequencySelection(object sender, EventArgs e)
        {
            if (_loadingFrequency || _frequencyCombo.SelectedIndex < 0) return;
            if (!_connected || _commandBusy || _connectionBusy) { RestoreFrequencySelection(); return; }
            Frequency selected = (Frequency)_frequencyCombo.SelectedIndex;
            RunDeviceAction("设置采样率", delegate { _device.SetFrequency(selected); _device.GetFrequency(); },
                delegate { AppendLog("已发送采样率设置：" + FrequencyText(selected), Theme.Muted); },
                delegate(Exception ex) { RestoreFrequencySelection(); });
        }

        private void OnResetCounters(object sender, EventArgs e)
        {
            RunDeviceAction("重置累计", delegate
            {
                /** 发送清零命令前记录边界，避免选区跨越清零时误算。 */
                _buffer.MarkCounterReset();
                /** 向仪表发送累计电量和能量清零命令。 */
                _device.ResteAH();
            }, delegate
            {
                _buffer.ResetPeaks();
                AppendLog("已发送电量与能量计数重置命令", Theme.Amber);
            }, null);
        }

        private void OnProtocolScan(object sender, EventArgs e)
        {
            if (!_connected || _commandBusy || _connectionBusy) return;
            foreach (ProtocolChip chip in _protocolChips.Values) { chip.Active = false; chip.Failed = false; }
            _protocolHeadline.Text = "正在检测，等待设备返回结果…";
            _protocolValues.Text = "电压能力  —";
            _protocolDescription.Text = "检测结果由设备返回，灰色协议表示尚未收到结果。";
            RunDeviceAction("自动检测协议", delegate
            {
                if (!_device.AutoDetectionProtocol()) throw new InvalidOperationException("设备未接受检测请求");
            }, delegate { AppendLog("已发送快充协议检测请求", Theme.Cyan); },
                delegate(Exception ex) { _protocolHeadline.Text = "协议检测请求失败"; _protocolDescription.Text = ex.Message; });
        }

        private void SetDeviceUi(DevUI mode)
        {
            RunDeviceAction("切换设备界面", delegate
            {
                if (!_device.SetDevUI(mode)) throw new InvalidOperationException("设备未接受界面切换请求");
            }, delegate { AppendLog("已请求切换到 " + UiName(mode), Theme.Muted); }, null);
        }

        private void RunDeviceAction(string name, Action command, Action completed, Action<Exception> failed)
        {
            if (!_connected || _connectionBusy || _commandBusy || _closing) return;
            _commandBusy = true;
            SetControlAvailability();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try
                {
                    lock (_apiLock)
                    {
                        if (!_device.ConnState) throw new InvalidOperationException("设备已断开连接");
                        command();
                    }
                }
                catch (Exception ex) { failure = ex; }
                Exception error = failure;
                PostToUi(delegate
                {
                    _commandBusy = false;
                    SetControlAvailability();
                    if (error == null) completed();
                    else
                    {
                        AppendLog(name + "失败：" + error.Message, Theme.Red);
                        if (failed != null) failed(error);
                    }
                });
            });
        }

        private void ClearTelemetry()
        {
            lock (_infoReplyLock) Array.Clear(_infoReplyVersions, 0, _infoReplyVersions.Length);
            _buffer = new TelemetryBuffer();
            _snapshot = null; _renderedVersion = -1;
            /** 新的测量会话从实时视图开始。 */
            ReturnChartToLive();
            _readoutVersion = -1; _nextReadoutAt = 0;
            _nextCounterReadoutAt = 0;
            _receiveRate = 0; _ratePreviousTotal = 0; _rateStarted = Stopwatch.GetTimestamp();
            _chart.Clear(); _chart.SetEmptyHint("已连接后自动显示测量曲线");
            _voltageTile.Clear(); _currentTile.Clear(); _powerTile.Clear();
            /** 同时清除累计能量和电量的显示。 */
            _cumulativeReadout.Clear();
            _resistanceValueLabel.Text = _dpValueLabel.Text = _dmValueLabel.Text = "--.---";
            _resistanceCaptionLabel.Text = "阻值 / Ω";
            _dpCaptionLabel.Text = "D+ / V"; _dmCaptionLabel.Text = "D− / V";
            _serialLabel.Text = "SN  —"; _hardwareLabel.Text = "硬件  —";
            _deviceModeLabel.Text = "设备界面  —"; _pinLabel.Text = "通讯  —";
            _pinLabel.ForeColor = Theme.Muted;
            _tooltips.SetToolTip(_serialLabel, "");
            _tooltips.SetToolTip(_protocolValues, "");
            _tooltips.SetToolTip(_protocolDescription, "");
            _chartSummary.Text = "时间基准：电脑接收时间";
            _sessionLabel.Text = "最近活动  /  等待测量数据";
            _tooltips.SetToolTip(_sessionLabel, "本次接收 0 点");
            _confirmedFrequencyIndex = -1; RestoreFrequencySelection();
            _protocolHeadline.Text = "等待协议检测"; _protocolValues.Text = "电压能力  —";
            _protocolDescription.Text = "点击自动检测，查看设备返回的协议能力。";
            Text = "UT70 Power Lab | 实时监控";
            _taskbarNotifyIcon.Text = "UT70 Power Lab";
            _taskbarReadout.SetReadings("-- A", "-- Ah");
            /** 连接新设备时清除任务栏中的旧电流。 */
            if (_taskbarWidget != null && !_taskbarWidget.IsDisposed) _taskbarWidget.SetReadings("-- A", "-- Ah");
            foreach (ProtocolChip chip in _protocolChips.Values) { chip.Active = false; chip.Failed = false; }
        }

        private void ToggleFullscreen()
        {
            if (!_fullScreen)
            {
                _savedBounds = Bounds; _savedWindowState = WindowState;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = Screen.FromControl(this).Bounds;
                _fullScreen = true; _fullscreenButton.Text = "退出全屏";
            }
            else
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = _savedBounds; WindowState = _savedWindowState;
                _fullScreen = false; _fullscreenButton.Text = "全屏 F11";
            }
        }

        private void PostToUi(MethodInvoker action)
        {
            if (_closing || IsDisposed || Disposing || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { if (!_closing && !IsDisposed) action(); }); }
            catch (InvalidOperationException) { }
        }

        private void AppendLog(string message, Color color)
        {
            if (_logList == null || _logList.IsDisposed) return;
            Panel row = new Panel { Height = 23, BackColor = Theme.Surface, Margin = Padding.Empty };
            Label time = Ui.Label(DateTime.Now.ToString("HH:mm:ss"), 8.5F, Theme.Faint, FontStyle.Regular);
            time.Location = new Point(0, 3);
            Label text = Ui.Label(message.Replace("\r", " ").Replace("\n", " "), 9F, color, FontStyle.Regular);
            text.AutoSize = false; text.AutoEllipsis = true;
            text.Bounds = new Rectangle(66, 3, 150, 20);
            text.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _tooltips.SetToolTip(text, message);
            row.Controls.Add(time); row.Controls.Add(text);
            _logList.Controls.Add(row); _logList.Controls.SetChildIndex(row, 0);
            while (_logList.Controls.Count > 40)
            {
                Control last = _logList.Controls[_logList.Controls.Count - 1];
                _logList.Controls.Remove(last); last.Dispose();
            }
            ResizeLogRows();
        }

        private void ResizeLogRows()
        {
            if (_logList == null) return;
            foreach (Control row in _logList.Controls)
            {
                row.Width = Math.Max(120, _logList.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2);
                if (row.Controls.Count > 1) row.Controls[1].Width = Math.Max(50, row.Width - 69);
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_exitReady) return;
            _acceptData = false;
            if (!_closing)
            {
                _closing = true; WakeDeviceInfoWaiters(); _clockTimer.Stop(); UnsubscribeDeviceEvents();
                _taskbarNotifyIcon.Visible = false;
                _taskbarReadout.Hide();
                /** 关闭过程中释放任务栏读数，避免定时器重新显示窗口。 */
                if (_taskbarWidget != null && !_taskbarWidget.IsDisposed) _taskbarWidget.Dispose();
                if (!_connected && !_connectionBusy && !_commandBusy) return;
                SetControlAvailability();
                // 断开操作移到后台，关闭窗口最多等待 1.5 秒。
                _shutdownTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                _shutdownTimer.Tick += delegate { _shutdownTimer.Stop(); _exitReady = true; Close(); };
                _shutdownTimer.Start();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { lock (_apiLock) _device.Disconnect(); } catch { }
                    try { BeginInvoke((MethodInvoker)delegate { _exitReady = true; Close(); }); } catch (InvalidOperationException) { }
                });
            }
            e.Cancel = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closing = true; WakeDeviceInfoWaiters();
                _acceptData = false;
                if (_clockTimer != null) _clockTimer.Dispose();
                if (_shutdownTimer != null) _shutdownTimer.Dispose();
                if (_taskbarNotifyIcon != null) _taskbarNotifyIcon.Dispose();
                if (_taskbarReadout != null) _taskbarReadout.Dispose();
                /** 程序退出时释放任务栏子窗口。 */
                if (_taskbarWidget != null) _taskbarWidget.Dispose();
                _tooltips.Dispose();
                if (_device != null) UnsubscribeDeviceEvents();
            }
            base.Dispose(disposing);
        }

        private static void UpdateReadout(Label valueLabel, Label captionLabel, string title, double value, string baseUnit)
        {
            MeasurementText display = DisplayUnits.Format(value, baseUnit);
            valueLabel.Text = display.Number;
            captionLabel.Text = title + " / " + display.Unit;
        }

        private static string ProtocolName(FastChargeType type)
        {
            switch (type)
            {
                case FastChargeType.BC1_2: return "BC1.2";
                case FastChargeType.QC2: return "QC2";
                case FastChargeType.QC3: return "QC3";
                case FastChargeType.FCP: return "FCP";
                case FastChargeType.SCP: return "SCP";
                case FastChargeType.AFC: return "AFC";
                case FastChargeType.PE1: return "PE1";
                case FastChargeType.PE2: return "PE2";
                case FastChargeType.VOOC: return "VOOC";
                case FastChargeType.PD: return "PD";
                case FastChargeType.DASH: return "DASH";
                case FastChargeType.EMarker: return "E-Marker";
                case FastChargeType.VFCP: return "VFCP";
                case FastChargeType.APPLE2_4: return "Apple 2.4A";
                default: return "未知协议";
            }
        }

        private static string UiName(DevUI mode)
        {
            switch (mode)
            {
                case DevUI.NORMAL: return "基本测量";
                case DevUI.WAVEFORM: return "波形显示";
                case DevUI.DATALOG: return "数据记录";
                case DevUI.FUNUSE: return "功能应用";
                case DevUI.MANUAL: return "手动触发";
                case DevUI.AUTO: return "自动检测";
                case DevUI.MONITOR: return "监控模式";
                case DevUI.LINER: return "线阻模式";
                case DevUI.DASHCHECK: return "DASH 检测";
                case DevUI.EMARKERCHECK: return "E-Marker 检测";
                case DevUI.SETFACE: return "设置";
                default: return "其他";
            }
        }

        private static string FrequencyText(Frequency frequency)
        {
            switch (frequency)
            {
                case Frequency._4SPS: return "4 SPS";
                case Frequency._10SPS: return "10 SPS";
                case Frequency._50SPS: return "50 SPS";
                case Frequency._200SPS: return "200 SPS";
                case Frequency._500SPS: return "500 SPS";
                case Frequency._1000SPS: return "1000 SPS";
                default: return "未知";
            }
        }
    }
}
