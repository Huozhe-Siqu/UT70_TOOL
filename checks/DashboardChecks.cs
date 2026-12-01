using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace UT70Dashboard
{
    internal static class DashboardChecks
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int _assertions;

        /// <summary>用于读取屏幕物理坐标的原生矩形。</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenRect
        {
            /// <summary>左边界。</summary>
            public int Left;
            /// <summary>上边界。</summary>
            public int Top;
            /// <summary>右边界。</summary>
            public int Right;
            /// <summary>下边界。</summary>
            public int Bottom;
        }

        /// <summary>切换当前线程的 DPI 感知上下文。</summary>
        /// <param name="context">目标 DPI 感知上下文。</param>
        /// <returns>切换前的上下文。</returns>
        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        /// <summary>读取窗口在当前 DPI 上下文中的屏幕边界。</summary>
        /// <param name="window">需要检查的窗口。</param>
        /// <param name="bounds">返回的屏幕边界。</param>
        /// <returns>成功时返回真。</returns>
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out ScreenRect bounds);

        /// <summary>查找指定屏幕位置上最前面的窗口。</summary>
        /// <param name="point">屏幕坐标。</param>
        /// <returns>该位置的窗口句柄。</returns>
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        /// <summary>查找窗口所属的顶层窗口。</summary>
        /// <param name="window">子窗口句柄。</param>
        /// <param name="flags">祖先窗口查询方式。</param>
        /// <returns>匹配的祖先窗口句柄。</returns>
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        /// <summary>将控件的逻辑屏幕坐标转换为显示器物理坐标。</summary>
        /// <param name="window">用于确定缩放比例的控件窗口。</param>
        /// <param name="point">需要转换的坐标。</param>
        /// <returns>转换成功时为真。</returns>
        [DllImport("user32.dll")]
        private static extern bool LogicalToPhysicalPointForPerMonitorDPI(IntPtr window, ref Point point);

        /// <summary>读取窗口绘图缓冲中的实际像素颜色。</summary>
        /// <param name="deviceContext">当前绘图设备上下文。</param>
        /// <param name="x">像素横坐标。</param>
        /// <param name="y">像素纵坐标。</param>
        /// <returns>Windows 颜色值。</returns>
        [DllImport("gdi32.dll")]
        private static extern uint GetPixel(IntPtr deviceContext, int x, int y);

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                /** 支持不创建任务栏控件地单独检查选区累计值。 */
                if (args.Contains("--range-counter-check"))
                {
                    /** 使用内存中的合成数据检查选区统计。 */
                    CheckRangeCounterTotals();
                    /** 使用实际图表控件检查选区统计展示。 */
                    CheckRangeCounterPresentation();
                    /** 完成独立检查后退出。 */
                    Console.WriteLine("PASS: selected range counters; no USB commands were sent.");
                    /** 不执行其他界面检查。 */
                    return 0;
                }
                /** 可选的屏幕检查只使用合成读数，不连接设备。 */
                if (args.Contains("--visible-counter-check"))
                {
                    /** 在可见窗口中采样连续刷新画面。 */
                    CheckVisibleCounterPaint();
                    /** 明确检查没有发送设备命令。 */
                    Console.WriteLine("PASS: visible counter refresh; no USB commands were sent.");
                    /** 单独运行屏幕检查后结束。 */
                    return 0;
                }
                /** 单独检查真实任务栏上的背景和文字。 */
                if (args.Contains("--taskbar-visual-check"))
                {
                    /** 只创建使用合成读数的任务栏控件。 */
                    CheckTaskbarVisual();
                    /** 输出检查结果并结束。 */
                    Console.WriteLine("PASS: taskbar visual check; no USB commands were sent.");
                    /** 不执行其他界面检查。 */
                    return 0;
                }
                /** 按需测量高密度曲线的单帧绘制时间。 */
                if (args.Contains("--dense-chart-performance-check"))
                {
                    /** 使用合成数据检查曲线效果与绘制性能。 */
                    CheckDenseChartRendering(true);
                    /** 输出独立性能检查的结果。 */
                    Console.WriteLine("PASS: dense chart performance; no USB commands were sent.");
                    /** 性能检查不执行其他界面测试。 */
                    return 0;
                }
                /** 单独检查开机自启动开关和隔离注册表。 */
                if (args.Contains("--startup-check"))
                {
                    /** 运行不影响用户启动项的独立检查。 */
                    CheckStartupRegistration();
                    /** 输出检查结果。 */
                    Console.WriteLine("PASS: startup registration; no USB commands were sent.");
                    /** 不执行其他检查。 */
                    return 0;
                }
                /** 优先验证历史区间的时间边界和交互操作。 */
                CheckHistoricalWindowFiltering();
                /** 验证显示器重排和临时回退不会丢失目标屏幕。 */
                TaskbarScreenChecks.Run();
                /** 检查拖动选区时实时刷新不会改变时间轴。 */
                CheckChartSelectionRefresh();
                /** 检查选区内电量和能量的累计结果及异常边界。 */
                CheckRangeCounterTotals();
                /** 检查选区累计值在实际图表中的显示。 */
                CheckRangeCounterPresentation();
                /** 使用真实图表事件验证区间回看。 */
                CheckChartHistoryNavigation();
                /** 支持单独运行历史区间检查。 */
                if (args.Contains("--history-navigation-check"))
                {
                    /** 说明本检查没有访问仪表。 */
                    Console.WriteLine("PASS: history navigation; no USB commands were sent.");
                    /** 完成独立检查后直接退出。 */
                    return 0;
                }
                /** 优先检查长时间测量的曲线与历史统计。 */
                CheckLongHistory();
                /** 支持只运行长时间历史的合成数据检查。 */
                if (args.Contains("--history-check"))
                {
                    /** 输出独立检查的结果。 */
                    Console.WriteLine("PASS: long history; no USB commands were sent.");
                    /** 不执行其他界面检查。 */
                    return 0;
                }
                /** 检查开机自启动的注册、关闭和界面状态。 */
                CheckStartupRegistration();
                /** 优先检查平均曲线的原始样本计算。 */
                CheckAverageCurve();
                /** 检查平均曲线的实际绘制与界面开关。 */
                CheckAverageRendering();
                /** 高密度曲线仍需显示尖峰及平均线。 */
                CheckDenseChartRendering(false);
                /** 通过真实窗口消息检查按钮圆角背景。 */
                CheckNativeButtonBackground();
                CheckPaintIsolation();
                /** 通过真实窗口消息检查累计读数的刷新过程。 */
                CheckNativeCounterPaint();
                /** 检查完整工作台持续刷新时的累计区域。 */
                CheckDashboardNativeRefresh();
                CheckSparklinePaintIsolation();
                CheckSurfaceEdges();
                CheckStableReadout();
                CheckUnits();
                CheckTaskbarReadoutSettings();
                /** 检查任务栏整数显示及完整精度提示。 */
                CheckTaskbarIntegerReadout();
                /** 检查不同任务栏方向、主题和读数字号。 */
                CheckTaskbarDrawing();
                /** 使用合成读数检查实际任务栏嵌入，不连接设备。 */
                CheckTaskbarWidget();
                CheckBuffer();
                CheckChartRangeSelection();
                CheckConcurrentAccess();
                CheckRendering();
                CheckContinuousRefresh();
                Console.WriteLine("PASS: " + _assertions + " assertions; no USB commands were sent.");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }

        /// <summary>使用独立注册表项验证开机自启动的完整操作。</summary>
        private static void CheckStartupRegistration()
        {
            /** 主界面必须提供可识别的开机自启动入口。 */
            using (DashboardForm dashboard = new DashboardForm(String.Empty))
                Assert(Descendants(dashboard).Any(control => control.AccessibleName == "开机自启动"),
                    "dashboard provides a startup toggle");
            /** 使用随机注册表路径，避免影响实际的 Windows 启动项。 */
            string registryPath = @"Software\UT70Dashboard.Checks." + Guid.NewGuid().ToString("N");
            /** 构造包含空格和中文的程序路径。 */
            string executablePath = @"C:\Program Files\UT70 测试\UT70Dashboard.exe";
            /** 创建独立测试项并保存无关数据。 */
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(registryPath))
                key.SetValue("OtherApp", "unchanged");
            try
            {
                /** 获取产品使用的注册表操作类。 */
                Type registrationType = typeof(DashboardForm).Assembly.GetType("UT70Dashboard.StartupRegistration");
                /** 确认功能使用真实的启动项操作。 */
                Assert(registrationType != null, "startup registry integration exists");
                /** 将测试注册表路径和程序路径传入产品操作类。 */
                object registration = Activator.CreateInstance(registrationType, PrivateInstance, null,
                    new object[] { registryPath, executablePath }, null);
                /** 通过真实主窗口验证开关与注册表的联动。 */
                ConstructorInfo constructor = typeof(DashboardForm).GetConstructor(PrivateInstance, null,
                    new Type[] { typeof(string), registrationType }, null);
                /** 测试窗口可注入独立的注册表位置。 */
                Assert(constructor != null, "startup registry can be isolated during checks");
                /** 创建不会显示窗口或连接设备的主界面。 */
                using (DashboardForm dashboard = (DashboardForm)constructor.Invoke(new object[] { String.Empty, registration }))
                {
                    /** 获取实际显示的开机自启动按钮。 */
                    ActionButton toggle = Get<ActionButton>(dashboard, "_startupButton");
                    /** 缺少启动项时明确显示关闭。 */
                    Assert(toggle.Enabled && !toggle.Accent && toggle.Text == "开机自启：关",
                        "startup toggle initially shows off");
                    /** 最小窗口尺寸下仍需完整显示按钮文字。 */
                    dashboard.ClientSize = new Size(1120, 720);
                    /** 在不显示窗口的情况下计算实际布局。 */
                    Layout(dashboard);
                    /** 开关必须位于父容器内且能容纳完整文字。 */
                    Assert(toggle.Parent.ClientRectangle.Contains(toggle.Bounds) &&
                        toggle.Width >= TextRenderer.MeasureText(toggle.Text, toggle.Font).Width,
                        "startup toggle remains readable at minimum window size");
                    /** 触发用户单击按钮的真实事件。 */
                    Invoke(toggle, "OnClick", EventArgs.Empty);
                    /** 确认启动项包含完整引号路径且保留无关值。 */
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(registryPath))
                    {
                        /** 有空格的路径必须整体加引号。 */
                        Assert((string)key.GetValue("UT70PowerLab") == "\"" + executablePath + "\"",
                            "startup command quotes the complete executable path");
                        /** 创建启动项时不能修改其他应用的数据。 */
                        Assert((string)key.GetValue("OtherApp") == "unchanged", "enabling startup preserves unrelated values");
                    }
                    /** 开启后界面必须立即反馈实际状态。 */
                    Assert(toggle.Accent && toggle.Text == "开机自启：开", "startup toggle shows on");
                    /** 重新创建窗口时恢复注册表中已经保存的状态。 */
                    using (DashboardForm restored = (DashboardForm)constructor.Invoke(new object[] { String.Empty, registration }))
                    {
                        /** 新窗口显示开启状态。 */
                        ActionButton restoredToggle = Get<ActionButton>(restored, "_startupButton");
                        /** 不需要再次点击也能识别已开启的启动项。 */
                        Assert(restoredToggle.Accent && restoredToggle.Text == "开机自启：开",
                            "startup toggle restores saved state");
                        /** 关闭自启动。 */
                        Invoke(restoredToggle, "OnClick", EventArgs.Empty);
                        /** 窗口立即显示关闭状态。 */
                        Assert(!restoredToggle.Accent && restoredToggle.Text == "开机自启：关",
                            "startup toggle shows off after disabling");
                    }
                    /** 关闭操作只删除本程序的启动项。 */
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(registryPath))
                    {
                        /** 自启动项已经移除。 */
                        Assert(key.GetValue("UT70PowerLab") == null, "disabling startup removes its entry");
                        /** 无关数据保持原样。 */
                        Assert((string)key.GetValue("OtherApp") == "unchanged", "disabling startup preserves unrelated values");
                    }
                    /** 原窗口仍显示旧状态；再次点击应以注册表实际状态为准。 */
                    Invoke(toggle, "OnClick", EventArgs.Empty);
                    /** 外部状态变化后用户仍可直接开启自启动。 */
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(registryPath))
                        Assert((string)key.GetValue("UT70PowerLab") == "\"" + executablePath + "\"",
                            "startup toggle reads current registry state before changing it");
                }
                /** 模拟注册表无法读取的情况，不显示窗口或修改实际启动项。 */
                object unavailable = Activator.CreateInstance(registrationType, PrivateInstance, null,
                    new object[] { null, executablePath }, null);
                /** 注册表异常不能阻止主界面创建。 */
                using (DashboardForm dashboard = (DashboardForm)constructor.Invoke(new object[] { String.Empty, unavailable }))
                {
                    /** 读取失败时禁用开关并明确提示。 */
                    ActionButton toggle = Get<ActionButton>(dashboard, "_startupButton");
                    /** 不把未知状态误显示为开启或关闭。 */
                    Assert(!toggle.Enabled && toggle.Text == "自启不可用",
                        "unavailable registry does not crash the dashboard");
                }
                /** 构造加引号后恰好为 260 个字符的路径。 */
                string boundaryPath = @"C:\" + new String('a', 251) + ".exe";
                /** 使用独立注册表验证支持的最大长度。 */
                object boundaryRegistration = Activator.CreateInstance(registrationType, PrivateInstance, null,
                    new object[] { registryPath, boundaryPath }, null);
                /** 恰好达到上限的启动项应能正常保存。 */
                registrationType.GetMethod("SetEnabled").Invoke(boundaryRegistration, new object[] { true });
                /** 验证注册表实际保存完整路径。 */
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(registryPath))
                    Assert((string)key.GetValue("UT70PowerLab") == "\"" + boundaryPath + "\"",
                        "startup accepts a command at the Windows length limit");
                /** Windows 登录启动项的完整命令最长为 260 个字符。 */
                string longPath = @"C:\" + new String('a', 255) + ".exe";
                /** 将超长程序路径限制在隔离注册表中测试。 */
                object longRegistration = Activator.CreateInstance(registrationType, PrivateInstance, null,
                    new object[] { registryPath, longPath }, null);
                /** 记录启动命令是否被明确拒绝。 */
                bool rejected = false;
                try
                {
                    /** 尝试开启不符合 Windows 长度要求的启动项。 */
                    registrationType.GetMethod("SetEnabled").Invoke(longRegistration, new object[] { true });
                }
                catch (TargetInvocationException error)
                {
                    /** 超长路径必须向调用方报告明确错误。 */
                    rejected = error.InnerException is InvalidOperationException;
                }
                /** 不能把 Windows 无法处理的启动项显示为已开启。 */
                Assert(rejected, "startup rejects commands longer than the Windows limit");
                /** 写入失败不能覆盖原有的有效启动项。 */
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(registryPath))
                    Assert((string)key.GetValue("UT70PowerLab") == "\"" + boundaryPath + "\"",
                        "rejected startup command leaves existing registration intact");
            }
            finally
            {
                /** 只删除本次随机创建的测试项。 */
                Registry.CurrentUser.DeleteSubKey(registryPath, false);
            }
        }

        /// <summary>检查任务栏嵌入、电流变化和失效状态。</summary>
        private static void CheckTaskbarWidget()
        {
            /** 检查前创建普通窗口，用于检测是否影响原有 DPI 设置。 */
            using (Form owner = new Form())
            {
                /** 提前创建主窗口句柄。 */
                IntPtr ownerHandle = owner.Handle;
                /** 记录主窗口原有的 DPI 意识。 */
                int originalDpi = TaskbarWidget.GetWindowAwareness(ownerHandle);
                /** 记录菜单触发的主窗口操作。 */
                int mainRequests = 0;
                /** 记录菜单触发的悬浮窗操作。 */
                int floatingRequests = 0;
                /** 在现有任务栏创建不连接设备的测试图标。 */
                using (TaskbarWidget widget = TaskbarWidget.TryCreate(ownerHandle,
                    delegate { mainRequests++; }, delegate { floatingRequests++; }))
                {
                    /** 没有交互式任务栏时跳过界面集成检查。 */
                    if (widget == null)
                    {
                        Console.WriteLine("Taskbar widget: skipped because no usable interactive taskbar is available.");
                        return;
                    }
                    /** 验证窗口实际属于任务栏，而不是独立悬浮窗。 */
                    Assert(widget.IsEmbedded, "current readout is a native child of the taskbar");
                    /** 确保跨进程嵌入不改变主窗口的 DPI 意识。 */
                    Assert(TaskbarWidget.GetWindowAwareness(ownerHandle) == originalDpi,
                        "taskbar embedding leaves the dashboard DPI awareness unchanged");
                    /** 新建普通窗口仍应继承原有的线程 DPI 意识。 */
                    using (Form nextWindow = new Form())
                        Assert(TaskbarWidget.GetWindowAwareness(nextWindow.Handle) == originalDpi,
                            "taskbar embedding restores the thread DPI context for subsequent windows");
                    /** 模拟设备发送电流和累计电量。 */
                    widget.SetReadings("155.538 mA", "5.055 mAh");
                    /** 模拟当前数据有效。 */
                    widget.SetStatus(String.Empty);
                    /** 图标必须展示新的测量值。 */
                    Assert(widget.DisplayText == "156 mA", "taskbar widget shows rounded current");
                    /** 超时后不能继续显示旧电流。 */
                    widget.SetStatus("数据超时");
                    Assert(widget.DisplayText == "数据超时", "taskbar widget replaces stale current with status");
                    /** 恢复数据后重新显示电流。 */
                    widget.SetStatus(String.Empty);
                    Assert(widget.DisplayText == "156 mA", "taskbar widget restores current after data resumes");
                    /** 断开设备后不能将历史电流当作实时值。 */
                    widget.SetStatus("未连接");
                    Assert(widget.DisplayText == "未连接", "taskbar widget marks disconnection");
                    /** 接收值及单位变化时立即替换可见文字。 */
                    widget.SetReadings("12.300 μA", "5.055 mAh");
                    widget.SetStatus(String.Empty);
                    Assert(widget.DisplayText == "12 μA", "taskbar widget updates current and units");
                    /** 通过真实鼠标事件打开任务栏图标的右键菜单。 */
                    Invoke(widget, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0));
                    /** 读取窗口实际使用的右键菜单。 */
                    ContextMenuStrip widgetMenu = Get<ContextMenuStrip>(widget, "_menu");
                    /** 用户右键时菜单应能显示。 */
                    Assert(widgetMenu.Visible, "taskbar widget opens its context menu on right click");
                    /** 菜单应能够触发打开主窗口的操作。 */
                    widgetMenu.Items.OfType<ToolStripMenuItem>().First(item => item.Text.Contains("主窗口")).PerformClick();
                    Assert(mainRequests == 1, "taskbar context menu opens the dashboard");
                    /** 菜单应能够触发显示原有悬浮窗的操作。 */
                    widgetMenu.Items.OfType<ToolStripMenuItem>().First(item => item.Text.Contains("悬浮窗")).PerformClick();
                    Assert(floatingRequests == 1, "taskbar context menu can show the existing floating readout");
                    /** 关闭测试时打开的菜单。 */
                    widgetMenu.Close();
                }
            }
        }

        /// <summary>检查任务栏整数读数和悬停提示中的完整精度。</summary>
        private static void CheckTaskbarIntegerReadout()
        {
            /** 构造离屏控件，不连接设备。 */
            using (TaskbarWidget widget = (TaskbarWidget)Activator.CreateInstance(typeof(TaskbarWidget),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { IntPtr.Zero, null, null }, null))
            {
                /** 覆盖不同单位、四舍五入边界和特殊数值。 */
                string[,] cases = {
                    { "3.407 mA", "3 mA" }, { "3.499 mA", "3 mA" }, { "3.500 mA", "4 mA" },
                    { "-3.500 mA", "-4 mA" }, { "-0.100 μA", "0 μA" },
                    { "999.999 μA", "1000 μA" }, { "1.200E-4 μA", "0 μA" },
                    { "-- A", "-- A" }, { "— A", "— A" }, { "∞ A", "∞ A" }
                };
                /** 开始显示有效电流。 */
                widget.SetStatus(String.Empty);
                /** 验证每种原始读数的整数显示。 */
                for (int index = 0; index < cases.GetLength(0); index++)
                {
                    /** 保留原始电流和累计电量。 */
                    widget.SetReadings(cases[index, 0], "5.055 mAh");
                    /** 校验任务栏显示的整数和单位。 */
                    Assert(widget.DisplayText == cases[index, 1], "taskbar integer current: " + cases[index, 0]);
                    /** 悬停提示仍应包含完整电流和电量。 */
                    Assert(Get<ToolTip>(widget, "_tooltip").GetToolTip(widget) ==
                        "电流 " + cases[index, 0] + " | 电量 5.055 mAh", "taskbar tooltip keeps full precision");
                    /** 无障碍文字与可见整数保持一致。 */
                    Assert(widget.AccessibleDescription == cases[index, 1], "accessible taskbar current matches display");
                }
                /** 数据超时仍应显示状态而不是整数。 */
                widget.SetStatus("数据超时");
                /** 校验超时状态。 */
                Assert(widget.DisplayText == "数据超时", "taskbar integer display preserves timeout status");
            }
        }

        /// <summary>对比任务栏控件显示和隐藏时的实际背景。</summary>
        private static void CheckTaskbarVisual()
        {
            /** 创建只用于选择显示器的普通窗口。 */
            using (Form owner = new Form())
            /** 在现有任务栏上创建使用模拟数据的控件。 */
            using (TaskbarWidget widget = TaskbarWidget.TryCreate(owner.Handle, null, null))
            {
                /** 必须成功创建真实任务栏控件才能验证画面。 */
                Assert(widget != null, "taskbar visual check requires a usable taskbar");
                /** 设置截图中的典型电流读数。 */
                widget.SetReadings("3.407 mA", "5.055 mAh");
                /** 标记数据有效。 */
                widget.SetStatus(String.Empty);
                /** 完成待处理的绘制。 */
                Application.DoEvents();
                /** 等待桌面合成器呈现控件。 */
                Thread.Sleep(150);
                /** 在感知显示器缩放的上下文中读取物理边界。 */
                Rectangle physicalBounds = GetPhysicalBounds(widget.Handle);
                /** 采集控件可见时的画面。 */
                using (Bitmap visible = new Bitmap(physicalBounds.Width, physicalBounds.Height))
                /** 记录电流变化后的画面。 */
                using (Bitmap updated = new Bitmap(physicalBounds.Width, physicalBounds.Height))
                /** 记录数据超时后的画面。 */
                using (Bitmap timedOut = new Bitmap(physicalBounds.Width, physicalBounds.Height))
                /** 采集控件隐藏后的同一任务栏区域。 */
                using (Bitmap hidden = new Bitmap(physicalBounds.Width, physicalBounds.Height))
                {
                    /** 读取显示控件时的屏幕像素。 */
                    CapturePhysicalScreen(visible, physicalBounds);
                    /** 保存本次测试控件的局部画面，便于检查文字显示。 */
                    visible.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "taskbar-widget.png"), ImageFormat.Png);
                    /** 确认透明区域仍可接收鼠标操作。 */
                    Assert(GetPhysicalWindowAt(new Point(physicalBounds.Left + 1, physicalBounds.Top + 1)) == widget.Handle,
                        "transparent taskbar widget keeps its clickable area");
                    /** 模拟电流和单位变化。 */
                    widget.SetReadings("12.300 μA", "5.055 mAh");
                    /** 处理当前窗口消息。 */
                    Application.DoEvents();
                    /** 等待桌面合成器更新读数。 */
                    Thread.Sleep(150);
                    /** 读取变化后的局部画面。 */
                    CapturePhysicalScreen(updated, physicalBounds);
                    /** 模拟测量数据超时。 */
                    widget.SetStatus("数据超时");
                    /** 处理当前窗口消息。 */
                    Application.DoEvents();
                    /** 等待桌面合成器更新状态。 */
                    Thread.Sleep(150);
                    /** 读取超时状态画面。 */
                    CapturePhysicalScreen(timedOut, physicalBounds);
                    /** 暂时隐藏本次创建的测试控件。 */
                    widget.Hide();
                    /** 处理隐藏和任务栏重绘消息。 */
                    Application.DoEvents();
                    /** 等待任务栏背景重新显示。 */
                    Thread.Sleep(150);
                    /** 读取控件原位置上的任务栏背景。 */
                    CapturePhysicalScreen(hidden, physicalBounds);
                    /** 比较不含图标和文字的控件角落。 */
                    Color withWidget = visible.GetPixel(1, 1);
                    /** 读取对应的原生任务栏颜色。 */
                    Color taskbar = hidden.GetPixel(1, 1);
                    /** 记录实际采样位置和颜色。 */
                    Console.WriteLine("Taskbar visual: bounds=" + physicalBounds + "; widget-corner=" + withWidget +
                        "; taskbar-corner=" + taskbar + ".");
                    /** 原生背景必须透过控件空白区域显示。 */
                    Assert(Math.Abs(withWidget.R - taskbar.R) <= 3 && Math.Abs(withWidget.G - taskbar.G) <= 3 &&
                        Math.Abs(withWidget.B - taskbar.B) <= 3, "taskbar background remains visible through the widget");
                    /** 测试画面中必须存在实际绘制的电流。 */
                    Assert(CountDifferentPixels(visible, hidden) > 30, "taskbar current is visible on the screen");
                    /** 电流变化必须改变实际屏幕画面。 */
                    Assert(CountDifferentPixels(visible, updated) > 30, "taskbar screen updates when current changes");
                    /** 超时状态必须替换之前的电流画面。 */
                    Assert(CountDifferentPixels(updated, timedOut) > 30, "taskbar screen replaces stale current with status");
                }
            }
        }

        /// <summary>检查透明绘制在不同方向、缩放和主题下的可读性。</summary>
        private static void CheckTaskbarDrawing()
        {
            /** 构造离屏控件，不触碰真实设备。 */
            using (TaskbarWidget widget = (TaskbarWidget)Activator.CreateInstance(typeof(TaskbarWidget),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { IntPtr.Zero, null, null }, null))
            {
                /** 覆盖常用电流、较长电流和连接状态。 */
                string[] values = { "3.407 mA", "999.999 μA", "-999.999 mA", "未连接", "数据超时" };
                /** 同时覆盖常规和高缩放显示器。 */
                float[] scales = { 1F, 2.25F };
                /** 分别检查纵向和横向任务栏。 */
                foreach (bool vertical in new bool[] { true, false })
                /** 分别检查两种缩放比例。 */
                foreach (float scale in scales)
                /** 分别检查浅色和深色任务栏文字。 */
                foreach (Color ink in new Color[] { Color.FromArgb(20, 20, 20), Color.White })
                {
                    /** 根据实际布局设置控件方向。 */
                    Set(widget, "_vertical", vertical);
                    /** 按显示器缩放计算像素尺寸。 */
                    Set(widget, "_scale", scale);
                    /** 指定当前主题前景色。 */
                    Set(widget, "_ink", ink);
                    /** 使用与实际任务栏一致的控件尺寸。 */
                    widget.ClientSize = vertical
                        ? new Size((int)Math.Round(48 * scale), (int)Math.Round(40 * scale))
                        : new Size((int)Math.Round(90 * scale), (int)Math.Round(48 * scale));
                    /** 检查各种读数和状态。 */
                    foreach (string value in values)
                    {
                        /** 设置当前模拟读数。 */
                        widget.SetReadings(value, "5.055 mAh");
                        /** 将内容按电流读数路径绘制。 */
                        widget.SetStatus(String.Empty);
                        /** 为离屏检查创建透明位图。 */
                        using (Bitmap bitmap = new Bitmap(widget.Width, widget.Height, PixelFormat.Format32bppPArgb))
                        /** 创建使用该位图的绘图对象。 */
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            /** 从完全透明的画面开始。 */
                            graphics.Clear(Color.Transparent);
                            /** 使用产品实际的图标和文字绘制方法。 */
                            Invoke(widget, "DrawContent", graphics);
                            /** 数字区域从图标下方或右侧开始。 */
                            int startX = vertical ? 0 : (int)Math.Round(15 * scale);
                            /** 纵向时只检查图标下方的文字。 */
                            int startY = vertical ? (int)(bitmap.Height * 0.52F) : 0;
                            /** 记录文字像素的边界。 */
                            Rectangle textBounds = FindVisiblePixels(bitmap, startX, startY);
                            /** 每种读数或状态都必须绘制出可见文字。 */
                            Assert(!textBounds.IsEmpty, "taskbar text is visible: " + value);
                            /** 长文字不能贴住或超出控件左右边缘。 */
                            Assert(textBounds.Left > 0 && textBounds.Right < bitmap.Width,
                                "taskbar text fits its width: " + value + ", bounds=" + textBounds + ", size=" + bitmap.Size);
                            /** 典型电流的文字高度应随屏幕缩放保持可读。 */
                            if (value == "3.407 mA")
                                Assert(textBounds.Height >= 7F * scale,
                                    "taskbar current uses a readable scaled font: " + textBounds.Height + " at " + scale);
                            /** 左上角应保持透明，避免覆盖任务栏原色。 */
                            Assert(bitmap.GetPixel(0, 0).A == 0, "taskbar drawing keeps its background transparent");
                        }
                    }
                }
            }
        }

        /// <summary>查找位图指定区域中可见像素的边界。</summary>
        /// <param name="bitmap">需要检查的透明位图。</param>
        /// <param name="startX">检查区域左边界。</param>
        /// <param name="startY">检查区域上边界。</param>
        /// <returns>可见像素边界；没有内容时返回空矩形。</returns>
        private static Rectangle FindVisiblePixels(Bitmap bitmap, int startX, int startY)
        {
            /** 初始化待计算的边界。 */
            int left = bitmap.Width, top = bitmap.Height, right = -1, bottom = -1;
            /** 逐列检查指定区域。 */
            for (int x = startX; x < bitmap.Width; x++)
                /** 逐行检查指定区域。 */
                for (int y = startY; y < bitmap.Height; y++)
                {
                    /** 忽略完全透明的背景。 */
                    if (bitmap.GetPixel(x, y).A < 20) continue;
                    /** 扩展实际文字的像素边界。 */
                    left = Math.Min(left, x);
                    /** 更新上边界。 */
                    top = Math.Min(top, y);
                    /** 更新右边界。 */
                    right = Math.Max(right, x);
                    /** 更新下边界。 */
                    bottom = Math.Max(bottom, y);
                }
            /** 返回包含所有可见像素的矩形。 */
            return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        /// <summary>统计两张同尺寸屏幕截图的明显变化。</summary>
        /// <param name="first">第一张截图。</param>
        /// <param name="second">第二张截图。</param>
        /// <returns>颜色明显变化的像素数量。</returns>
        private static int CountDifferentPixels(Bitmap first, Bitmap second)
        {
            /** 初始化变化像素计数。 */
            int count = 0;
            /** 遍历截图中的每一列。 */
            for (int x = 0; x < first.Width; x++)
                /** 遍历截图中的每一行。 */
                for (int y = 0; y < first.Height; y++)
                {
                    /** 读取第一张截图中的像素。 */
                    Color before = first.GetPixel(x, y);
                    /** 读取第二张截图中的像素。 */
                    Color after = second.GetPixel(x, y);
                    /** 忽略桌面透明混合产生的微小变化。 */
                    if (Math.Abs(before.R - after.R) + Math.Abs(before.G - after.G) + Math.Abs(before.B - after.B) > 45)
                        count++;
                }
            /** 返回实际发生变化的像素数量。 */
            return count;
        }

        /// <summary>查找物理屏幕坐标处接收鼠标的窗口。</summary>
        /// <param name="point">物理屏幕坐标。</param>
        /// <returns>该位置的窗口句柄。</returns>
        private static IntPtr GetPhysicalWindowAt(Point point)
        {
            /** 临时使用每显示器 DPI 感知上下文。 */
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            /** 切换失败时不能验证物理坐标。 */
            Assert(previous != IntPtr.Zero, "taskbar hit test enters a physical DPI context");
            try
            {
                /** 读取当前位置接收鼠标的窗口。 */
                return WindowFromPoint(point);
            }
            finally
            {
                /** 恢复测试线程原有的 DPI 上下文。 */
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>读取窗口的物理屏幕边界。</summary>
        /// <param name="window">需要检查的窗口句柄。</param>
        /// <returns>对应显示器的物理像素矩形。</returns>
        private static Rectangle GetPhysicalBounds(IntPtr window)
        {
            /** 临时使用每显示器 DPI 感知上下文。 */
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            /** 切换失败时停止检查，避免采样错误位置。 */
            Assert(previous != IntPtr.Zero, "taskbar visual test enters a physical DPI context");
            try
            {
                /** 接收原生屏幕边界。 */
                ScreenRect bounds;
                /** 必须成功读取测试窗口的位置。 */
                Assert(GetWindowRect(window, out bounds), "taskbar visual test reads the widget bounds");
                /** 返回物理像素坐标。 */
                return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            }
            finally
            {
                /** 恢复测试线程原有的 DPI 上下文。 */
                SetThreadDpiAwarenessContext(previous);
            }
        }

        /// <summary>在物理像素坐标下采集指定区域。</summary>
        /// <param name="bitmap">接收屏幕画面的位图。</param>
        /// <param name="bounds">物理屏幕区域。</param>
        private static void CapturePhysicalScreen(Bitmap bitmap, Rectangle bounds)
        {
            /** 临时使用每显示器 DPI 感知上下文。 */
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            /** 切换失败时停止检查，避免采样错误位置。 */
            Assert(previous != IntPtr.Zero, "taskbar capture enters a physical DPI context");
            try
            {
                /** 创建位图绘图对象。 */
                using (Graphics graphics = Graphics.FromImage(bitmap))
                    /** 仅读取测试控件所在区域。 */
                    graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            }
            finally
            {
                /** 恢复测试线程原有的 DPI 上下文。 */
                SetThreadDpiAwarenessContext(previous);
            }
        }

        private static ChartSample Sample(DateTime time, float voltage)
        {
            return new ChartSample(time, voltage, 2.5F, voltage * 2.5F, 1.25F, 0.5F, 8F, 2.7F, 2.6F);
        }

        private static void CheckPaintIsolation()
        {
            using (Panel parent = new Panel { BackColor = Theme.Surface, Size = new Size(300, 100) })
            using (Label label = Ui.Label("26.550", 25F, Theme.Text, FontStyle.Regular))
            using (Bitmap bitmap = new Bitmap(220, 55))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                label.AutoSize = false;
                label.Size = bitmap.Size;
                parent.Controls.Add(label);
                int parentPaints = 0;
                parent.Paint += delegate { parentPaints++; };
                graphics.Clear(Color.Magenta);
                // 直接走标签局部重绘的背景路径，不强制重绘整张静态截图。
                typeof(Control).GetMethod("OnPaintBackground", PrivateInstance).Invoke(label,
                    new object[] { new PaintEventArgs(graphics, label.ClientRectangle) });
                typeof(Control).GetMethod("OnPaint", PrivateInstance).Invoke(label,
                    new object[] { new PaintEventArgs(graphics, label.ClientRectangle) });
                Console.WriteLine("Live label background repaint replayed parent " + parentPaints + " time(s).");
                Console.WriteLine("Label background: " + label.BackColor + "; painted corner: " + bitmap.GetPixel(0, 0));
                Assert(parentPaints == 0, "a live readout repaint must not replay the parent container");
                Assert(bitmap.GetPixel(0, 0).ToArgb() == Theme.Surface.ToArgb(), "live label clears its own background");
            }
        }

        /// <summary>记录窗口收到的原生绘制和文字更新消息。</summary>
        private sealed class PaintMessageProbe : NativeWindow, IDisposable
        {
            /// <summary>绘制消息数量。</summary>
            public int Paints;
            /// <summary>背景擦除消息数量。</summary>
            public int Erases;
            /// <summary>原生文字更新消息数量。</summary>
            public int SetTexts;

            /// <summary>开始观察控件的真实窗口句柄。</summary>
            /// <param name="control">需要观察的控件。</param>
            public PaintMessageProbe(Control control)
            {
                /** 将探针附着在已经创建的窗口句柄上。 */
                AssignHandle(control.Handle);
            }

            /// <summary>记录消息后交给原窗口继续处理。</summary>
            /// <param name="message">收到的窗口消息。</param>
            protected override void WndProc(ref Message message)
            {
                /** 记录重绘请求。 */
                if (message.Msg == 0x000F) Paints++;
                /** 记录系统背景擦除请求。 */
                if (message.Msg == 0x0014) Erases++;
                /** 记录原生标签文字更改。 */
                if (message.Msg == 0x000C) SetTexts++;
                /** 按原来的窗口过程处理消息。 */
                base.WndProc(ref message);
            }

            /// <summary>移除窗口消息探针。</summary>
            public void Dispose()
            {
                /** 恢复原有窗口过程。 */
                ReleaseHandle();
            }
        }

        /// <summary>显示测试窗口时不抢占用户当前输入焦点。</summary>
        private sealed class PassiveProbeForm : Form
        {
            /// <summary>窗口显示时保持当前活动窗口。</summary>
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        /// <summary>记录按钮在真实重绘过程中的圆角像素。</summary>
        private sealed class ButtonPaintProbe : ActionButton
        {
            /// <summary>下一次绘制前是否用醒目颜色模拟旧画面。</summary>
            public bool SeedPreviousPixels;
            /// <summary>最近一次实际绘制后的左下角颜色。</summary>
            public Color BottomLeft { get; private set; }
            /// <summary>最近一次实际绘制后的右下角颜色。</summary>
            public Color BottomRight { get; private set; }
            /// <summary>实际收到的绘制次数。</summary>
            public int Paints;

            /// <summary>记录系统双缓冲中的按钮角落颜色。</summary>
            /// <param name="e">系统提供的绘图参数。</param>
            protected override void OnPaint(PaintEventArgs e)
            {
                /** 用橙色模拟缓冲区中残留的旧画面。 */
                if (SeedPreviousPixels) e.Graphics.Clear(Color.Orange);
                /** 每次仅污染一个画面。 */
                SeedPreviousPixels = false;
                /** 使用生产按钮的实际绘制路径。 */
                base.OnPaint(e);
                /** 确保绘制命令已提交后再读取像素。 */
                e.Graphics.Flush();
                /** 暂时获取当前双缓冲的设备上下文。 */
                IntPtr deviceContext = e.Graphics.GetHdc();
                try
                {
                    /** 读取按钮左下方未被圆角覆盖的像素。 */
                    BottomLeft = ColorTranslator.FromWin32((int)GetPixel(deviceContext, 0, Height - 1));
                    /** 读取按钮右下方未被圆角覆盖的像素。 */
                    BottomRight = ColorTranslator.FromWin32((int)GetPixel(deviceContext, Width - 1, Height - 1));
                }
                finally
                {
                    /** 释放设备上下文以便系统继续绘制。 */
                    e.Graphics.ReleaseHdc(deviceContext);
                }
                /** 统计实际的窗口绘制次数。 */
                Paints++;
            }
        }

        /// <summary>检查实际窗口重绘是否清除按钮圆角残留。</summary>
        private static void CheckNativeButtonBackground()
        {
            /** 使用不抢焦点的短暂测试窗口，不连接设备。 */
            using (PassiveProbeForm host = new PassiveProbeForm { ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - 190,
                    Screen.PrimaryScreen.WorkingArea.Bottom - 90),
                ClientSize = new Size(180, 80), BackColor = Theme.Surface })
            /** 按钮与主界面使用相同的生产绘制方式。 */
            using (ButtonPaintProbe button = new ButtonPaintProbe { Text = "V", Accent = true,
                Bounds = new Rectangle(20, 20, 100, 35) })
            {
                /** 将按钮加入真实窗口。 */
                host.Controls.Add(button);
                /** 创建真实的窗口和控件句柄。 */
                host.Show();
                /** 处理首次绘制消息。 */
                Application.DoEvents();
                /** 分别检查高亮、普通和禁用状态及两种父容器底色。 */
                for (int state = 0; state < 4; state++)
                {
                    /** 页面顶部和卡片区域使用不同的父容器颜色。 */
                    host.BackColor = state % 2 == 0 ? Theme.Surface : Theme.Back;
                    /** 前两种状态保持按钮可用。 */
                    button.Enabled = state != 2;
                    /** 高亮和普通按钮都需要清理圆角。 */
                    button.Accent = state % 2 == 0;
                    /** 在当前按钮缓冲中注入上一帧残留颜色。 */
                    button.SeedPreviousPixels = true;
                    /** 请求带残留颜色的绘制。 */
                    button.Invalidate();
                    /** 同步执行首次测试绘制。 */
                    button.Update();
                    /** 处理系统可能延后派发的绘制消息。 */
                    Application.DoEvents();
                    /** 记录污染画面后的实际绘制次数。 */
                    int previousPaints = button.Paints;
                    /** 再次请求普通绘制，模拟按钮状态或界面变化。 */
                    button.Invalidate();
                    /** 同步执行真实窗口重绘。 */
                    button.Update();
                    /** 处理真实窗口的待处理消息。 */
                    Application.DoEvents();
                    /** 确认系统实际重绘了当前状态。 */
                    Assert(button.Paints > previousPaints, "native button repaint executes");
                    /** 两个圆角都应恢复为当前父容器背景。 */
                    Assert(button.BottomLeft.ToArgb() == host.BackColor.ToArgb() &&
                        button.BottomRight.ToArgb() == host.BackColor.ToArgb(),
                        "native button repaint clears old colors in every button state");
                }
                /** 输出实际覆盖的系统重绘次数。 */
                Console.WriteLine("Native button corners: clean across four states; paints=" + button.Paints + ".");
                /** 隐藏测试窗口。 */
                host.Hide();
            }
        }

        /// <summary>在屏幕上采样累计读数的连续刷新画面。</summary>
        private static void CheckVisibleCounterPaint()
        {
            /** 获取主屏幕可用区域，将短暂测试窗放在右下角。 */
            Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
            /** 测试窗口不显示在任务栏，也不连接设备。 */
            using (PassiveProbeForm host = new PassiveProbeForm { ShowInTaskbar = false, TopMost = true,
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                Location = new Point(workingArea.Right - 340, workingArea.Bottom - 160),
                ClientSize = new Size(320, 130), BackColor = Theme.Surface })
            /** 标题说明窗口显示的是合成数据。 */
            using (Label heading = new Label { Text = "累计读数刷新验证 · 模拟数据", Dock = DockStyle.Top,
                Height = 22, BackColor = Theme.Surface, ForeColor = Theme.Muted })
            /** 使用与主界面相同的累计读数控件。 */
            using (CumulativeReadout readout = new CumulativeReadout())
            {
                /** 准备初始数值，避免将等待状态作为空白帧。 */
                readout.SetReadings(0.001, 0.005);
                /** 先加入填充区域，再加入顶部说明。 */
                host.Controls.Add(readout);
                /** 将测试说明放在读数上方。 */
                host.Controls.Add(heading);
                /** 显示短暂的无焦点测试窗口。 */
                host.Show();
                /** 完成首次布局和屏幕绘制。 */
                host.Refresh();
                /** 处理窗口首次显示消息。 */
                Application.DoEvents();
                /** 等待桌面合成器呈现初始画面。 */
                Thread.Sleep(150);
                /** 记录只包含测试控件的屏幕区域。 */
                Rectangle screenBounds = readout.RectangleToScreen(readout.ClientRectangle);
                /** 保存逻辑坐标下的左上角。 */
                Point physicalTopLeft = screenBounds.Location;
                /** 保存逻辑坐标下的右下角。 */
                Point physicalBottomRight = new Point(screenBounds.Right, screenBounds.Bottom);
                /** 将左上角转换为屏幕物理像素坐标。 */
                bool convertedTop = LogicalToPhysicalPointForPerMonitorDPI(readout.Handle, ref physicalTopLeft);
                /** 将右下角转换为屏幕物理像素坐标。 */
                bool convertedBottom = LogicalToPhysicalPointForPerMonitorDPI(readout.Handle, ref physicalBottomRight);
                /** 坐标转换失败时停止屏幕测试，避免采样到其他区域。 */
                Assert(convertedTop && convertedBottom, "visible counter screen coordinates convert to physical pixels");
                /** 按物理像素创建屏幕采样区域。 */
                Rectangle physicalBounds = Rectangle.FromLTRB(physicalTopLeft.X, physicalTopLeft.Y,
                    physicalBottomRight.X, physicalBottomRight.Y);
                /** 检查实际屏幕中心点是否由测试窗口占据。 */
                IntPtr foregroundAtPoint = WindowFromPoint(new Point(screenBounds.Left + screenBounds.Width / 2,
                    screenBounds.Top + screenBounds.Height / 2));
                /** 判断该位置的窗口是否属于测试宿主。 */
                bool testWindowOnTop = GetAncestor(foregroundAtPoint, 2) == host.Handle;
                /** 测试窗口被其他程序遮挡时不能把采样结果当作有效画面。 */
                Assert(testWindowOnTop, "visible counter test window is not obscured");
                /** 后台线程运行标志。 */
                int sampling = 1;
                /** 已采集的画面数量。 */
                int frames = 0;
                /** 两行数字任一行消失的画面数量。 */
                int emptyFrames = 0;
                /** 记录能量行检测到的最多文字像素。 */
                int maxEnergyPixels = 0;
                /** 记录电量行检测到的最多文字像素。 */
                int maxChargePixels = 0;
                /** 记录首帧的背景像素，便于判断屏幕捕获是否有效。 */
                Color firstPixel = Color.Empty;
                /** 保存屏幕采样期间的异常。 */
                Exception captureError = null;
                /** 在独立线程中采集实际桌面合成后的控件区域。 */
                Thread capture = new Thread(delegate()
                {
                    try
                    {
                        /** 只创建覆盖测试控件的位图。 */
                        using (Bitmap bitmap = new Bitmap(physicalBounds.Width, physicalBounds.Height))
                        /** 创建位图绘图对象以接收屏幕区域。 */
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            /** 主线程刷新期间持续采样。 */
                            while (Interlocked.CompareExchange(ref sampling, 0, 0) == 1)
                            {
                                /** 只读取测试窗口自己的屏幕区域。 */
                                graphics.CopyFromScreen(physicalBounds.Location, Point.Empty, physicalBounds.Size);
                                /** 保存首帧左上角像素。 */
                                if (frames == 0) firstPixel = bitmap.GetPixel(0, 0);
                                /** 统计上方能量数值的亮色像素。 */
                                int energyPixels = 0;
                                /** 统计下方电量数值的亮色像素。 */
                                int chargePixels = 0;
                                /** 跳过左侧标题和右侧彩色单位，仅检查数值区域。 */
                                for (int x = bitmap.Width * 76 / screenBounds.Width;
                                    x < bitmap.Width - bitmap.Width * 46 / screenBounds.Width; x += 2)
                                {
                                    /** 隔行采样，降低测试对刷新性能的影响。 */
                                    for (int y = 0; y < bitmap.Height; y += 2)
                                    {
                                        /** 读取当前测试区域的像素。 */
                                        Color pixel = bitmap.GetPixel(x, y);
                                        /** 只统计明亮的数值文字。 */
                                        if (pixel.R <= 180 || pixel.G <= 180 || pixel.B <= 180) continue;
                                        /** 将像素计入对应读数行。 */
                                        if (y < bitmap.Height / 2) energyPixels++;
                                        /** 下半区对应累计电量。 */
                                        else chargePixels++;
                                    }
                                }
                                /** 如果任一行没有足够的文字像素，则记录该画面。 */
                                if (energyPixels < 5 || chargePixels < 5) emptyFrames++;
                                /** 记录能量行在采样期间出现的最多亮色像素。 */
                                maxEnergyPixels = Math.Max(maxEnergyPixels, energyPixels);
                                /** 记录电量行在采样期间出现的最多亮色像素。 */
                                maxChargePixels = Math.Max(maxChargePixels, chargePixels);
                                /** 记录已经采集的画面。 */
                                frames++;
                                /** 给界面线程和桌面合成器保留处理时间。 */
                                Thread.Sleep(5);
                            }
                        }
                    }
                    /** 将采样异常交回界面线程处理。 */
                    catch (Exception error) { captureError = error; }
                });
                /** 避免异常退出时残留前台线程。 */
                capture.IsBackground = true;
                /** 开始屏幕采样。 */
                capture.Start();
                /** 以高于产品实际频率的速度连续改变两项数值。 */
                for (int index = 0; index < 120; index++)
                {
                    /** 同一帧中更新累计能量和电量。 */
                    readout.SetReadings(0.001 + index * 0.000001, 0.005 + index * 0.000001);
                    /** 同步完成当前控件绘制。 */
                    readout.Update();
                    /** 处理窗口和桌面消息。 */
                    Application.DoEvents();
                    /** 在每轮刷新之间允许屏幕采样。 */
                    Thread.Sleep(10);
                }
                /** 通知采样线程结束。 */
                Interlocked.Exchange(ref sampling, 0);
                /** 等待后台采样线程退出。 */
                capture.Join();
                /** 将屏幕采样失败作为明确错误报告。 */
                if (captureError != null) throw new InvalidOperationException("Visible counter capture failed.", captureError);
                /** 输出实际采集帧数和缺少文字的帧数。 */
                Console.WriteLine("Visible counter refresh: captured=" + frames + "; missing-number-frames=" + emptyFrames +
                    "; max-number-pixels=" + maxEnergyPixels + "/" + maxChargePixels + "; first-background=" + firstPixel +
                    "; screen-bounds=" + screenBounds + "; physical-bounds=" + physicalBounds +
                    "; test-window-on-top=" + testWindowOnTop + ".");
                /** 需要足够多的真实屏幕样本。 */
                Assert(frames >= 20, "visible counter refresh collects enough screen frames");
                /** 首帧背景必须属于测试窗口自身。 */
                Assert(firstPixel.ToArgb() == Theme.Surface.ToArgb(), "visible counter capture reads the test surface");
                /** 刷新时两项读数不应出现整行消失。 */
                Assert(emptyFrames == 0, "visible counter refresh keeps both numbers present");
                /** 隐藏测试窗口。 */
                host.Hide();
            }
        }

        /// <summary>使用真实窗口和消息循环检查累计区域刷新。</summary>
        private static void CheckNativeCounterPaint()
        {
            /** 测试窗口不创建设备对象，也不连接 USB。 */
            using (Form host = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000), Size = new Size(320, 120) })
            /** 使用产品当前的累计数值控件。 */
            using (CumulativeReadout readout = new CumulativeReadout())
            {
                /** 将累计读数放入真实窗口。 */
                host.Controls.Add(readout);
                /** 创建可见窗口及其句柄。 */
                host.Show();
                /** 排空首次显示产生的消息。 */
                Application.DoEvents();
                /** 观察实际数值控件收到的消息。 */
                using (PaintMessageProbe probe = new PaintMessageProbe(readout))
                {
                    /** 统计数值更新是否导致父窗口重新布局。 */
                    int layouts = 0;
                    /** 记录父窗口布局次数。 */
                    host.Layout += delegate { layouts++; };
                    /** 统计控件请求重绘的次数。 */
                    int invalidations = 0;
                    /** 记录每次局部重绘请求。 */
                    readout.Invalidated += delegate { invalidations++; };
                    /** 连续更新数值，并在每次更新后处理系统绘制消息。 */
                    for (int index = 0; index < 30; index++)
                    {
                        /** 同时改变能量、电量并覆盖自动单位切换。 */
                        readout.SetReadings(0.00099 + index * 0.000001, 0.005 + index * 0.000001);
                        /** 处理当前窗口消息。 */
                        Application.DoEvents();
                        /** 确保待处理的绘制同步完成。 */
                        readout.Update();
                    }
                    /** 保存变化后的重绘次数。 */
                    int changedInvalidations = invalidations;
                    /** 相同数值再次提交时不应请求新的重绘。 */
                    readout.SetReadings(0.001019, 0.005029);
                    /** 输出实际收到的消息，便于判断刷新链路。 */
                    Console.WriteLine("Native counter refresh: paint=" + probe.Paints + "; erase=" + probe.Erases +
                        "; set-text=" + probe.SetTexts + "; parent-layout=" + layouts +
                        "; invalidations=" + changedInvalidations + ".");
                    /** 每次真实变化应产生一次局部绘制请求。 */
                    Assert(changedInvalidations == 30 && invalidations == changedInvalidations,
                        "changed counter values repaint once and unchanged values do not repaint");
                    /** 系统必须实际处理绘制，而不是只验证离屏位图。 */
                    Assert(probe.Paints >= 25, "native message loop paints changed counter values");
                    /** 不应出现单独的背景擦除过程。 */
                    Assert(probe.Erases == 0, "counter refresh avoids separate background erasure");
                    /** 累计值更新不调用原生窗口文字更新。 */
                    Assert(probe.SetTexts == 0, "counter updates avoid native WM_SETTEXT");
                    /** 计数变化不应触发父容器重新布局。 */
                    Assert(layouts == 0, "counter updates do not relayout their parent");
                    /** 最后一次绘制应同时保留正确的数值和单位。 */
                    Assert(readout.Energy.Number == "1.019" && readout.Energy.Unit == "mWh" &&
                        readout.Charge.Number == "5.029" && readout.Charge.Unit == "mAh",
                        "counter values and units update together");
                    /** 辅助技术也应能读取最新的数值和单位。 */
                    Assert(readout.AccessibleDescription.Contains("1.019 mWh") &&
                        readout.AccessibleDescription.Contains("5.029 mAh"),
                        "accessible counter description follows the displayed values");
                }
                /** 隐藏测试窗口。 */
                host.Hide();
            }
        }

        /// <summary>在真实窗口消息循环中检查完整工作台的持续刷新。</summary>
        private static void CheckDashboardNativeRefresh()
        {
            /** 创建不持久化设置的主界面，但不显示主窗体以避免自动连接设备。 */
            using (DashboardForm dashboard = new DashboardForm(String.Empty))
            /** 测试宿主只显示现有控件，不执行设备连接流程。 */
            using (Form host = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000), ClientSize = new Size(1440, 900) })
            {
                /** 停止产品定时器，由测试主动提交合成样本。 */
                Get<System.Windows.Forms.Timer>(dashboard, "_clockTimer").Stop();
                /** 将工作台内容移到不连接设备的独立宿主。 */
                Control page = dashboard.Controls[0];
                /** 暂时解除原窗体对工作台的持有。 */
                dashboard.Controls.Remove(page);
                /** 将工作台放入测试宿主。 */
                host.Controls.Add(page);
                /** 创建实际窗口及全部子控件句柄。 */
                host.Show();
                /** 完成首次布局和绘制。 */
                Application.DoEvents();
                /** 获取真正用于显示累计值的控件。 */
                CumulativeReadout readout = Get<CumulativeReadout>(dashboard, "_cumulativeReadout");
                /** 获取真实数据缓冲区。 */
                TelemetryBuffer buffer = Get<TelemetryBuffer>(dashboard, "_buffer");
                /** 统计累计区域所在父容器的布局次数。 */
                int parentLayouts = 0;
                /** 统计累计控件的位置和尺寸变化。 */
                int geometryChanges = 0;
                /** 统计累计区域的失效次数。 */
                int invalidations = 0;
                /** 监听累计区域所在布局容器。 */
                readout.Parent.Layout += delegate { parentLayouts++; };
                /** 监听控件尺寸变化。 */
                readout.SizeChanged += delegate { geometryChanges++; };
                /** 监听控件位置变化。 */
                readout.LocationChanged += delegate { geometryChanges++; };
                /** 监听累计区域的重绘请求。 */
                readout.Invalidated += delegate { invalidations++; };
                /** 观察真实累计控件收到的系统窗口消息。 */
                using (PaintMessageProbe probe = new PaintMessageProbe(readout))
                {
                    /** 同时变化主读数、累计值和辅助读数。 */
                    for (int index = 0; index < 24; index++)
                    {
                        /** 模拟新的有效设备样本，不调用设备 DLL。 */
                        DateTime now = DateTime.UtcNow;
                        /** 将变化的数据写入与生产界面相同的缓冲区。 */
                        buffer.Append(new ChartSample[] { new ChartSample(now, 5F + index * 0.001F,
                            0.5F + index * 0.001F, 2.5F + index * 0.001F,
                            0.001F + index * 0.000001F, 0.005F + index * 0.000001F,
                            10F + index * 0.01F, 1F + index * 0.001F, 2F + index * 0.001F) });
                        /** 强制每一轮都检查累计值更新。 */
                        Set(dashboard, "_nextCounterReadoutAt", 0L);
                        /** 强制每一轮都检查辅助值更新。 */
                        Set(dashboard, "_nextReadoutAt", 0L);
                        /** 执行生产环境使用的定时刷新路径。 */
                        Invoke(dashboard, "OnRefreshTick", null, EventArgs.Empty);
                        /** 完成当前一轮窗口消息和绘制。 */
                        Application.DoEvents();
                        /** 确保当前读数的待处理绘制已完成。 */
                        readout.Update();
                    }
                    /** 输出完整工作台刷新时观察到的绘制和布局情况。 */
                    Console.WriteLine("Dashboard native refresh: paint=" + probe.Paints + "; erase=" + probe.Erases +
                        "; parent-layout=" + parentLayouts + "; geometry=" + geometryChanges +
                        "; invalidations=" + invalidations + ".");
                    /** 合成数据必须产生实际累计区绘制。 */
                    Assert(probe.Paints >= 20, "dashboard refresh paints cumulative readings");
                    /** 累计区域不应单独擦除背景。 */
                    Assert(probe.Erases == 0, "dashboard refresh does not erase cumulative background");
                    /** 更新期间累计区域不应被移动或缩放。 */
                    Assert(geometryChanges == 0, "dashboard refresh preserves cumulative readout bounds");
                    /** 其他区域同时刷新时，累计区域也不应触发父容器布局。 */
                    Assert(parentLayouts == 0, "dashboard refresh does not relayout the cumulative region");
                    /** 每次累计值变化都应只请求一次局部重绘。 */
                    Assert(invalidations == 24, "dashboard refresh requests one cumulative repaint per sample");
                }
                /** 将工作台归还原窗体，保证正常释放。 */
                host.Controls.Remove(page);
                /** 恢复工作台的原有归属。 */
                dashboard.Controls.Add(page);
            }
        }

        private static void CheckSparklinePaintIsolation()
        {
            using (MetricTile tile = new MetricTile("CURRENT", "电流", "A", Theme.Lime))
            {
                tile.Size = new Size(420, 120);
                Sparkline spark = Get<Sparkline>(tile, "_spark");
                spark.Add(0.4F); spark.Add(0.41F);
                int tilePaints = 0;
                tile.Paint += delegate { tilePaints++; };
                using (Bitmap bitmap = new Bitmap(spark.Width, spark.Height))
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Magenta);
                    PaintControl(spark, graphics);
                    Console.WriteLine("Sparkline repaint replayed KPI " + tilePaints + " time(s).");
                    Assert(tilePaints == 0, "sparkline repaint must not erase the KPI readout");
                    Assert(bitmap.GetPixel(0, 0).ToArgb() == Theme.Surface.ToArgb(), "sparkline background painted");
                }
            }
        }

        private static void CheckSurfaceEdges()
        {
            using (Panel parent = new Panel { BackColor = Theme.Back, Size = new Size(300, 130) })
            using (DashboardCard card = new DashboardCard { Size = new Size(280, 110) })
            using (Bitmap bitmap = new Bitmap(card.Width, card.Height))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                parent.Controls.Add(card);
                graphics.Clear(Color.Magenta);
                PaintControl(card, graphics);
                Assert(bitmap.GetPixel(0, 0).ToArgb() == Theme.Back.ToArgb(), "rounded card clears corner pixels");
                using (ActionButton button = new ActionButton { Size = new Size(100, 35) })
                using (Bitmap buttonBitmap = new Bitmap(button.Width, button.Height))
                using (Graphics buttonGraphics = Graphics.FromImage(buttonBitmap))
                {
                    card.Controls.Add(button);
                    buttonGraphics.Clear(Color.Magenta);
                    PaintControl(button, buttonGraphics);
                    Assert(buttonBitmap.GetPixel(0, 0).ToArgb() == Theme.Surface.ToArgb(), "button corners use parent background");
                }
            }
        }

        private static void PaintControl(Control control, Graphics graphics)
        {
            PaintEventArgs args = new PaintEventArgs(graphics, control.ClientRectangle);
            typeof(Control).GetMethod("OnPaintBackground", PrivateInstance).Invoke(control, new object[] { args });
            typeof(Control).GetMethod("OnPaint", PrivateInstance).Invoke(control, new object[] { args });
        }

        private static void CheckStableReadout()
        {
            using (MetricTile tile = new MetricTile("VOLTAGE", "电压", "V", Theme.Cyan))
            {
                tile.Size = new Size(420, 120);
                tile.SetValue(4.985, 4.999);
                IntPtr handle = tile.Handle;
                int invalidations = 0;
                tile.Invalidated += delegate { invalidations++; };
                for (int i = 0; i < 20; i++) tile.SetValue(4.985, 4.999);
                Console.WriteLine("Unchanged KPI requested " + invalidations + " repaint(s).");
                Assert(invalidations == 0, "unchanged displayed readings must not request repaints");
                tile.SetValue(4.986, 4.999);
                Assert(invalidations == 1, "changed reading requests repaint");
            }
        }

        private static void CheckUnits()
        {
            AssertDisplay(0, "A", "0.000", "A");
            AssertDisplay(-0.0, "V", "0.000", "V");
            AssertDisplay(0.0000123, "A", "12.300", "μA");
            AssertDisplay(0.0123, "A", "12.300", "mA");
            AssertDisplay(1.234, "A", "1.234", "A");
            AssertDisplay(1234, "W", "1.234", "kW");
            AssertDisplay(0.5, "V", "500.000", "mV");
            AssertDisplay(0.0000005, "V", "0.500", "μV");
            AssertDisplay(0.01234, "Wh", "12.340", "mWh");
            AssertDisplay(0.0025, "Ah", "2.500", "mAh");
            AssertDisplay(1234, "Wh", "1.234", "kWh");
            AssertDisplay(4700, "Ω", "4.700", "kΩ");
            AssertDisplay(4700000, "Ω", "4.700", "MΩ");
            AssertDisplay(0.02, "Ω", "20.000", "mΩ");
            AssertDisplay(-0.002, "A", "-2.000", "mA");
            AssertDisplay(0.0009999996, "A", "1.000", "mA");
            AssertDisplay(0.9999996, "A", "1.000", "A");
            AssertDisplay(999.9996, "A", "1.000", "kA");
            AssertDisplay(0.9994, "A", "999.400", "mA");
            AssertDisplay((double)0.001F, "A", "1.000", "mA");
            AssertDisplay((double)0.000001F, "A", "1.000", "μA");
            AssertDisplay(4700000000, "Ω", "4.700", "GΩ");
            AssertDisplay(Double.NaN, "A", "—", "A");
            AssertDisplay(Double.PositiveInfinity, "Ω", "∞", "Ω");
            AssertDisplay(Double.NegativeInfinity, "Ω", "−∞", "Ω");
            Assert(DisplayUnits.Format(1e-12, "A").Number != "0.000", "nonzero tiny readings not rounded to zero");
            MeasurementUnit axis = DisplayUnits.Select(0.0019, "A");
            Assert(axis.Symbol == "mA" && axis.FormatNumber(0.0012, false) == "1.200", "axis scaling matches hover scaling");
            Console.WriteLine("Units: micro/milli/base/kilo/mega, rounding boundaries, negatives and special values passed.");
        }

        private static void AssertDisplay(double value, string baseUnit, string number, string unit)
        {
            MeasurementText result = DisplayUnits.Format(value, baseUnit);
            Assert(result.Number == number && result.Unit == unit, "automatic unit: " + value + " " + baseUnit + " => " + result.Text);
        }

        /// <summary>检查平均曲线使用完整样本并正确处理时间边界。</summary>
        private static void CheckAverageCurve()
        {
            /** 使用固定起点构造可手工核对的时间序列。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 创建独立缓冲区避免影响设备数据。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 写入窗口外样本、相同时间戳样本和中断后的样本。 */
            buffer.Append(new ChartSample[]
            {
                new ChartSample(epoch, 2, 1, 4, 0, 0, 0, 0, 0),
                new ChartSample(epoch.AddMilliseconds(500), 4, 2, 8, 0, 0, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 8, 4, 16, 0, 0, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 12, 6, 24, 0, 0, 0, 0, 0),
                new ChartSample(epoch.AddMilliseconds(1500), 16, 8, 32, 0, 0, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(3), 20, 10, 40, 0, 0, 0, 0, 0)
            });
            /** 逐项核对电压、电流和功率的独立均值。 */
            CheckAverageMetric(buffer, epoch, ChartMetric.Voltage, 8, 12, 20);
            /** 电流曲线应使用电流样本而不是电压样本。 */
            CheckAverageMetric(buffer, epoch, ChartMetric.Current, 4, 6, 10);
            /** 功率曲线应使用功率样本而不是其他指标。 */
            CheckAverageMetric(buffer, epoch, ChartMetric.Power, 16, 24, 40);
            /** 构造远超绘图点数的密集样本。 */
            ChartSample[] dense = new ChartSample[1000];
            /** 前 999 个样本均为 1，最后一个样本为 100。 */
            for (int index = 0; index < dense.Length; index++)
                dense[index] = Sample(epoch.AddMilliseconds(index), index == 999 ? 100 : 1);
            /** 为压缩精度测试准备独立缓冲。 */
            TelemetryBuffer denseBuffer = new TelemetryBuffer();
            /** 保留全部原始样本供均值计算。 */
            denseBuffer.Append(dense);
            /** 将绘图预算限制为 8 点以触发曲线压缩。 */
            TelemetrySnapshot compressed = denseBuffer.Capture(epoch.AddMilliseconds(999),
                TimeSpan.TicksPerSecond, ChartMetric.Voltage, 8);
            /** 读取实际输出的平均曲线。 */
            AveragePoint[] averages = compressed.AveragePoints;
            /** 输出点数必须受预算约束。 */
            Assert(averages.Length <= 8 && averages.Length > 0, "moving-average drawing budget");
            /** 最后一点必须采用全部 1000 个原始样本，结果为 1099 / 1000。 */
            Assert(Math.Abs(averages[averages.Length - 1].Value - 1.099) < 0.000001,
                "moving average uses raw samples before drawing compression");
        }

        /// <summary>检查指定测量指标在窗口边界及中断后的平均值。</summary>
        /// <param name="buffer">包含原始样本的缓冲区。</param>
        /// <param name="epoch">测试数据的起始时间。</param>
        /// <param name="metric">需要检查的测量指标。</param>
        /// <param name="first">窗口首个时间点的期望均值。</param>
        /// <param name="middle">第二个时间点的期望均值。</param>
        /// <param name="last">中断后的期望均值。</param>
        private static void CheckAverageMetric(TelemetryBuffer buffer, DateTime epoch,
            ChartMetric metric, double first, double middle, double last)
        {
            /** 可见区从第 1 秒开始，但首点仍应纳入此前半秒的样本。 */
            TelemetrySnapshot snapshot = buffer.Capture(epoch.AddSeconds(3), 2L * TimeSpan.TicksPerSecond, metric, 20);
            /** 一批相同接收时间的样本只产生一个平均点。 */
            AveragePoint[] averages = snapshot.AveragePoints;
            /** 可见区有三个不同的接收时间。 */
            Assert(averages.Length == 3, "moving average groups equal timestamps and respects visible window");
            /** 首点应包含窗口之前的数据，同时排除恰好超过 1 秒的样本。 */
            Assert(Math.Abs(averages[0].Value - first) < 0.000001, "moving average includes preceding samples");
            /** 后续样本应移除超过 1 秒的旧值。 */
            Assert(Math.Abs(averages[1].Value - middle) < 0.000001, "moving average advances its time window");
            /** 长时间没有数据后不能沿用过期样本。 */
            Assert(Math.Abs(averages[2].Value - last) < 0.000001, "moving average resets naturally after a gap");
        }

        /// <summary>检查平均线绘制、坐标范围和工具栏开关。</summary>
        private static void CheckAverageRendering()
        {
            /** 使用历史高值和可见区低值检查纵轴是否容纳均值。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 构造独立的测试数据缓冲区。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 前一秒的历史数据会让均值高于可见的原始曲线。 */
            buffer.Append(new ChartSample[]
            {
                Sample(epoch, 100), Sample(epoch.AddMilliseconds(500), 10), Sample(epoch.AddMilliseconds(700), 10)
            });
            /** 仅显示后两个原始样本，同时保留历史样本参与计算。 */
            TelemetrySnapshot snapshot = buffer.Capture(epoch.AddMilliseconds(700),
                TimeSpan.TicksPerMillisecond * 300, ChartMetric.Voltage, 100);
            /** 使用真实图表控件绘制到测试位图。 */
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(500, 240) })
            {
                /** 装载包含原始曲线和平均曲线的快照。 */
                chart.SetData(snapshot);
                /** 默认应显示平均曲线。 */
                Assert(chart.ShowAverage, "moving average is visible by default");
                /** 读取开启时的实际绘制结果。 */
                using (Bitmap visible = new Bitmap(chart.Width, chart.Height))
                {
                    /** 在不显示窗口的情况下执行实际绘图。 */
                    chart.DrawToBitmap(visible, chart.ClientRectangle);
                    /** 平均线即使高于原始曲线也必须处于绘图区内。 */
                    int visiblePixels = CountAveragePixels(visible);
                    /** 关闭平均线后再次绘图。 */
                    chart.ShowAverage = false;
                    /** 比较关闭状态的真实像素。 */
                    using (Bitmap hidden = new Bitmap(chart.Width, chart.Height))
                    {
                        /** 绘制关闭平均线后的画面。 */
                        chart.DrawToBitmap(hidden, chart.ClientRectangle);
                        /** 开启状态必须有清晰的紫色平均曲线。 */
                        Assert(visiblePixels > 30, "average line is visible inside scaled plot");
                        /** 关闭状态不能继续绘制紫色曲线。 */
                        Assert(CountAveragePixels(hidden) == 0, "average line disappears when hidden");
                    }
                }
                /** 恢复显示后切换指标，旧指标的均值不能短暂冒充新指标。 */
                chart.ShowAverage = true;
                /** 尚未收到新指标快照时切换到电流。 */
                chart.Metric = ChartMetric.Current;
                /** 检查切换瞬间的实际绘制结果。 */
                using (Bitmap switched = new Bitmap(chart.Width, chart.Height))
                {
                    /** 让控件绘制新指标和旧快照。 */
                    chart.DrawToBitmap(switched, chart.ClientRectangle);
                    /** 绘图区内不能出现属于电压的平均曲线。 */
                    Assert(CountAveragePixels(switched) == 0, "metric switch does not draw stale average values");
                }
            }
            /** 使用真实主界面验证按钮能控制计算和显示。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                /** 停止定时器并由测试主动刷新。 */
                Get<System.Windows.Forms.Timer>(form, "_clockTimer").Stop();
                /** 为实时刷新构造当前时间附近的合成数据。 */
                DateTime now = DateTime.UtcNow;
                /** 创建只用于界面开关的缓冲区。 */
                TelemetryBuffer liveBuffer = new TelemetryBuffer();
                /** 写入最近的两条有效样本。 */
                liveBuffer.Append(new ChartSample[] { Sample(now.AddMilliseconds(-50), 4), Sample(now, 6) });
                /** 注入合成数据而不连接设备。 */
                Set(form, "_buffer", liveBuffer);
                /** 刷新前保持设备状态不变。 */
                Set(form, "_clockSecond", DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond);
                /** 读取主界面创建的平均值按钮。 */
                ActionButton selector = Get<ActionButton>(form, "_averageSelector");
                /** 获取真实曲线控件。 */
                TelemetryChart chart = Get<TelemetryChart>(form, "_chart");
                /** 刷新首个快照并确认已计算平均值。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 开启时应生成对应的均值数据。 */
                Assert(Get<TelemetrySnapshot>(form, "_snapshot").AveragePoints.Length > 0,
                    "dashboard captures average points when enabled");
                /** 按钮首次点击应关闭平均曲线。 */
                Invoke(selector, "OnClick", EventArgs.Empty);
                /** 主界面应同步关闭图表显示。 */
                Assert(!chart.ShowAverage && !selector.Accent, "dashboard toggle hides moving average");
                /** 关闭后重新刷新，避免继续计算未显示的曲线。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 关闭状态下快照不需要平均曲线数据。 */
                Assert(Get<TelemetrySnapshot>(form, "_snapshot").AveragePoints.Length == 0,
                    "dashboard skips average calculation when disabled");
                /** 第二次点击应重新开启平均曲线。 */
                Invoke(selector, "OnClick", EventArgs.Empty);
                /** 主界面和图表状态应保持一致。 */
                Assert(chart.ShowAverage && selector.Accent, "dashboard toggle restores moving average");
                /** 开启后即使没有新数据也必须重新计算曲线。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 新快照应再次包含有效平均点。 */
                Assert(Get<TelemetrySnapshot>(form, "_snapshot").AveragePoints.Length > 0,
                    "dashboard recomputes average immediately after enabling");
                /** 切换到电流后应按电流重新计算平均点。 */
                Invoke(form, "SelectChart", ChartMetric.Current);
                /** 触发切换后的首次刷新。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 合成样本的电流均为 2.5 安培。 */
                TelemetrySnapshot current = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 均值指标和数值必须同时匹配当前电流曲线。 */
                Assert(current.AverageMetric == ChartMetric.Current && current.AveragePoints.Length > 0 &&
                    Math.Abs(current.AveragePoints[current.AveragePoints.Length - 1].Value - 2.5) < 0.000001,
                    "dashboard recalculates moving average for the selected metric");
            }
        }

        /// <summary>统计图表绘图区内的紫色平均线像素。</summary>
        /// <param name="bitmap">图表实际绘制结果。</param>
        /// <returns>符合平均线颜色的像素数量。</returns>
        private static int CountAveragePixels(Bitmap bitmap)
        {
            /** 从零开始累计命中的像素。 */
            int count = 0;
            /** 只检查图表绘图区，排除上方图例。 */
            for (int y = 22; y < bitmap.Height - 35; y++)
            {
                /** 沿绘图区横向检查。 */
                for (int x = 64; x < bitmap.Width - 27; x++)
                {
                    /** 读取实际绘制的颜色。 */
                    Color pixel = bitmap.GetPixel(x, y);
                    /** 紫色线条的红、蓝分量均明显高于绿色。 */
                    if (pixel.R > 170 && pixel.B > 180 && pixel.B > pixel.G + 30) count++;
                }
            }
            /** 返回绘图区内的平均线像素数。 */
            return count;
        }

        /// <summary>检查高密度曲线的尖峰、均值及可选性能。</summary>
        /// <param name="checkPerformance">是否执行对当前电脑的绘制时间检查。</param>
        private static void CheckDenseChartRendering(bool checkPerformance)
        {
            /** 使用一分钟内连续变化的合成数据。 */
            DateTime start = DateTime.UtcNow.AddMinutes(-1);
            /** 每个接收时刻保存一对原始极值。 */
            ChartSample[] points = new ChartSample[2400];
            /** 每个接收时刻提供对应的移动平均值。 */
            AveragePoint[] averages = new AveragePoint[1200];
            /** 模拟每 50 毫秒接收一批包含高低值的样本。 */
            for (int index = 0; index < averages.Length; index++)
            {
                /** 生成该批样本的共同接收时间。 */
                DateTime time = start.AddMilliseconds(index * 50);
                /** 保留当前批次的最低电压。 */
                points[index * 2] = Sample(time, 4.98F);
                /** 保留当前批次的最高电压。 */
                points[index * 2 + 1] = Sample(time, 5.02F);
                /** 平均线位于两个极值中间。 */
                averages[index] = new AveragePoint(time, 5.0);
            }
            /** 使用与实际宽屏界面相近的绘图区域。 */
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(1480, 560), ShowAverage = true })
            /** 在内存位图上绘制，避免连接设备或显示测试窗口。 */
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
            {
                /** 将高密度原始曲线和平均线交给真实控件。 */
                chart.SetData(new TelemetrySnapshot
                {
                    StartUtc = start,
                    EndUtc = start.AddMinutes(1),
                    Points = points,
                    AveragePoints = averages,
                    AverageMetric = ChartMetric.Voltage
                });
                /** 首次绘制同时预热字体与图形资源。 */
                chart.DrawToBitmap(bitmap, chart.ClientRectangle);
                /** 曲线中部的高值必须在接近上边界的位置可见。 */
                Assert(HasTracePixels(bitmap, new Rectangle(755, 89, 10, 13)), "dense chart preserves high spikes");
                /** 曲线中部的低值必须在接近下边界的位置可见。 */
                Assert(HasTracePixels(bitmap, new Rectangle(755, 447, 10, 13)), "dense chart preserves low spikes");
                /** 紫色移动平均线仍应完整绘制。 */
                Assert(CountAveragePixels(bitmap) > 30, "dense chart preserves average line");
                /** 常规检查只验证显示效果，避免不同电脑性能影响结果。 */
                if (!checkPerformance) return;
                /** 多次绘制取最短时间，降低后台任务对单次结果的影响。 */
                double bestMilliseconds = Double.MaxValue;
                /** 连续测量三次实际绘制。 */
                for (int pass = 0; pass < 3; pass++)
                {
                    /** 记录本次完整绘制耗时。 */
                    Stopwatch watch = Stopwatch.StartNew();
                    /** 重绘包含尖峰和平均线的真实控件。 */
                    chart.DrawToBitmap(bitmap, chart.ClientRectangle);
                    /** 停止本轮计时。 */
                    watch.Stop();
                    /** 保存最短的单帧时间。 */
                    bestMilliseconds = Math.Min(bestMilliseconds, watch.Elapsed.TotalMilliseconds);
                }
                /** 显示本机的实测结果。 */
                Console.WriteLine("Dense chart: best of 3 paints = " + bestMilliseconds.ToString("F1") + " ms.");
                /** 避免高密度曲线单帧长时间占用界面线程。 */
                Assert(bestMilliseconds < 100, "dense chart paint should complete within 100 ms on this computer");
            }
        }

        /// <summary>检查指定区域是否存在电压曲线的高亮像素。</summary>
        /// <param name="bitmap">图表实际绘制结果。</param>
        /// <param name="area">需要检查的局部区域。</param>
        /// <returns>存在青色曲线像素时返回真。</returns>
        private static bool HasTracePixels(Bitmap bitmap, Rectangle area)
        {
            /** 逐行检查目标区域。 */
            for (int y = area.Top; y < area.Bottom; y++)
            {
                /** 逐列检查目标区域。 */
                for (int x = area.Left; x < area.Right; x++)
                {
                    /** 读取实际绘制颜色。 */
                    Color pixel = bitmap.GetPixel(x, y);
                    /** 排除暗色网格、渐变背景和紫色平均线。 */
                    if (pixel.R < 150 && pixel.G > 150 && pixel.B > 140) return true;
                }
            }
            /** 未找到曲线像素。 */
            return false;
        }

        /// <summary>检查数分钟采样后的历史曲线、尖峰、平均值和选区统计。</summary>
        private static void CheckLongHistory()
        {
            /** 使用固定的整秒起点，方便核对时间窗口边界。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 创建独立缓冲区，不连接真实设备。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 记录构造和读取长时间历史的耗时。 */
            Stopwatch watch = Stopwatch.StartNew();
            /** 模拟六分钟、每秒一千条的设备数据。 */
            for (int second = 0; second < 360; second++)
            {
                /** 每秒分配一批样本，避免测试本身占用大量内存。 */
                ChartSample[] batch = new ChartSample[1000];
                /** 每条样本使用独立的毫秒接收时间。 */
                for (int index = 0; index < batch.Length; index++)
                {
                    /** 构造该样本在整个测量中的位置。 */
                    int sampleIndex = second * batch.Length + index;
                    /** 在一分钟以前放置电压尖峰。 */
                    float voltage = sampleIndex == 11000 ? 29F : 5F;
                    /** 在一分钟以前放置电流谷值。 */
                    float current = sampleIndex == 120000 ? -3F : 0.5F;
                    /** 在一分钟以前放置功率尖峰。 */
                    float power = sampleIndex == 220000 ? 60F : 2.5F;
                    /** 写入各指标相互独立的有效样本。 */
                    batch[index] = new ChartSample(epoch.AddMilliseconds(sampleIndex),
                        voltage, current, power, 0, 0, 0, 0, 0);
                }
                /** 将整批数据交给实际接收缓冲区。 */
                buffer.Append(batch);
            }
            /** 使用接近截图中的五点八二分钟窗口。 */
            DateTime end = epoch.AddMinutes(6);
            /** 为曲线指定足够的像素预算。 */
            long window = TimeSpan.FromSeconds(349.2).Ticks;
            /** 提取电压曲线及其一秒移动均值。 */
            TelemetrySnapshot voltageView = buffer.Capture(end, window, ChartMetric.Voltage, 1600);
            /** 最早可见的历史应出现在窗口左端附近。 */
            Assert(voltageView.Points.Any(point => point.TimeUtc <= epoch.AddSeconds(12)),
                "long window retains samples from more than five minutes ago");
            /** 曲线及均值均应保持时间顺序和绘图点数限制。 */
            Assert(voltageView.Points.Length <= 1600 && voltageView.AveragePoints.Length <= 1600 &&
                voltageView.Points.Zip(voltageView.Points.Skip(1), (first, last) => first.TimeUtc <= last.TimeUtc).All(value => value) &&
                voltageView.AveragePoints.Zip(voltageView.AveragePoints.Skip(1),
                    (first, last) => first.TimeUtc <= last.TimeUtc).All(value => value),
                "long history stays ordered and within drawing budgets");
            /** 原始历史中的电压尖峰必须保留。 */
            Assert(voltageView.Points.Any(point => point.Voltage == 29F),
                "long window preserves old voltage spikes");
            /** 最近样本仍然需要出现在曲线末端。 */
            Assert(voltageView.Points[voltageView.Points.Length - 1].TimeUtc == epoch.AddMilliseconds(359999),
                "long window includes latest sample");
            /** 旧时间段的平均线必须来自完整的一秒原始样本。 */
            Assert(voltageView.AveragePoints.Any(point => point.TimeUtc >= epoch.AddSeconds(11) &&
                point.TimeUtc < epoch.AddSeconds(12) && Math.Abs(point.Value - 5.024) < 0.000001),
                "long window preserves old moving averages calculated from raw samples");
            /** 关闭平均线时只生成原始历史曲线。 */
            TelemetrySnapshot withoutAverage = buffer.Capture(end, window, ChartMetric.Voltage, 1600, false);
            /** 平均线关闭后不应继续输出绘图点。 */
            Assert(withoutAverage.Points.Length > 0 && withoutAverage.AveragePoints.Length == 0,
                "long history skips average output when hidden");
            /** 切换指标时仍需保留相应指标的历史尖峰。 */
            TelemetrySnapshot currentView = buffer.Capture(end, window, ChartMetric.Current, 1600);
            /** 电流曲线应包含两分钟前的负向尖峰。 */
            Assert(currentView.Points.Any(point => point.Current == -3F),
                "long window preserves old current spikes");
            /** 功率曲线也应使用自己的历史极值。 */
            TelemetrySnapshot powerView = buffer.Capture(end, window, ChartMetric.Power, 1600);
            /** 检查功率历史中的正向尖峰。 */
            Assert(powerView.Points.Any(point => point.Power == 60F),
                "long window preserves old power spikes");
            /** 选择完整的一秒历史并核对原始样本统计。 */
            RangeStatistics range = buffer.CalculateRangeStatistics(epoch.AddSeconds(11),
                epoch.AddMilliseconds(11999), ChartMetric.Voltage);
            /** 样本数、平均值及极值均应来自实际接收的数据。 */
            Assert(range.Count == 1000 && Math.Abs(range.Average - 5.024) < 0.000001 &&
                range.Minimum == 5F && range.Maximum == 29F && !range.IsApproximate,
                "old range retains raw sample statistics");
            /** 较旧的一秒分段被选区边界切开时，统计必须标明近似。 */
            RangeStatistics partial = buffer.CalculateRangeStatistics(epoch.AddMilliseconds(11100),
                epoch.AddMilliseconds(11200), ChartMetric.Voltage);
            /** 完整分段包含选区以外的样本，不能作为精确结果展示。 */
            Assert(partial.IsApproximate, "partial old second is marked approximate");
            /** 将窗口延长到测量开始之前。 */
            TelemetrySnapshot beforeStart = buffer.Capture(end, TimeSpan.FromMinutes(7).Ticks,
                ChartMetric.Voltage, 1600);
            /** 没有采集的数据必须留空，不能拉伸曲线填满窗口。 */
            Assert(beforeStart.StartUtc == epoch.AddMinutes(-1) &&
                beforeStart.Points[0].TimeUtc == epoch, "time before the first sample stays empty");
            /** 在真实图表控件中核对曲线覆盖的横向范围。 */
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(900, 400), ShowAverage = false })
            /** 使用内存位图检查，不显示测试窗口。 */
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
            {
                /** 显示包含测量前空白的七分钟窗口。 */
                chart.SetData(beforeStart);
                /** 执行与主界面相同的实际绘制。 */
                chart.DrawToBitmap(bitmap, chart.ClientRectangle);
                /** 测量开始前的第一段横向区域不能出现曲线。 */
                Assert(!HasTracePixels(bitmap, new Rectangle(90, 30, 50, 330)),
                    "chart leaves the time before measurement blank");
                /** 测量开始后及窗口中部都应绘制真实历史。 */
                Assert(HasTracePixels(bitmap, new Rectangle(220, 30, 20, 330)) &&
                    HasTracePixels(bitmap, new Rectangle(500, 30, 20, 330)),
                    "long history visibly fills the collected time range");
            }
            /** 同一接收时间跨多次调用时，均值仍应按完整批次计算。 */
            TelemetryBuffer grouped = new TelemetryBuffer();
            /** 准备早期样本以触发超过一分钟的历史窗口。 */
            grouped.Append(new ChartSample[] { Sample(epoch, 1) });
            /** 第一批与下一批共享同一个接收时刻。 */
            grouped.Append(new ChartSample[] { Sample(epoch.AddSeconds(100), 2), Sample(epoch.AddSeconds(100), 4) });
            /** 后续调用继续补全同一个接收批次。 */
            grouped.Append(new ChartSample[] { Sample(epoch.AddSeconds(100), 6), Sample(epoch.AddSeconds(100), 8) });
            /** 半秒后的样本需要纳入上一批原始数据。 */
            grouped.Append(new ChartSample[] { Sample(epoch.AddMilliseconds(100500), 10) });
            /** 恰好一秒以前的四个样本应从移动窗口移除。 */
            grouped.Append(new ChartSample[] { Sample(epoch.AddSeconds(101), 30) });
            /** 从长窗口读取全部接收批次的移动均值。 */
            TelemetrySnapshot groupedView = grouped.Capture(epoch.AddSeconds(102),
                TimeSpan.FromMinutes(2).Ticks, ChartMetric.Voltage, 1000);
            /** 相同时间的四个样本只产生一个平均点。 */
            Assert(groupedView.AveragePoints.Count(point => point.TimeUtc == epoch.AddSeconds(100)) == 1 &&
                groupedView.AveragePoints.Any(point => point.TimeUtc == epoch.AddSeconds(100) && point.Value == 5),
                "history moving average combines matching timestamps across batches");
            /** 后续平均值应正确排除恰好一秒以前的数据。 */
            Assert(groupedView.AveragePoints.Any(point => point.TimeUtc == epoch.AddMilliseconds(100500) &&
                point.Value == 6) && groupedView.AveragePoints.Any(point =>
                point.TimeUtc == epoch.AddSeconds(101) && point.Value == 20),
                "history moving average respects the one-second cutoff");
            /** 并发回调顺序颠倒时仍应保留全部数据并维持时间顺序。 */
            TelemetryBuffer reordered = new TelemetryBuffer();
            /** 模拟较晚时间的批次先进入缓冲。 */
            reordered.Append(new ChartSample[] { Sample(epoch.AddSeconds(2), 1) });
            /** 模拟较早时间的批次随后进入缓冲。 */
            reordered.Append(new ChartSample[] { Sample(epoch.AddSeconds(1), 9) });
            /** 从长窗口查看两条真实样本。 */
            TelemetrySnapshot reorderedView = reordered.Capture(epoch.AddSeconds(70),
                TimeSpan.FromMinutes(2).Ticks, ChartMetric.Voltage, 100);
            /** 数据应维持顺序并保留后到批次的极值。 */
            Assert(reorderedView.Total == 2 && reorderedView.Points.Any(point => point.Voltage == 9) &&
                reorderedView.Points.All(point => point.TimeUtc == epoch.AddSeconds(2)),
                "out-of-order callbacks retain samples without corrupting history ordering");
            /** 通过真实主界面的滚轮和刷新路径验证长时间窗口。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                /** 停止后台刷新，由测试显式触发界面更新。 */
                Get<System.Windows.Forms.Timer>(form, "_clockTimer").Stop();
                /** 构造从六分钟前持续到现在的合成数据。 */
                DateTime liveStart = DateTime.UtcNow.AddMinutes(-6);
                /** 使用独立缓冲区避免连接任何真实设备。 */
                TelemetryBuffer liveBuffer = new TelemetryBuffer();
                /** 每秒写入一个样本并保留早期尖峰。 */
                for (int second = 0; second <= 360; second++)
                    liveBuffer.Append(new ChartSample[] { Sample(liveStart.AddSeconds(second), second == 10 ? 25 : 5) });
                /** 将合成数据交给真实主界面。 */
                Set(form, "_buffer", liveBuffer);
                /** 获取已经连接滚轮事件的真实图表。 */
                TelemetryChart chart = Get<TelemetryChart>(form, "_chart");
                /** 向上滚动足够多次，选择超过六分钟的窗口。 */
                Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 12 * 120));
                /** 触发主界面的实际数据刷新。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 获取刷新后交给图表的真实快照。 */
                TelemetrySnapshot liveView = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 滚轮选择的窗口应包含早期样本和尖峰。 */
                Assert(Get<long>(form, "_windowTicks") > TimeSpan.FromMinutes(6).Ticks &&
                    liveView.Points[0].TimeUtc == liveStart && liveView.Points.Any(point => point.Voltage == 25),
                    "dashboard mouse wheel displays the collected long history");
                /** 选区操作也应从同一份会话历史读取统计。 */
                Invoke(form, "OnChartRangeSelected", liveStart, liveStart.AddSeconds(20), ChartMetric.Voltage);
                /** 完整历史分段提供准确的原始样本统计。 */
                Assert(chart.SelectedStatistics.Count == 21 && chart.SelectedStatistics.Maximum == 25 &&
                    !chart.SelectedStatistics.IsApproximate, "dashboard selects exact complete historical segments");
            }
            /** 记录长时间采集及曲线生成的总耗时。 */
            watch.Stop();
            /** 显示本机的合成数据检查耗时。 */
            Console.WriteLine("Long history: 360,000 samples and three metrics in " +
                watch.ElapsedMilliseconds + " ms.");
            /** 继续检查多层合并后的长期历史和刷新成本。 */
            CheckCompactedHistory(epoch);
        }

        /// <summary>检查多层压缩后的历史范围、统计精度和绘图耗时。</summary>
        /// <param name="epoch">合成样本的起始时间。</param>
        private static void CheckCompactedHistory(DateTime epoch)
        {
            /** 清理无关对象后记录检查开始时的托管内存。 */
            long memoryBefore = GC.GetTotalMemory(true);
            /** 创建独立缓冲区模拟四十八小时的测量。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 一秒一条数据即可覆盖长期历史的全部时间分段。 */
            const int seconds = 48 * 60 * 60;
            /** 在较早的历史中放置一个独立尖峰。 */
            for (int second = 0; second < seconds; second++)
            {
                /** 样本只使用内存中的合成数据。 */
                float value = second == 100 ? 77F : 5F;
                /** 模拟每秒接收到一个新的有效样本。 */
                buffer.Append(new ChartSample[] { Sample(epoch.AddSeconds(second), value) });
            }
            /** 检查历史确实进入多个压缩层。 */
            System.Collections.Generic.List<System.Collections.Generic.Queue<HistoryBucket>> levels =
                Get<System.Collections.Generic.List<System.Collections.Generic.Queue<HistoryBucket>>>(buffer, "_history");
            /** 每个层级都必须受到固定容量约束。 */
            Assert(levels.Count > 2 && levels.All(level => level.Count <= TelemetryBuffer.HistoryLevelCapacity),
                "long-running history uses bounded hierarchical levels");
            /** 使用完整测量时间生成长窗口曲线。 */
            DateTime end = epoch.AddSeconds(seconds);
            /** 记录连续刷新历史曲线的本机耗时。 */
            Stopwatch watch = Stopwatch.StartNew();
            /** 重复刷新以覆盖接近实际的显示更新次数。 */
            TelemetrySnapshot view = null;
            /** 保持显示点预算与宽屏界面接近。 */
            for (int iteration = 0; iteration < 20; iteration++)
                view = buffer.Capture(end, TimeSpan.FromHours(48).Ticks, ChartMetric.Voltage, 2400);
            /** 停止记录曲线提取耗时。 */
            watch.Stop();
            /** 历史压缩后仍应保留测量的首尾。 */
            Assert(view.Points[0].TimeUtc == epoch &&
                view.Points[view.Points.Length - 1].TimeUtc == epoch.AddSeconds(seconds - 1),
                "compacted history retains the full session");
            /** 任意一级合并都不能抹掉早期尖峰。 */
            Assert(view.Points.Any(point => point.Voltage == 77F),
                "compacted history preserves early spikes");
            /** 多层合并同样不能抹掉按原始样本计算的平均尖峰。 */
            Assert(view.AveragePoints.Any(point => point.Value == 77),
                "compacted history preserves early moving-average extrema");
            /** 长时间历史曲线及均值仍受绘图预算约束。 */
            Assert(view.Points.Length <= 2400 && view.AveragePoints.Length <= 2400,
                "compacted history respects drawing budgets");
            /** 完整覆盖历史分段时统计应与全部原始样本一致。 */
            RangeStatistics complete = buffer.CalculateRangeStatistics(epoch, end, ChartMetric.Voltage);
            /** 全部样本数量、平均值和最大值都必须准确。 */
            Assert(!complete.IsApproximate && complete.Count == seconds && complete.Maximum == 77F &&
                Math.Abs(complete.Average - (5.0 * seconds + 72) / seconds) < 0.000001,
                "complete compacted segments retain exact raw statistics");
            /** 选区切过较早的压缩分段时必须告知边界近似。 */
            RangeStatistics partial = buffer.CalculateRangeStatistics(epoch.AddMilliseconds(1250),
                epoch.AddMilliseconds(2750), ChartMetric.Voltage);
            /** 不得把包含完整压缩分段的结果伪装成精确选区。 */
            Assert(partial.IsApproximate && partial.Count > 1,
                "partial compacted history is explicitly marked approximate");
            /** 最近原始缓冲内的局部选区仍可精确统计。 */
            RangeStatistics recent = buffer.CalculateRangeStatistics(end.AddMilliseconds(-3500),
                end.AddMilliseconds(-500), ChartMetric.Voltage);
            /** 选区应仅包含最后三个真实样本。 */
            Assert(!recent.IsApproximate && recent.Count == 3 && recent.Average == 5,
                "recent partial range remains exact");
            /** 回收临时样本后测量模拟历史保留的托管内存变化。 */
            long memoryAfter = GC.GetTotalMemory(true);
            /** 显示二十次长历史快照的本机耗时。 */
            Console.WriteLine("Compacted 48-hour history: 20 captures in " + watch.ElapsedMilliseconds +
                " ms; retained managed memory change " + ((memoryAfter - memoryBefore) / 1024 / 1024) + " MB.");
            /** 确保本次内存测量期间历史缓冲仍处于活动状态。 */
            GC.KeepAlive(buffer);
        }

        /// <summary>读取选区统计中可用的设备累计差值。</summary>
        /// <param name="statistics">需要检查的实际选区统计。</param>
        /// <param name="propertyName">累计电量或能量属性名称。</param>
        /// <returns>累计差值，数据不足或不可靠时为空。</returns>
        private static double? ReadRangeCounter(RangeStatistics statistics, string propertyName)
        {
            /** 通过公开结果检查选区是否提供累计统计。 */
            System.Reflection.PropertyInfo property = typeof(RangeStatistics).GetProperty(propertyName);
            /** 缺少累计结果时明确指出未实现的功能。 */
            Assert(property != null, "selected range exposes " + propertyName);
            /** 返回选区实际计算得到的可空数值。 */
            return (double?)property.GetValue(statistics, null);
        }

        /// <summary>使用合成读数检查选区电量和能量的计算及可靠性。</summary>
        private static void CheckRangeCounterTotals()
        {
            /** 使用固定时间便于核对选区边界。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 创建独立缓冲区保存连续累计读数。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 添加选区两侧及内部的电量、能量读数。 */
            buffer.Append(new ChartSample[]
            {
                new ChartSample(epoch, 5, 1, 5, 0.01F, 0.02F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 5, 1, 5, 0.02F, 0.025F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(2), 5, 1, 5, 0.05F, 0.035F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(3), 5, 1, 5, 0.09F, 0.055F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(4), 5, 1, 5, 0.10F, 0.06F, 0, 0, 0)
            });
            /** 选区的电量与能量只使用内部首尾读数的差值。 */
            RangeStatistics range = buffer.CalculateRangeStatistics(epoch.AddSeconds(1), epoch.AddSeconds(3), ChartMetric.Voltage);
            /** 三个样本的累计电量应为三十毫安时。 */
            Assert(Math.Abs(ReadRangeCounter(range, "ChargeAh").Value - 0.03) < 0.0000001,
                "selected charge excludes samples outside the range");
            /** 三个样本的累计能量应为七十毫瓦时。 */
            Assert(Math.Abs(ReadRangeCounter(range, "EnergyWh").Value - 0.07) < 0.0000001,
                "selected energy excludes samples outside the range");
            /** 单点无法得到区间累计差值。 */
            RangeStatistics single = buffer.CalculateRangeStatistics(epoch.AddSeconds(2), epoch.AddSeconds(2), ChartMetric.Current);
            /** 单点电量和能量均应标记为不可用。 */
            Assert(!ReadRangeCounter(single, "ChargeAh").HasValue && !ReadRangeCounter(single, "EnergyWh").HasValue,
                "a single sample cannot establish interval totals");
            /** 无样本选区同样不应显示零电量。 */
            RangeStatistics empty = buffer.CalculateRangeStatistics(epoch.AddMilliseconds(4500), epoch.AddSeconds(5), ChartMetric.Power);
            /** 空选区没有可计算的电量和能量。 */
            Assert(!ReadRangeCounter(empty, "ChargeAh").HasValue && !ReadRangeCounter(empty, "EnergyWh").HasValue,
                "an empty selection has no interval totals");

            /** 构造只有电量读数无效的连续数据。 */
            TelemetryBuffer invalid = new TelemetryBuffer();
            /** 中间无效值不能被首尾看似正常的读数掩盖。 */
            invalid.Append(new ChartSample[]
            {
                new ChartSample(epoch, 5, 1, 5, 0.01F, 0.02F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 5, 1, 5, 0.02F, Single.NaN, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(2), 5, 1, 5, 0.03F, 0.04F, 0, 0, 0)
            });
            /** 分别检查两个累计量的有效性。 */
            RangeStatistics invalidRange = invalid.CalculateRangeStatistics(epoch, epoch.AddSeconds(2), ChartMetric.Voltage);
            /** 电量异常不能污染仍然有效的能量结果。 */
            Assert(!ReadRangeCounter(invalidRange, "ChargeAh").HasValue &&
                Math.Abs(ReadRangeCounter(invalidRange, "EnergyWh").Value - 0.02) < 0.0000001,
                "invalid charge does not hide a valid energy total");

            /** 构造电量和能量在选区中间清零后又增长的数据。 */
            TelemetryBuffer reset = new TelemetryBuffer();
            /** 清零后的末值超过起值，不能只比较首尾大小。 */
            reset.Append(new ChartSample[]
            {
                new ChartSample(epoch, 5, 1, 5, 0.05F, 0.05F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 5, 1, 5, 0.10F, 0.10F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(2), 5, 1, 5, 0.01F, 0.01F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(3), 5, 1, 5, 0.20F, 0.20F, 0, 0, 0)
            });
            /** 跨越清零的累计结果无法可靠计算。 */
            RangeStatistics resetRange = reset.CalculateRangeStatistics(epoch, epoch.AddSeconds(3), ChartMetric.Current);
            /** 即使末值大于首值，也不能展示错误的累计差值。 */
            Assert(!ReadRangeCounter(resetRange, "ChargeAh").HasValue && !ReadRangeCounter(resetRange, "EnergyWh").HasValue,
                "a counter reset is detected even when the last reading rebounds");
            /** 只选择清零后的读数仍可正常计算。 */
            RangeStatistics afterReset = reset.CalculateRangeStatistics(epoch.AddSeconds(2), epoch.AddSeconds(3), ChartMetric.Current);
            /** 清零后的独立区间应恢复有效。 */
            Assert(Math.Abs(ReadRangeCounter(afterReset, "ChargeAh").Value - 0.19) < 0.0000001,
                "a range entirely after reset has a valid total");

            /** 构造一段跨越近期原始数据与压缩历史的连续测量。 */
            TelemetryBuffer historical = new TelemetryBuffer();
            /** 每秒一个样本使两端的累计差值可以独立核算。 */
            for (int second = 0; second <= 70; second++)
            {
                /** 根据时间生成持续增长的设备累计读数。 */
                historical.Append(new ChartSample[] { new ChartSample(epoch.AddSeconds(second), 5, 1, 5,
                    second * 0.001F, second * 0.002F, 0, 0, 0) });
            }
            /** 选区跨越已经压缩和仍保留原始样本的历史。 */
            RangeStatistics acrossHistory = historical.CalculateRangeStatistics(epoch.AddSeconds(5), epoch.AddSeconds(65), ChartMetric.Power);
            /** 完整历史分段和近期样本应共同得到准确差值。 */
            Assert(!acrossHistory.IsApproximate &&
                Math.Abs(ReadRangeCounter(acrossHistory, "ChargeAh").Value - 0.12) < 0.0000001 &&
                Math.Abs(ReadRangeCounter(acrossHistory, "EnergyWh").Value - 0.06) < 0.0000001,
                "counter totals remain continuous across compressed and raw history");

            /** 将同一秒内的清零操作及无效值放入较早历史。 */
            TelemetryBuffer marked = new TelemetryBuffer();
            /** 清零前的样本作为历史分段起点。 */
            marked.Append(new ChartSample[] { new ChartSample(epoch.AddMilliseconds(100),
                5, 1, 5, 0.01F, 0.01F, 0, 0, 0) });
            /** 模拟程序发出清零命令，即使下一个读数看起来仍然增长。 */
            System.Reflection.MethodInfo markReset = typeof(TelemetryBuffer).GetMethod("MarkCounterReset");
            /** 程序必须能够记录已知的设备清零操作。 */
            Assert(markReset != null, "known counter resets can be recorded");
            /** 在两个相同历史分段的样本之间记录清零。 */
            markReset.Invoke(marked, null);
            /** 清零后的读数超过之前的读数，验证不能单靠大小比较。 */
            marked.Append(new ChartSample[] { new ChartSample(epoch.AddMilliseconds(800),
                5, 1, 5, 0.02F, 0.02F, 0, 0, 0) });
            /** 连续写入足够多的秒级样本，使旧分段经过多级合并。 */
            for (int second = 1; second <= 2200; second++)
            {
                /** 后续数据保持单调递增。 */
                marked.Append(new ChartSample[] { new ChartSample(epoch.AddSeconds(second), 5, 1, 5,
                    0.02F + second * 0.001F, 0.02F + second * 0.001F, 0, 0, 0) });
            }
            /** 包含已知清零的压缩历史不能展示可靠累计值。 */
            RangeStatistics markedRange = marked.CalculateRangeStatistics(epoch, epoch.AddSeconds(10), ChartMetric.Voltage);
            /** 即使较早历史经过多次合并，清零标记仍必须保留。 */
            Assert(!ReadRangeCounter(markedRange, "ChargeAh").HasValue && !ReadRangeCounter(markedRange, "EnergyWh").HasValue,
                "known resets survive compression inside a historical bucket");
            /** 边界切过已压缩分段时必须标明结果包含整个边界段。 */
            RangeStatistics approximate = marked.CalculateRangeStatistics(epoch.AddMilliseconds(200),
                epoch.AddMilliseconds(600), ChartMetric.Voltage);
            /** 未命中真实边界样本时不能把分段统计称为精确选区。 */
            Assert(approximate.IsApproximate && !ReadRangeCounter(approximate, "ChargeAh").HasValue,
                "partial compressed buckets report approximate boundaries and preserved resets");
            /** 只选择清零后的完整历史仍可恢复累计统计。 */
            RangeStatistics markedAfter = marked.CalculateRangeStatistics(epoch.AddSeconds(100), epoch.AddSeconds(150), ChartMetric.Voltage);
            /** 清零之后的正常读数能够计算可靠差值。 */
            Assert(ReadRangeCounter(markedAfter, "ChargeAh").HasValue,
                "historical ranges after a known reset remain usable");

            /** 构造同一历史分段中出现无效值和读数回退的数据。 */
            TelemetryBuffer oldInvalid = new TelemetryBuffer();
            /** 两项累计值分别在中间出现无效值和未通知的清零。 */
            oldInvalid.Append(new ChartSample[]
            {
                new ChartSample(epoch.AddMilliseconds(100), 5, 1, 5, 0.10F, 0.10F, 0, 0, 0),
                new ChartSample(epoch.AddMilliseconds(300), 5, 1, 5, Single.PositiveInfinity, 0.01F, 0, 0, 0),
                new ChartSample(epoch.AddMilliseconds(800), 5, 1, 5, 0.20F, 0.20F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(100), 5, 1, 5, 0.30F, 0.30F, 0, 0, 0)
            });
            /** 原始样本被淘汰后继续查询完整历史分段。 */
            RangeStatistics oldInvalidRange = oldInvalid.CalculateRangeStatistics(epoch, epoch.AddSeconds(1), ChartMetric.Voltage);
            /** 历史分段不得丢失内部无效值或清零的记录。 */
            Assert(!ReadRangeCounter(oldInvalidRange, "ChargeAh").HasValue &&
                !ReadRangeCounter(oldInvalidRange, "EnergyWh").HasValue,
                "compressed history retains internal invalid values and unannounced resets");

            /** 同一接收时刻可能包含多条位于清零前后的样本。 */
            TelemetryBuffer groupedReset = new TelemetryBuffer();
            /** 写入清零前的一条样本。 */
            groupedReset.Append(new ChartSample[] { new ChartSample(epoch, 5, 1, 5, 0.01F, 0.01F, 0, 0, 0) });
            /** 明确标记设备清零。 */
            markReset.Invoke(groupedReset, null);
            /** 使用相同时间戳写入清零后看似正常的累计读数。 */
            groupedReset.Append(new ChartSample[] { new ChartSample(epoch, 5, 1, 5, 0.02F, 0.02F, 0, 0, 0) });
            /** 两个时间戳相同的原始样本仍然跨越了清零。 */
            RangeStatistics groupedRange = groupedReset.CalculateRangeStatistics(epoch, epoch, ChartMetric.Voltage);
            /** 不能因接收时间相同而忽略清零标记。 */
            Assert(groupedRange.Count == 2 && !ReadRangeCounter(groupedRange, "ChargeAh").HasValue,
                "known resets are retained between samples sharing a timestamp");
        }

        /// <summary>通过真实曲线控件检查选区累计信息的展示。</summary>
        private static void CheckRangeCounterPresentation()
        {
            /** 构造适用于紧凑窗口的固定数据。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 使用独立缓冲区保存选区读数。 */
            TelemetryBuffer buffer = new TelemetryBuffer();
            /** 创建两端之外各有一个样本的时间序列。 */
            ChartSample[] samples = new ChartSample[]
            {
                new ChartSample(epoch, 5, 1, 5, 0.01F, 0.02F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(1), 5, 1, 5, 0.02F, 0.025F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(2), 6, 1, 5, 0.05F, 0.035F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(3), 7, 1, 5, 0.09F, 0.055F, 0, 0, 0),
                new ChartSample(epoch.AddSeconds(4), 5, 1, 5, 0.10F, 0.06F, 0, 0, 0)
            };
            /** 将合成数据交给真实选区计算。 */
            buffer.Append(samples);
            /** 在小图表上模拟用户拖动鼠标选择时间范围。 */
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(360, 220), ShowAverage = false })
            {
                /** 图表和统计共用同一组数据。 */
                chart.SetData(new TelemetrySnapshot { StartUtc = epoch, EndUtc = epoch.AddSeconds(4), Points = samples });
                /** 用户松开鼠标后使用真实缓冲区计算统计。 */
                chart.RangeSelected += delegate(DateTime first, DateTime last, ChartMetric metric)
                {
                    /** 将实际选区结果交给图表显示。 */
                    chart.SetRangeStatistics(buffer.CalculateRangeStatistics(first, last, metric));
                };
                /** 在绘图区靠近起点的位置按下鼠标。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 70, 100, 0));
                /** 拖到绘图区靠近终点的位置。 */
                Invoke(chart, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 325, 100, 0));
                /** 释放鼠标并显示统计。 */
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 325, 100, 0));
                /** 辅助说明与屏幕中的统计内容应一致。 */
                string description = chart.AccessibleDescription ?? String.Empty;
                /** 选区应同时给出电量、能量、时长及原有统计。 */
                Assert(description.Contains("电量 30.000 mAh") && description.Contains("能量 70.000 mWh") &&
                    description.Contains("时长") && description.Contains("平均") &&
                    description.Contains("最大") && description.Contains("最小"),
                    "selection presents duration, charge, energy, average and extrema");
                /** 渲染小图表并检查鼠标提示不会遮挡选区信息。 */
                using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
                /** 再绘制一张没有鼠标提示的图表。 */
                using (Bitmap withoutCursor = new Bitmap(chart.Width, chart.Height))
                {
                    /** 将实际图表绘制到测试图像。 */
                    chart.DrawToBitmap(bitmap, chart.ClientRectangle);
                    /** 保存图片供检查紧凑窗口时查看。 */
                    bitmap.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selection-counters.png"));
                    /** 移出鼠标以隐藏原来的读数提示。 */
                    Invoke(chart, "OnMouseLeave", EventArgs.Empty);
                    /** 重新绘制同一选区。 */
                    chart.DrawToBitmap(withoutCursor, chart.ClientRectangle);
                    /** 比较选区面板第一行的内部区域。 */
                    Rectangle header = new Rectangle(85, 35, 225, 13);
                    /** 分别提取带鼠标和不带鼠标的面板文字。 */
                    using (Bitmap withHeader = bitmap.Clone(header, bitmap.PixelFormat))
                    /** 提取没有鼠标提示的对应区域。 */
                    using (Bitmap withoutHeader = withoutCursor.Clone(header, withoutCursor.PixelFormat))
                    {
                        /** 鼠标提示不能覆盖已经显示的选区文字。 */
                        Assert(CountDifferentPixels(withHeader, withoutHeader) == 0,
                            "cursor tooltip does not cover selected range information");
                    }
                }
                /** 将实时窗口移动到选区之后并模拟没有可见曲线的数据。 */
                chart.SetData(new TelemetrySnapshot { StartUtc = epoch.AddSeconds(20), EndUtc = epoch.AddSeconds(24),
                    Points = new ChartSample[0], Latest = samples[samples.Length - 1] });
                /** 比较保留选区和清除选区时的空窗口画面。 */
                using (Bitmap retained = new Bitmap(chart.Width, chart.Height))
                /** 创建清除选区后的对照画面。 */
                using (Bitmap cleared = new Bitmap(chart.Width, chart.Height))
                {
                    /** 绘制移出窗口后保留的统计面板。 */
                    chart.DrawToBitmap(retained, chart.ClientRectangle);
                    /** 清除选区并绘制同一时间窗口。 */
                    chart.ClearSelection();
                    /** 绘制没有选区统计的对照画面。 */
                    chart.DrawToBitmap(cleared, chart.ClientRectangle);
                    /** 选区离开窗口后统计仍应可见，直到用户主动清除。 */
                    Assert(CountDifferentPixels(retained, cleared) > 30,
                        "selected statistics remain visible after the live window moves past them");
                }
                /** 不再暴露过期的选区结果。 */
                Assert(String.IsNullOrEmpty(chart.AccessibleDescription), "clearing a selection removes its accessible statistics");
                /** 单点选区应明确提示累计数据不足。 */
                chart.SetRangeStatistics(buffer.CalculateRangeStatistics(epoch.AddSeconds(2), epoch.AddSeconds(2), ChartMetric.Voltage));
                /** 单点不能显示确定的电量或能量。 */
                Assert(chart.AccessibleDescription.Contains("数据不足") && chart.AccessibleDescription.Contains("电量 —") &&
                    chart.AccessibleDescription.Contains("能量 —"), "single-sample selection reports insufficient counter data");
                /** 无样本选区应提示没有数据。 */
                chart.SetRangeStatistics(buffer.CalculateRangeStatistics(epoch.AddSeconds(10), epoch.AddSeconds(11), ChartMetric.Voltage));
                /** 空选区不应显示虚构的累计值。 */
                Assert(chart.AccessibleDescription.Contains("无数据") && chart.AccessibleDescription.Contains("电量 —"),
                    "empty selection reports that there are no samples");
                /** 构造只有电量出现回退的选区。 */
                TelemetryBuffer invalid = new TelemetryBuffer();
                /** 能量保持有效增长，以检查两个值独立显示。 */
                invalid.Append(new ChartSample[]
                {
                    new ChartSample(epoch, 5, 1, 5, 0.01F, 0.02F, 0, 0, 0),
                    new ChartSample(epoch.AddSeconds(1), 5, 1, 5, 0.02F, 0.01F, 0, 0, 0)
                });
                /** 显示包含回退读数的选区统计。 */
                chart.SetRangeStatistics(invalid.CalculateRangeStatistics(epoch, epoch.AddSeconds(1), ChartMetric.Voltage));
                /** 不可靠的电量与仍有效的能量应分别展示。 */
                Assert(chart.AccessibleDescription.Contains("电量 不可用") && chart.AccessibleDescription.Contains("能量 10.000 mWh"),
                    "a reset counter is unavailable without hiding the other valid total");
            }
        }

        private static void CheckBuffer()
        {
            DateTime epoch = DateTime.UtcNow.AddSeconds(-100);
            TelemetryBuffer buffer = new TelemetryBuffer();
            Assert(buffer.Capture(epoch, 30L * TimeSpan.TicksPerSecond, ChartMetric.Voltage, 300).Latest == null, "empty state");
            ChartSample[] raw = new ChartSample[100000];
            for (int i = 0; i < raw.Length; i++) raw[i] = Sample(epoch.AddMilliseconds(i), i == 500 ? 99 : i == 90000 ? 75 : i == 90500 ? -7 : 20);
            Stopwatch watch = Stopwatch.StartNew();
            buffer.Append(raw);
            TelemetrySnapshot view = buffer.Capture(raw[raw.Length - 1].TimeUtc, 60L * TimeSpan.TicksPerSecond, ChartMetric.Voltage, 300);
            watch.Stop();
            Assert(view.Total == raw.Length, "all valid samples counted");
            Assert(view.Points.Length <= 300, "drawing budget bounded");
            Assert(view.Points.Any(p => p.Voltage == 75) && view.Points.Any(p => p.Voltage == -7), "positive and negative spikes preserved");
            Assert(view.PeakV == 99, "session peak uses raw data outside visible window");
            Assert(view.Points.All(p => p.TimeUtc >= view.StartUtc), "time window enforced");
            Assert(Object.ReferenceEquals(view.Latest, raw[raw.Length - 1]), "latest sample retained");
            for (int i = 1; i < view.Points.Length; i++) Assert(view.Points[i - 1].TimeUtc <= view.Points[i].TimeUtc, "time order");
            buffer.ResetPeaks();
            Assert(buffer.Capture(view.EndUtc, 10L * TimeSpan.TicksPerSecond, ChartMetric.Voltage, 200).PeakV == 20, "peak reset");
            buffer.Append(new ChartSample[] { Sample(view.EndUtc, Single.NaN), Sample(view.EndUtc, Single.PositiveInfinity) });
            TelemetrySnapshot invalid = buffer.Capture(view.EndUtc, 10L * TimeSpan.TicksPerSecond, ChartMetric.Voltage, 200);
            Assert(invalid.Total == 100000 && invalid.Rejected == 2, "invalid input excluded from drawing");
            TelemetryBuffer saturated = new TelemetryBuffer();
            ChartSample same = Sample(epoch, 20);
            saturated.Append(Enumerable.Repeat(same, 70000).ToArray());
            TelemetrySnapshot capacity = saturated.Capture(epoch, 60L * TimeSpan.TicksPerSecond, ChartMetric.Voltage, 100000);
            Assert(capacity.Points.Length == TelemetryBuffer.Capacity && capacity.Total == 70000, "capacity remains bounded");

            TelemetryBuffer rangeBuffer = new TelemetryBuffer();
            ChartSample[] rangeSamples = new ChartSample[]
            {
                Sample(epoch, 1), Sample(epoch.AddSeconds(1), 5), Sample(epoch.AddSeconds(2), -2),
                Sample(epoch.AddSeconds(3), 4), Sample(epoch.AddSeconds(4), 100)
            };
            rangeBuffer.Append(rangeSamples);
            RangeStatistics range = rangeBuffer.CalculateRangeStatistics(epoch.AddSeconds(1), epoch.AddSeconds(3), ChartMetric.Voltage);
            Assert(range.Count == 3 && range.Average == 7.0 / 3.0 && range.Minimum == -2 && range.Maximum == 5,
                "selected range statistics use all raw samples and include both endpoints");
            Console.WriteLine("Buffer: 100,000 samples + capture in " + watch.ElapsedMilliseconds + " ms; " + view.Points.Length + " drawing points.");
        }

        /// <summary>检查历史窗口只包含时间范围内的原始曲线和平均曲线。</summary>
        private static void CheckHistoricalWindowFiltering()
        {
            /** 使用固定时间构造包含选区前后数据的样本。 */
            DateTime epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            /** 创建完全保留原始样本的近期缓冲。 */
            TelemetryBuffer recent = new TelemetryBuffer();
            /** 写入足够密集的数据以触发绘图压缩。 */
            ChartSample[] samples = new ChartSample[200];
            /** 为每个时间点写入易于核对的电压。 */
            for (int index = 0; index < samples.Length; index++)
                samples[index] = Sample(epoch.AddMilliseconds(index * 10), index);
            /** 将所有样本一次加入缓冲。 */
            recent.Append(samples);
            /** 请求结束于较早时间的半秒区间。 */
            TelemetrySnapshot view = recent.Capture(epoch.AddMilliseconds(800),
                TimeSpan.FromMilliseconds(500).Ticks, ChartMetric.Voltage, 8);
            /** 原始曲线必须同时遵守起点和终点。 */
            Assert(view.Points.Length > 0 && view.Points.All(point =>
                point.TimeUtc >= view.StartUtc && point.TimeUtc <= view.EndUtc),
                "raw history drawing excludes samples outside both endpoints");
            /** 曲线必须包含结束时刻的真实样本。 */
            Assert(view.Points[view.Points.Length - 1].TimeUtc == view.EndUtc,
                "raw history drawing includes the selected end point");
            /** 平均线同样不能出现结束时刻之后的数据。 */
            Assert(view.AveragePoints.Length > 0 && view.AveragePoints.All(point =>
                point.TimeUtc >= view.StartUtc && point.TimeUtc <= view.EndUtc),
                "moving average excludes points outside both endpoints");
            /** 结束时刻的均值仍需包含选区之前一秒内的原始样本。 */
            Assert(Math.Abs(view.AveragePoints[view.AveragePoints.Length - 1].Value - 40) < 0.000001,
                "historical moving average uses preceding samples and stops at the end point");
            /** 如果整个窗口早于所有样本，曲线应为空。 */
            TelemetrySnapshot empty = recent.Capture(epoch.AddMilliseconds(-1),
                TimeSpan.FromSeconds(1).Ticks, ChartMetric.Voltage, 30);
            /** 空窗口不能画出未来数据。 */
            Assert(empty.Points.Length == 0 && empty.AveragePoints.Length == 0,
                "window before the first sample is empty");

            /** 构造超出近期原始缓冲保留时间的历史。 */
            TelemetryBuffer historical = new TelemetryBuffer();
            /** 每秒保留一个可独立识别的真实样本。 */
            for (int second = 0; second <= 125; second++)
                historical.Append(new ChartSample[] { Sample(epoch.AddSeconds(second), second) });
            /** 放大已经离开原始缓冲的四秒区间。 */
            TelemetrySnapshot old = historical.Capture(epoch.AddSeconds(12),
                TimeSpan.FromSeconds(4).Ticks, ChartMetric.Voltage, 100);
            /** 窄窗口也应读取压缩历史，而不是显示空白。 */
            Assert(old.Points.Length > 0 && old.Points[0].TimeUtc == epoch.AddSeconds(8) &&
                old.Points[old.Points.Length - 1].TimeUtc == epoch.AddSeconds(12),
                "narrow old window reads retained historical points");
            /** 压缩历史和均值也必须限制在选区之内。 */
            Assert(old.Points.All(point => point.TimeUtc >= old.StartUtc && point.TimeUtc <= old.EndUtc) &&
                old.AveragePoints.All(point => point.TimeUtc >= old.StartUtc && point.TimeUtc <= old.EndUtc),
                "compacted history respects both selected endpoints");
        }

        /// <summary>检查拖动过程中到来的新快照不会改变选区时间。</summary>
        private static void CheckChartSelectionRefresh()
        {
            /** 创建使用合成数据的图表控件。 */
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(500, 240) })
            {
                /** 建立十秒宽的原始时间轴。 */
                DateTime start = DateTime.UtcNow.AddSeconds(-10);
                /** 原始时间轴中至少存在一个绘图点。 */
                ChartSample[] points = new ChartSample[] { Sample(start.AddSeconds(5), 5) };
                /** 将初始快照交给图表。 */
                chart.SetData(new TelemetrySnapshot { StartUtc = start, EndUtc = start.AddSeconds(10), Points = points });
                /** 保存选区结束时的实际边界。 */
                DateTime selectedStart = DateTime.MinValue, selectedEnd = DateTime.MinValue;
                /** 接收图表产生的选区事件。 */
                chart.RangeSelected += delegate(DateTime first, DateTime last, ChartMetric metric)
                {
                    /** 记录选中的开始时间。 */
                    selectedStart = first;
                    /** 记录选中的结束时间。 */
                    selectedEnd = last;
                };
                /** 在初始时间轴上开始拖动。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
                /** 模拟拖动期间实时数据使时间轴前进五秒。 */
                chart.SetData(new TelemetrySnapshot
                {
                    StartUtc = start.AddSeconds(5),
                    EndUtc = start.AddSeconds(15),
                    Points = points
                });
                /** 在原始图表上完成拖动。 */
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 400, 100, 0));
                /** 两个端点必须由按下鼠标时看到的时间轴计算。 */
                Assert(selectedStart > start && selectedEnd < start.AddSeconds(10) && selectedEnd > selectedStart,
                    "selection keeps the original time axis while live data refreshes");
                /** 再次开始拖动并在期间收到更新的快照。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
                /** 模拟另一帧实时曲线到达。 */
                chart.SetData(new TelemetrySnapshot
                {
                    StartUtc = start.AddSeconds(10),
                    EndUtc = start.AddSeconds(20),
                    Points = points
                });
                /** 中途取消选区时应立即应用暂存的最新数据。 */
                chart.ClearSelection();
                /** 新的拖选应使用更新后的时间轴。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
                /** 完成新的选区。 */
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 400, 100, 0));
                /** 不能将取消前的旧快照延迟应用到下一次选区。 */
                Assert(selectedStart > start.AddSeconds(10) && selectedEnd < start.AddSeconds(20),
                    "cancelled selection applies the latest pending snapshot");
            }
        }

        /// <summary>通过实际主窗口和图表事件检查选区放大、平移和返回实时。</summary>
        private static void CheckChartHistoryNavigation()
        {
            /** 构造独立主窗口，不触发设备连接。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                /** 停止定时器并由检查主动触发刷新。 */
                Get<System.Windows.Forms.Timer>(form, "_clockTimer").Stop();
                /** 构造两分钟的合成测量数据。 */
                DateTime start = DateTime.UtcNow.AddMinutes(-2);
                /** 使用独立缓冲，不连接 USB 仪表。 */
                TelemetryBuffer buffer = new TelemetryBuffer();
                /** 每秒生成一个可识别的样本。 */
                for (int second = 0; second <= 120; second++)
                    buffer.Append(new ChartSample[] { Sample(start.AddSeconds(second), second) });
                /** 将测试缓冲注入真实窗口。 */
                Set(form, "_buffer", buffer);
                /** 使用固定图表尺寸进行鼠标坐标换算。 */
                TelemetryChart chart = Get<TelemetryChart>(form, "_chart");
                /** 保证绘图区足够大以便拖动选区。 */
                chart.Size = new Size(500, 240);
                /** 向外缩放至能够覆盖两分钟的会话。 */
                Invoke(form, "OnChartWindowScroll", 8);
                /** 刷新并记住实时视图的时间范围。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 实时视图范围应在返回时恢复。 */
                long liveWindowTicks = Get<long>(form, "_windowTicks");
                /** 按实际布局宽度确定位于已有数据中的起点。 */
                int selectionLeft = 64 + (chart.Width - 91) * 45 / 100;
                /** 选区终点位于绘图区的右侧。 */
                int selectionRight = 64 + (chart.Width - 91) * 75 / 100;
                /** 按真实鼠标消息拖选图表中的一个历史区间。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, selectionLeft, 100, 0));
                /** 拖动到同一绘图区的另一位置。 */
                Invoke(chart, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, selectionRight, 100, 0));
                /** 释放鼠标并生成选区统计。 */
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, selectionRight, 100, 0));
                /** 读取真实统计所代表的选区边界。 */
                RangeStatistics selected = chart.SelectedStatistics;
                /** 该历史选区应包含样本并可供放大。 */
                Assert(selected != null && selected.Count > 0, "chart drag retains range statistics");
                /** 通过可见按钮放大刚才选中的区间。 */
                ActionButton zoom = Get<ActionButton>(form, "_zoomSelectionButton");
                /** 有效选区应允许放大。 */
                Assert(zoom.Enabled, "selected range enables zoom button");
                /** 再次开始拖选时应立即失效上一次选区。 */
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, selectionLeft, 100, 0));
                /** 未完成的新选区不能继续触发旧放大操作。 */
                Assert(!zoom.Enabled, "starting a new selection disables the previous zoom action");
                /** 完成新的拖选以恢复可放大的选区。 */
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, selectionRight, 100, 0));
                /** 保存新选区的实际边界。 */
                selected = chart.SelectedStatistics;
                /** 在最小窗口中渲染当前选区，检查统计面板的实际布局。 */
                Render(form, 1104, 681, "dashboard-selection.png");
                /** 点击放大按钮。 */
                Invoke(zoom, "OnClick", EventArgs.Empty);
                /** 生成固定历史区间快照。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 读取放大后的真实图表快照。 */
                TelemetrySnapshot zoomed = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 图表时间边界应与拖选边界完全一致。 */
                Assert(zoomed.StartUtc == selected.StartUtc && zoomed.EndUtc == selected.EndUtc,
                    "zoom fills the chart with the selected interval");
                /** 检查最小窗口下回看按钮和摘要均有实际布局空间。 */
                Render(form, 1104, 681, "dashboard-history.png");
                /** 后续样本到来时，主读数更新但图表范围保持不变。 */
                buffer.Append(new ChartSample[] { Sample(DateTime.UtcNow.AddSeconds(1), 999) });
                /** 再次触发实际刷新。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 历史区间不能随新数据向右移动。 */
                TelemetrySnapshot updated = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 最新读数仍需反映新样本。 */
                Assert(updated.StartUtc == selected.StartUtc && updated.EndUtc == selected.EndUtc &&
                    updated.Latest.Voltage == 999, "history remains fixed while live measurements update");
                /** 向前平移按钮应显示更早的时间。 */
                ActionButton previous = Get<ActionButton>(form, "_panPreviousButton");
                /** 模拟点击向前浏览。 */
                Invoke(previous, "OnClick", EventArgs.Empty);
                /** 刷新平移结果。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 平移不改变时间跨度。 */
                TelemetrySnapshot earlier = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 确保窗口确实向较早时间移动。 */
                Assert(earlier.EndUtc < updated.EndUtc &&
                    earlier.EndUtc - earlier.StartUtc == updated.EndUtc - updated.StartUtc,
                    "previous button pans the fixed window into earlier history");
                /** 向后平移应回到先前的区间。 */
                Invoke(Get<ActionButton>(form, "_panNextButton"), "OnClick", EventArgs.Empty);
                /** 刷新平移后的快照。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 两次相反方向的平移应互相抵消。 */
                Assert(Get<TelemetrySnapshot>(form, "_snapshot").EndUtc == updated.EndUtc,
                    "next button pans back to the later interval");
                /** 点击返回实时并刷新。 */
                Invoke(Get<ActionButton>(form, "_returnLiveButton"), "OnClick", EventArgs.Empty);
                /** 重建跟随当前时间的实时快照。 */
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 返回实时后应恢复原来的窗口长度。 */
                TelemetrySnapshot live = Get<TelemetrySnapshot>(form, "_snapshot");
                /** 实时窗口结束时间应接近当前时刻。 */
                Assert(Get<long>(form, "_windowTicks") == liveWindowTicks &&
                    Math.Abs((DateTime.UtcNow - live.EndUtc).TotalSeconds) < 2,
                    "return live restores the previous live duration and current time");
            }
        }

        private static void CheckChartRangeSelection()
        {
            using (TelemetryChart chart = new TelemetryChart { Size = new Size(500, 240) })
            {
                DateTime start = DateTime.UtcNow.AddSeconds(-10);
                ChartSample[] points = new ChartSample[]
                {
                    Sample(start, 1), Sample(start.AddSeconds(5), 3), Sample(start.AddSeconds(10), 2)
                };
                chart.SetData(new TelemetrySnapshot
                {
                    StartUtc = start,
                    EndUtc = start.AddSeconds(10),
                    Points = points
                });
                DateTime selectedStart = DateTime.MinValue, selectedEnd = DateTime.MinValue;
                ChartMetric selectedMetric = ChartMetric.Power;
                chart.RangeSelected += delegate(DateTime from, DateTime to, ChartMetric metric)
                {
                    selectedStart = from;
                    selectedEnd = to;
                    selectedMetric = metric;
                };
                Invoke(chart, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 100, 100, 0));
                Invoke(chart, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 400, 100, 0));
                Invoke(chart, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 400, 100, 0));
                Assert(selectedStart > start && selectedEnd < start.AddSeconds(10) && selectedEnd > selectedStart,
                    "left drag maps chart selection to ordered time range");
                Assert(selectedMetric == ChartMetric.Voltage, "range selection reports active chart metric");
                Assert(chart.SelectedStatistics == null, "chart awaits exact raw-buffer range statistics");
            }
        }

        private static void CheckTaskbarReadoutSettings()
        {
            string directory = Path.Combine(Path.GetTempPath(), "ut70-readout-check-" + Guid.NewGuid().ToString("N"));
            string settingsPath = Path.Combine(directory, "settings.xml");
            try
            {
                TaskbarReadoutForm first = new TaskbarReadoutForm(settingsPath);
                /** 验证新安装时显示类似示例的紧凑电流图标。 */
                Assert(first.IsCompact && first.Size.Width < 130 && first.Size.Height < 110 && first.TopMost,
                    "taskbar readout defaults to a compact always-on-top icon");
                /** 验证连接成功后展示最新电流，离线状态不会伪装成实时读数。 */
                first.SetReadings("155.538 mA", "5.055 mAh");
                first.SetStatus(String.Empty);
                Assert(first.DisplayText == "155.538 mA", "compact readout displays the measured current");
                first.SetStatus("数据超时");
                Assert(first.DisplayText == "数据超时", "stale current is replaced with a timeout status");
                first.SetStatus(String.Empty);
                Assert(first.DisplayText == "155.538 mA", "fresh current returns when data resumes");
                /** 验证仍可切换到原有的纵向布局。 */
                first.SetVertical(true);
                Assert(!first.IsCompact && first.IsVertical && first.Size == new Size(124, 228),
                    "vertical taskbar readout uses the existing vertical layout");
                typeof(Form).GetProperty("Opacity").SetValue(first, 0.7, null);
                Assert(first.OpacityPercent == 70, "taskbar readout opacity can be adjusted");
                first.Location = new Point(123, 234);
                first.Dispose();

                TaskbarReadoutForm restored = new TaskbarReadoutForm(settingsPath);
                Assert(!restored.IsCompact && restored.IsVertical && restored.OpacityPercent == 70 &&
                    restored.Location == new Point(123, 234),
                    "taskbar readout layout, opacity and location persist across instances");
                restored.ShowAboveTaskbar(Screen.PrimaryScreen.WorkingArea);
                Assert(restored.Location == new Point(123, 234),
                    "showing restored readout preserves its saved on-screen location");
                restored.Hide();
                /** 验证切换回紧凑图标后，其显示模式也会保存。 */
                restored.SetCompact();
                restored.Dispose();
                using (TaskbarReadoutForm compact = new TaskbarReadoutForm(settingsPath))
                {
                    Assert(compact.IsCompact && compact.OpacityPercent == 70 && compact.Location == new Point(123, 234),
                        "compact mode and user settings persist across instances");
                    /** 将真实绘制结果保存用于检查图标和电流的可读性。 */
                    compact.SetReadings("155.538 mA", "5.055 mAh");
                    compact.SetStatus(String.Empty);
                    using (Bitmap bitmap = new Bitmap(compact.Width, compact.Height))
                    {
                        compact.DrawToBitmap(bitmap, compact.ClientRectangle);
                        bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "taskbar-current-icon.png"), ImageFormat.Png);
                    }
                }
                /** 旧版本设置升级后保留透明度和位置，默认显示新的紧凑图标。 */
                File.WriteAllText(settingsPath, "<taskbarReadout vertical=\"True\" opacity=\"70\" x=\"123\" y=\"234\" />");
                using (TaskbarReadoutForm legacy = new TaskbarReadoutForm(settingsPath))
                {
                    Assert(legacy.IsCompact && legacy.OpacityPercent == 70 && legacy.Location == new Point(123, 234),
                        "legacy settings preserve position and opacity while adopting the compact icon");
                    /** 验证用户可通过右键菜单选择原有布局并切回图标。 */
                    ContextMenuStrip menu = Get<ContextMenuStrip>(legacy, "_opacityMenu");
                    menu.Items.OfType<ToolStripMenuItem>().First(item => item.Text == "横向布局").PerformClick();
                    Assert(!legacy.IsCompact && !legacy.IsVertical, "context menu restores horizontal layout");
                    menu.Items.OfType<ToolStripMenuItem>().First(item => item.Text == "纵向布局").PerformClick();
                    Assert(!legacy.IsCompact && legacy.IsVertical, "context menu restores vertical layout");
                    menu.Items.OfType<ToolStripMenuItem>().First(item => item.Text == "电流图标").PerformClick();
                    Assert(legacy.IsCompact, "context menu restores compact current icon");
                    /** 将图标放在屏幕边缘，覆盖任务栏所在区域。 */
                    Rectangle screen = Screen.PrimaryScreen.Bounds;
                    Rectangle work = Screen.PrimaryScreen.WorkingArea;
                    Point taskbarLocation = new Point(screen.Left + 50, screen.Top + 50);
                    if (work.Right < screen.Right) taskbarLocation.X = screen.Right - legacy.Width;
                    else if (work.Left > screen.Left) taskbarLocation.X = screen.Left;
                    else if (work.Bottom < screen.Bottom) taskbarLocation.Y = screen.Bottom - legacy.Height;
                    else if (work.Top > screen.Top) taskbarLocation.Y = screen.Top;
                    legacy.Location = taskbarLocation;
                }
                /** 即使位置在任务栏范围内，重新显示时也应保持原位。 */
                using (TaskbarReadoutForm taskbarEdge = new TaskbarReadoutForm(settingsPath))
                {
                    Point savedLocation = taskbarEdge.Location;
                    taskbarEdge.ShowAboveTaskbar(Screen.PrimaryScreen.WorkingArea);
                    Assert(taskbarEdge.Location == savedLocation,
                        "saved taskbar-edge position survives showing the readout");
                    taskbarEdge.Hide();
                    /** 模拟拔除显示器后保存位置落到所有屏幕之外。 */
                    taskbarEdge.Location = new Point(100000, 100000);
                }
                /** 离屏位置恢复时应回到当前显示器的可见范围。 */
                using (TaskbarReadoutForm offscreen = new TaskbarReadoutForm(settingsPath))
                {
                    offscreen.ShowAboveTaskbar(Screen.PrimaryScreen.WorkingArea);
                    /** 显示后仍应保持紧凑尺寸，不受系统最小窗口宽度限制。 */
                    Assert(offscreen.Size == new Size(112, 88),
                        "compact readout retains its width after creating a native window");
                    Assert(Screen.FromRectangle(offscreen.Bounds).Bounds.Contains(offscreen.Bounds),
                        "readout returns on screen after its saved monitor disappears: window=" + offscreen.Bounds +
                        ", screen=" + Screen.FromRectangle(offscreen.Bounds).Bounds);
                    offscreen.Hide();
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static void CheckConcurrentAccess()
        {
            TelemetryBuffer buffer = new TelemetryBuffer();
            DateTime now = DateTime.UtcNow;
            Thread producer = new Thread(delegate()
            {
                for (int batch = 0; batch < 100; batch++)
                {
                    ChartSample[] samples = new ChartSample[100];
                    for (int i = 0; i < samples.Length; i++) samples[i] = Sample(now.AddTicks(batch * 100 + i), 20);
                    buffer.Append(samples);
                }
            });
            producer.Start();
            long previous = 0;
            while (producer.IsAlive)
            {
                TelemetrySnapshot snapshot = buffer.Capture(now.AddSeconds(1), 30L * TimeSpan.TicksPerSecond, ChartMetric.Current, 100);
                Assert(snapshot.Total >= previous, "concurrent count never regresses");
                Assert(snapshot.Points.Length <= 100, "concurrent rendering budget");
                previous = snapshot.Total;
            }
            producer.Join();
            Assert(buffer.Total == 10000, "concurrent ingestion complete");
        }

        private static void CheckRendering()
        {
            /** 禁用测试窗体的持久化，避免覆盖正在使用的悬浮窗设置。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                Get<System.Windows.Forms.Timer>(form, "_clockTimer").Stop();
                Assert(form.Text.Contains("实时监控"), "Chinese source encoding preserved");
                /** 未收到数据时悬浮窗应显示状态而不是虚构的电流值。 */
                TaskbarReadoutForm readout = Get<TaskbarReadoutForm>(form, "_taskbarReadout");
                Assert(readout.DisplayText == "未连接", "readout starts in disconnected state");
                Set(form, "_connected", true);
                Invoke(form, "UpdateFreshness", DateTime.UtcNow);
                Assert(readout.DisplayText == "等待数据", "connected readout waits for its first sample");
                Set(form, "_connected", false);
                IntPtr handle = form.Handle;
                Render(form, 1440, 900, "dashboard-offline.png");
                Assert(!Get<ActionButton>(form, "_resetButton").Enabled, "device commands disabled offline");
                Assert(Get<ActionButton>(form, "_connectButton").Enabled, "connect action available offline");

                // 合成数据仅用于检查，不进入产品启动流程。
                TelemetryBuffer buffer = new TelemetryBuffer();
                DateTime now = DateTime.UtcNow;
                ChartSample[] samples = new ChartSample[30000];
                for (int i = 0; i < samples.Length; i++) samples[i] = Sample(now.AddMilliseconds(i - samples.Length + 1), 20F + (float)Math.Sin(i / 900.0) * 0.12F + (i == 16001 ? 0.6F : 0));
                buffer.Append(samples);
                Set(form, "_buffer", buffer);
                Set(form, "_clockSecond", DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond);
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                /** 预览图明确标识为模拟数据，避免误认为设备已连接。 */
                Get<Label>(form, "_headerStateLabel").Text = "模拟数据";
                /** 使用清晰的状态色标记预览。 */
                Get<StatusDot>(form, "_headerDot").DotColor = Theme.Cyan;
                /** 曲线状态与预览标识保持一致。 */
                Get<Label>(form, "_chartStateLabel").Text = "模拟数据 · 预览";
                Render(form, 1440, 900, "dashboard-data.png");
                Invoke(form, "SelectChart", ChartMetric.Power);
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                Assert(Get<TelemetryChart>(form, "_chart").Metric == ChartMetric.Power, "metric switch");
                Get<DarkSelector>(form, "_windowCombo").SelectedIndex = 0;
                Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                Assert(Get<TelemetrySnapshot>(form, "_snapshot").EndUtc - Get<TelemetrySnapshot>(form, "_snapshot").StartUtc == TimeSpan.FromSeconds(10), "time window switch");
                Render(form, 1120, 720, "dashboard-compact.png");
                /** 检查紧凑窗口中的累计电量实际绘制完整。 */
                CheckCompactCounterReadout(Get<CumulativeReadout>(form, "_cumulativeReadout"));
                /** 检查接近最小窗口实际客户区的布局。 */
                Render(form, 1104, 681, "dashboard-minimum.png");
                /** 最小窗口应为主要累计读数保留足够高度。 */
                CumulativeReadout minimumCounter = Get<CumulativeReadout>(form, "_cumulativeReadout");
                /** 普通数值不应因高度不足而缩小到难以辨认。 */
                Assert(minimumCounter.ClientSize.Height >= 90,
                    "minimum window keeps cumulative readings legible");
                /** 协议面板的操作提示应有一行完整文字的高度。 */
                Label minimumDescription = Get<Label>(form, "_protocolDescription");
                /** 避免固定行高挤掉底部提示。 */
                Assert(minimumDescription.Height >= minimumDescription.Font.Height,
                    "minimum window leaves room for the protocol guidance");
                /** 再次检查较小客户区中的完整读数。 */
                CheckCompactCounterReadout(minimumCounter);

                Rectangle original = form.Bounds;
                Invoke(form, "ToggleFullscreen");
                Assert(form.FormBorderStyle == FormBorderStyle.None, "fullscreen enabled");
                Invoke(form, "ToggleFullscreen");
                Assert(form.FormBorderStyle == FormBorderStyle.Sizable && form.Bounds == original, "window restored after fullscreen");

                Set(form, "_connected", true);
                Invoke(form, "UpdateFreshness", DateTime.UtcNow.AddSeconds(4));
                Assert(Get<Label>(form, "_chartStateLabel").Text.Contains("数据超时"), "stale readings marked");
                Set(form, "_connected", false);
                CheckUnitRendering(form);
                Console.WriteLine("Rendered offline, data and compact layouts without displaying a window.");
            }
        }

        /// <summary>检查紧凑布局中完整绘制累计电量，而不是省略末尾数字。</summary>
        /// <param name="readout">显示累计电量的控件。</param>
        private static void CheckCompactCounterReadout(CumulativeReadout readout)
        {
            /** 使用已渲染的合成读数作为检查样本。 */
            Assert(readout.Charge.Number == "500.000", "compact charge check uses the expected reading");
            /** 保存原始能量读数以便检查后恢复。 */
            MeasurementText energy = readout.Energy;
            /** 保存原始电量读数以便检查后恢复。 */
            MeasurementText charge = readout.Charge;
            try
            {
                /** 检查普通数值没有被省略。 */
                CheckCounterText(readout, "500.000", 7);
                /** 检查负数也能完整显示。 */
                CheckCounterText(readout, "-999.999", 8);
                /** 检查更长的科学计数法读数能完整显示。 */
                CheckCounterText(readout, "1.000E+12", 9);
            }
            finally
            {
                /** 恢复原始读数，避免影响后续检查。 */
                readout.SetDisplay(energy, charge);
            }
        }

        /// <summary>检查指定读数的每个字符都实际绘制到标签内。</summary>
        /// <param name="readout">需要检查的累计读数控件。</param>
        /// <param name="text">需要绘制的读数。</param>
        /// <param name="expectedRuns">完整绘制时的字符列数量。</param>
        private static void CheckCounterText(CumulativeReadout readout, string text, int expectedRuns)
        {
            /** 将目标电量读数交给真实控件绘制。 */
            readout.SetDisplay(readout.Energy, new MeasurementText(text, "mAh"));
            /** 将实际控件绘制到独立位图，避免连接设备或显示测试窗口。 */
            using (Bitmap bitmap = new Bitmap(readout.ClientSize.Width, readout.ClientSize.Height))
            {
                /** 触发与界面相同的文字绘制。 */
                readout.DrawToBitmap(bitmap, readout.ClientRectangle);
                /** 根据文字前景色统计互相分离的字符列。 */
                int inkRuns = 0;
                /** 保存上一列是否包含文字像素。 */
                bool previousHasInk = false;
                /** 遍历标签内的每一列。 */
                for (int x = 0; x < bitmap.Width; x++)
                {
                    /** 默认当前列没有文字像素。 */
                    bool hasInk = false;
                    /** 在当前列查找明亮的文字像素。 */
                    for (int y = bitmap.Height / 2 + 1; y < bitmap.Height; y++)
                    {
                        /** 读取当前像素。 */
                        Color pixel = bitmap.GetPixel(x, y);
                        /** 忽略深色背景和较暗的边缘像素。 */
                        if (pixel.R > 180 && pixel.G > 180 && pixel.B > 180) { hasInk = true; break; }
                    }
                    /** 一个新字符从空白列后的第一个文字列开始。 */
                    if (hasInk && !previousHasInk) inkRuns++;
                    /** 记录当前列状态以供下一列比较。 */
                    previousHasInk = hasInk;
                }
                /** 每个字符都应完整绘制，而不是显示省略号。 */
                Assert(inkRuns == expectedRuns, "compact charge reading displays " + text + "; ink groups=" + inkRuns);
            }
        }

        private static void CheckUnitRendering(DashboardForm form)
        {
            TelemetryBuffer buffer = new TelemetryBuffer();
            ChartSample[] samples = new ChartSample[60];
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = new ChartSample(now.AddMilliseconds((i - 59) * 50),
                    0.0123F, 0.0000456F, 0.00056F, 0.000006F, 0.0125F, 4700F, 0.007F, 0.000004F);
            }
            buffer.Append(samples);
            Set(form, "_buffer", buffer);
            Set(form, "_renderedVersion", -1L);
            Set(form, "_readoutVersion", -1L);
            Set(form, "_nextReadoutAt", 0L);
            Set(form, "_nextCounterReadoutAt", 0L);
            Get<DarkSelector>(form, "_windowCombo").SelectedIndex = 1;
            Invoke(form, "SelectChart", ChartMetric.Current);
            Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
            /** 模拟有效连接并更新状态，不向真实设备发送命令。 */
            Set(form, "_connected", true);
            Invoke(form, "UpdateFreshness", now);
            MetricTile current = Get<MetricTile>(form, "_currentTile");
            Assert(Get<string>(current, "_value") == "45.600" && Get<string>(current, "_unit") == "μA", "current card unit and number agree");
            /** 累计区域应同步显示换算后的数值和单位。 */
            CumulativeReadout cumulative = Get<CumulativeReadout>(form, "_cumulativeReadout");
            Assert(cumulative.Energy.Number == "6.000" && cumulative.Energy.Unit == "μWh", "energy readout auto unit");
            Assert(cumulative.Charge.Number == "12.500" && cumulative.Charge.Unit == "mAh", "charge readout auto unit");
            Assert(form.ShowInTaskbar && form.Text.Contains("I:45.600 μA") && form.Text.Contains("Ah:12.500 mAh"),
                "taskbar title directly shows current and charge with auto units");
            Assert(Get<NotifyIcon>(form, "_taskbarNotifyIcon").Text.Contains("电流 45.600 μA") &&
                Get<NotifyIcon>(form, "_taskbarNotifyIcon").Text.Contains("电量 12.500 mAh"),
                "Windows taskbar notification icon shows current and charge on hover");
            TaskbarReadoutForm taskbarReadout = Get<TaskbarReadoutForm>(form, "_taskbarReadout");
            Assert(taskbarReadout.CurrentText == "45.600 μA" && taskbarReadout.ChargeText == "12.500 mAh" &&
                taskbarReadout.DisplayText == "45.600 μA" && !taskbarReadout.ShowInTaskbar && taskbarReadout.TopMost,
                "always-on-top taskbar-adjacent readout receives current and charge values");
            /** 使用真实任务栏子窗口检查主界面与任务栏之间的数据流。 */
            using (TaskbarWidget widget = TaskbarWidget.TryCreate(form.Handle, null, null))
            {
                /** 有交互式任务栏时检查完整的数据同步。 */
                if (widget != null)
                {
                    /** 将合成控件接入当前检查窗口。 */
                    Set(form, "_taskbarWidget", widget);
                    /** 模拟主窗口接收到最新测量。 */
                    Invoke(form, "UpdateTaskbarMeasurementSummary", samples[59]);
                    /** 同步当前数据有效状态。 */
                    Invoke(form, "UpdateFreshness", now);
                    /** 测试主窗口确实将电流发送到任务栏。 */
                    Assert(widget.DisplayText == "46 μA", "dashboard forwards rounded current to the taskbar widget");
                }
                /** 超时和断开时立即隐藏旧值，数据恢复时重新显示当前值。 */
                Invoke(form, "UpdateFreshness", now.AddSeconds(3));
                Assert(taskbarReadout.DisplayText == "数据超时" && Get<NotifyIcon>(form, "_taskbarNotifyIcon").Text.Contains("数据超时") &&
                    (widget == null || widget.DisplayText == "数据超时"),
                    "stale taskbar current is explicitly marked in the widget and tooltip");
                Invoke(form, "UpdateFreshness", now);
                Assert(taskbarReadout.DisplayText == "45.600 μA" && (widget == null || widget.DisplayText == "46 μA"),
                    "taskbar current returns when fresh data arrives");
                Set(form, "_connected", false);
                Invoke(form, "UpdateFreshness", now);
                Assert(taskbarReadout.DisplayText == "未连接" && Get<NotifyIcon>(form, "_taskbarNotifyIcon").Text.Contains("未连接") &&
                    (widget == null || widget.DisplayText == "未连接"),
                    "disconnected taskbar readout does not present stale data as live");
                /** 将测试控件与主窗口解绑，避免后续重复释放。 */
                Set(form, "_taskbarWidget", null);
            }
            Assert(Get<Label>(form, "_resistanceCaptionLabel").Text == "阻值 / kΩ", "resistance readout auto unit");
            Assert(Get<Label>(form, "_dpCaptionLabel").Text == "D+ / mV" && Get<Label>(form, "_dmCaptionLabel").Text == "D− / μV", "data-line voltage units");
            Assert(Get<TelemetrySnapshot>(form, "_snapshot").Latest.Current == samples[59].Current, "display conversion leaves raw data intact");
            Set(Get<TelemetryChart>(form, "_chart"), "_hoverX", 600);
            Render(form, 1120, 720, "dashboard-auto-units.png");
            Assert(cumulative.Height >= 90,
                "cumulative values have enough layout height to render without clipping");
            Assert(Get<MeasurementUnit>(Get<TelemetryChart>(form, "_chart"), "_displayUnit").Symbol == "μA", "chart axis auto unit");
            Set(current, "_nextPeakTimestamp", 0L);
            current.SetValue(0.002, 2.0);
            Assert(Get<string>(current, "_unit") == "mA" && Get<string>(current, "_subtitle") == "峰值 2.000 A", "peak uses its own appropriate unit");
            current.Clear();
            Assert(Get<string>(current, "_unit") == "A", "empty card restores base unit");
            TelemetryChart chart = Get<TelemetryChart>(form, "_chart");
            Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
            Assert(Get<long>(form, "_windowTicks") > 30L * TimeSpan.TicksPerSecond &&
                Get<long>(form, "_windowTicks") < 60L * TimeSpan.TicksPerSecond &&
                Get<DarkSelector>(form, "_windowCombo").SelectedIndex == -1,
                "scrolling up selects a custom window beyond preset choices");
            Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
            Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
            Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, 120));
            Assert(Get<long>(form, "_windowTicks") > 60L * TimeSpan.TicksPerSecond,
                "scrolling expands beyond the former60-second limit");
            Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
            Assert(Get<long>(form, "_windowTicks") > 30L * TimeSpan.TicksPerSecond &&
                Get<long>(form, "_windowTicks") < 60L * TimeSpan.TicksPerSecond &&
                Get<DarkSelector>(form, "_windowCombo").SelectedIndex == -1,
                "scrolling down adjusts a custom window without snapping to presets");
            for (int i = 0; i < 60; i++) Invoke(chart, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
            Assert(Get<long>(form, "_windowTicks") < TimeSpan.TicksPerSecond,
                "scrolling can reduce the window below one second");
            Assert(Get<long>(form, "_windowTicks") > 0, "window remains positive at its minimum resolution");
            chart.SetData(new TelemetrySnapshot
            {
                StartUtc = now.AddSeconds(-10), EndUtc = now,
                Points = new ChartSample[] { new ChartSample(now, 0, 0, 0, 0, 0, 0, 0, 0) }
            });
            using (Bitmap bitmap = new Bitmap(chart.Width, chart.Height))
                chart.DrawToBitmap(bitmap, chart.ClientRectangle);
            Assert(Get<MeasurementUnit>(chart, "_displayUnit").Symbol == "A", "all-zero chart retains base unit");
        }

        private static void CheckContinuousRefresh()
        {
            /** 连续刷新检查也使用隔离设置，避免干扰正在运行的程序。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                Get<System.Windows.Forms.Timer>(form, "_clockTimer").Stop();
                IntPtr handle = form.Handle;
                form.ClientSize = new Size(1920, 1080);
                Control page = form.Controls[0];
                form.Controls.Remove(page); page.Dock = DockStyle.None;
                page.Bounds = new Rectangle(0, 0, 1920, 1080);
                Layout(page);
                TelemetryBuffer buffer = new TelemetryBuffer();
                Set(form, "_buffer", buffer);
                Control[] liveLabels = {
                    Get<CumulativeReadout>(form, "_cumulativeReadout"),
                    Get<Label>(form, "_sessionLabel"), Get<Label>(form, "_resistanceValueLabel")
                };
                int parentPaints = 0;
                foreach (Control label in liveLabels) label.Parent.Paint += delegate { parentPaints++; };
                /** 统计持续变化时累计区域收到的局部重绘请求。 */
                int cumulativeInvalidations = 0;
                /** 观察真实累计读数控件。 */
                liveLabels[0].Invalidated += delegate { cumulativeInvalidations++; };
                DateTime epoch = DateTime.UtcNow.AddSeconds(-10);
                Stopwatch watch = Stopwatch.StartNew();
                for (int frame = 0; frame < 200; frame++)
                {
                    ChartSample[] batch = new ChartSample[50];
                    for (int i = 0; i < batch.Length; i++)
                    {
                        float voltage = 4.985F + (float)Math.Sin((frame * 50 + i) * 0.17) * 0.01F;
                        batch[i] = new ChartSample(epoch.AddMilliseconds(frame * 50 + i), voltage,
                            0.4F, voltage * 0.4F, 0.02655F + frame * 0.00001F,
                            0.005327F + frame * 0.000002F, 12.453F, 0.0016F, 0.0886F);
                    }
                    buffer.Append(batch);
                    /** 每轮都检查累计值的实际更新路径。 */
                    Set(form, "_nextCounterReadoutAt", 0L);
                    Invoke(form, "OnRefreshTick", null, EventArgs.Empty);
                    foreach (Control label in liveLabels)
                    {
                        using (Bitmap bitmap = new Bitmap(label.Width, label.Height))
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            graphics.Clear(Color.Magenta);
                            PaintControl(label, graphics);
                            Assert(bitmap.GetPixel(0, 0).ToArgb() == label.BackColor.ToArgb(), "streaming label leaves no stale background");
                        }
                    }
                    using (Bitmap bitmap = new Bitmap(Get<TelemetryChart>(form, "_chart").Width,
                        Get<TelemetryChart>(form, "_chart").Height))
                        Get<TelemetryChart>(form, "_chart").DrawToBitmap(bitmap, Get<TelemetryChart>(form, "_chart").ClientRectangle);
                }
                watch.Stop();
                Assert(parentPaints == 0, "continuous readout painting must not replay surrounding panels");
                Assert(buffer.Total == 10000, "continuous refresh preserves ingestion count");
                /** 每一轮变化都应实际更新累计读数。 */
                Assert(cumulativeInvalidations == 200, "continuous refresh updates cumulative values on every checked frame");
                Console.WriteLine("Continuous paint: 200 refreshes / 10,000 samples; parent replay count=" + parentPaints +
                    "; elapsed=" + watch.ElapsedMilliseconds + " ms.");
                page.Dock = DockStyle.Fill; form.Controls.Add(page);
                Get<Label>(form, "_headerStateLabel").Text = "绘制检查 · 合成数据";
                Render(form, 1920, 1080, "dashboard-streaming.png");
                Render(form, 3756, 2119, "dashboard-streaming-4k.png");
            }
        }

        private static void Render(DashboardForm form, int width, int height, string name)
        {
            form.ClientSize = new Size(width, height);
            Control page = form.Controls[0];
            form.Controls.Remove(page);
            page.Dock = DockStyle.None;
            page.Bounds = new Rectangle(0, 0, width, height);
            Layout(page);
            Application.DoEvents();
            TelemetryChart chart = Get<TelemetryChart>(form, "_chart");
            Assert(chart.Width > 300 && chart.Height >= 100, "chart has usable space");
            using (Bitmap bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
            {
                page.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.ClientSize));
                bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name), ImageFormat.Png);
            }
            foreach (Control child in Descendants(page))
            {
                if (!(child is ActionButton) && !(child is ComboBox) && !(child is ProtocolChip)) continue;
                Assert(child.Parent.ClientRectangle.Contains(child.Bounds), "control contained: " + child.Text +
                    " bounds=" + child.Bounds + " parent=" + child.Parent.ClientRectangle);
            }
            page.Dock = DockStyle.Fill;
            form.Controls.Add(page);
        }

        private static void Layout(Control control)
        {
            control.CreateControl(); control.PerformLayout();
            foreach (Control child in control.Controls) Layout(child);
        }

        private static System.Collections.Generic.IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                yield return control;
                foreach (Control child in Descendants(control)) yield return child;
            }
        }

        private static T Get<T>(object target, string name) { return (T)target.GetType().GetField(name, PrivateInstance).GetValue(target); }
        private static void Set(object target, string name, object value) { target.GetType().GetField(name, PrivateInstance).SetValue(target, value); }
        private static void Invoke(object target, string name, params object[] args) { target.GetType().GetMethod(name, PrivateInstance).Invoke(target, args); }
        private static void Assert(bool value, string message) { _assertions++; if (!value) throw new InvalidOperationException("Check failed: " + message); }
    }
}
