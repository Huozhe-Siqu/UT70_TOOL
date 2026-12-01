using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace UT70Dashboard
{
    /// <summary>在系统任务栏内显示 UT70 实时电流。</summary>
    internal sealed class TaskbarWidget : Form
    {
        /// <summary>枚举窗口时调用的回调。</summary>
        /// <param name="window">当前窗口句柄。</param>
        /// <param name="parameter">调用方传入的参数。</param>
        /// <returns>继续枚举时返回真。</returns>
        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        /// <summary>系统窗口的矩形边界。</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            /// <summary>矩形左边界。</summary>
            public int Left;
            /// <summary>矩形上边界。</summary>
            public int Top;
            /// <summary>矩形右边界。</summary>
            public int Right;
            /// <summary>矩形下边界。</summary>
            public int Bottom;
        }

        /// <summary>Windows 显示设备及显示器接口的枚举信息。</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            /// <summary>结构体的字节长度。</summary>
            public int Size;
            /// <summary>显示设备名称。</summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            /// <summary>设备描述。</summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            /// <summary>设备的活动状态。</summary>
            public int Flags;
            /// <summary>显示器的设备接口标识。</summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceId;
            /// <summary>设备注册表路径。</summary>
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        /// <summary>分层窗口使用的原生点坐标。</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            /// <summary>横坐标。</summary>
            public int X;
            /// <summary>纵坐标。</summary>
            public int Y;
        }

        /// <summary>分层窗口使用的原生尺寸。</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeSize
        {
            /// <summary>宽度。</summary>
            public int Width;
            /// <summary>高度。</summary>
            public int Height;
        }

        /// <summary>指定分层窗口的逐像素透明混合方式。</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BlendFunction
        {
            /// <summary>颜色混合操作。</summary>
            public byte Operation;
            /// <summary>保留字段。</summary>
            public byte Flags;
            /// <summary>整张图像的不透明度。</summary>
            public byte Alpha;
            /// <summary>启用逐像素透明度。</summary>
            public byte Format;
        }

        /// <summary>枚举桌面顶层窗口。</summary>
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        /// <summary>枚举指定窗口的子窗口。</summary>
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr parameter);
        /// <summary>读取窗口类名。</summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
        /// <summary>判断窗口是否可见。</summary>
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        /// <summary>判断窗口句柄是否有效。</summary>
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);
        /// <summary>读取窗口的屏幕坐标。</summary>
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);
        /// <summary>读取当前窗口的父窗口。</summary>
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
        /// <summary>设置任务栏子窗口的父窗口。</summary>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr window, IntPtr parent);
        /// <summary>读取窗口样式。</summary>
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);
        /// <summary>更新窗口样式。</summary>
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr window, int index, int value);
        /// <summary>获取屏幕的设备上下文。</summary>
        /// <param name="window">目标窗口；空句柄表示屏幕。</param>
        /// <returns>屏幕设备上下文。</returns>
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);
        /// <summary>释放屏幕设备上下文。</summary>
        /// <param name="window">获取上下文时使用的窗口。</param>
        /// <param name="deviceContext">需要释放的设备上下文。</param>
        /// <returns>成功时返回非零值。</returns>
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr deviceContext);
        /// <summary>创建兼容屏幕的内存设备上下文。</summary>
        /// <param name="deviceContext">参考设备上下文。</param>
        /// <returns>创建的内存设备上下文。</returns>
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr deviceContext);
        /// <summary>释放内存设备上下文。</summary>
        /// <param name="deviceContext">需要释放的设备上下文。</param>
        /// <returns>成功时返回真。</returns>
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr deviceContext);
        /// <summary>为设备上下文选择位图。</summary>
        /// <param name="deviceContext">目标设备上下文。</param>
        /// <param name="objectHandle">需要选择的图形对象。</param>
        /// <returns>先前选中的图形对象。</returns>
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr deviceContext, IntPtr objectHandle);
        /// <summary>释放原生图形对象。</summary>
        /// <param name="objectHandle">需要释放的对象。</param>
        /// <returns>成功时返回真。</returns>
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr objectHandle);
        /// <summary>使用逐像素透明度更新任务栏子窗口。</summary>
        /// <param name="window">需要更新的窗口。</param>
        /// <param name="screen">屏幕设备上下文。</param>
        /// <param name="destination">目标位置；空值表示保持当前位置。</param>
        /// <param name="size">图像和窗口尺寸。</param>
        /// <param name="source">包含位图的内存设备上下文。</param>
        /// <param name="sourcePoint">位图起始坐标。</param>
        /// <param name="colorKey">未使用的透明色键。</param>
        /// <param name="blend">逐像素透明混合参数。</param>
        /// <param name="flags">分层窗口更新方式。</param>
        /// <returns>成功时返回真。</returns>
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, IntPtr destination, ref NativeSize size,
            IntPtr source, ref NativePoint sourcePoint, int colorKey, ref BlendFunction blend, int flags);
        /// <summary>定位任务栏子窗口。</summary>
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        /// <summary>获取窗口所在显示器。</summary>
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        /// <summary>枚举显示设备或指定显示设备下的显示器。</summary>
        /// <param name="device">需要查询的显示设备名称。</param>
        /// <param name="number">显示器在该设备下的序号。</param>
        /// <param name="display">接收设备信息的结构体。</param>
        /// <param name="flags">请求返回显示器设备接口标识。</param>
        /// <returns>成功读取设备信息时返回真。</returns>
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string device, uint number, ref DisplayDevice display, uint flags);
        /// <summary>获取窗口的 DPI 意识上下文。</summary>
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
        /// <summary>临时切换当前线程的 DPI 意识上下文。</summary>
        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        /// <summary>获取 DPI 意识上下文对应的模式。</summary>
        [DllImport("user32.dll")]
        private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
        /// <summary>获取任务栏窗口的 DPI。</summary>
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);

        /// <summary>当前嵌入的系统任务栏。</summary>
        private readonly IntPtr _taskbar;
        /// <summary>用于避免遮挡主程序的恢复操作。</summary>
        private readonly Action _showMain;
        /// <summary>用户需要时显示原有悬浮窗。</summary>
        private readonly Action _showFloating;
        /// <summary>定期跟随任务栏和其他图标的位置。</summary>
        private readonly Timer _positionTimer;
        /// <summary>显示完整读数的悬停提示。</summary>
        private readonly ToolTip _tooltip;
        /// <summary>任务栏读数的右键菜单。</summary>
        private readonly ContextMenuStrip _menu;
        /// <summary>最近一次有效电流文字。</summary>
        private string _currentText = "-- A";
        /// <summary>任务栏显示的整数电流文字。</summary>
        private string _integerCurrentText = "-- A";
        /// <summary>最近一次累计电量文字。</summary>
        private string _chargeText = "-- Ah";
        /// <summary>连接或数据不可用时显示的状态。</summary>
        private string _statusText = "未连接";
        /// <summary>任务栏是否为纵向布局。</summary>
        private bool _vertical;
        /// <summary>任务栏对应的物理缩放比例。</summary>
        private float _scale = 1F;
        /// <summary>当前系统任务栏主题对应的前景色。</summary>
        private Color _ink = ReadTaskbarInk();

        /// <summary>读取当前任务栏区域展示的文字。</summary>
        public string DisplayText { get { return _statusText.Length == 0 ? _integerCurrentText : _statusText; } }
        /// <summary>判断窗口是否仍然嵌入有效任务栏。</summary>
        public bool IsEmbedded
        {
            get { return !IsDisposed && !Disposing && IsHandleCreated && IsWindow(_taskbar) && GetParent(Handle) == _taskbar; }
        }

        /// <summary>初始化任务栏读数控件。</summary>
        /// <param name="taskbar">目标系统任务栏句柄。</param>
        /// <param name="showMain">打开主窗口的操作。</param>
        /// <param name="showFloating">显示原有悬浮窗的操作。</param>
        private TaskbarWidget(IntPtr taskbar, Action showMain, Action showFloating)
        {
            /** 保存目标任务栏和用户操作。 */
            _taskbar = taskbar;
            /** 保存打开主窗口的操作。 */
            _showMain = showMain;
            /** 保存打开原有悬浮窗的操作。 */
            _showFloating = showFloating;
            /** 使用无边框窗口作为任务栏子窗口。 */
            FormBorderStyle = FormBorderStyle.None;
            /** 允许窗口小于系统默认的普通窗口最小尺寸。 */
            MinimumSize = new Size(1, 1);
            /** 读数本身不创建独立任务栏按钮。 */
            ShowInTaskbar = false;
            /** 位置由系统任务栏决定。 */
            StartPosition = FormStartPosition.Manual;
            /** 辅助技术可读取控件名称。 */
            AccessibleName = "UT70 充电电流";
            /** 初始化辅助技术可读取的状态。 */
            AccessibleDescription = DisplayText;
            /** 电流变化时使用双缓冲绘制。 */
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            /** 创建完整读数的悬停提示。 */
            _tooltip = new ToolTip();
            /** 创建任务栏图标的操作菜单。 */
            _menu = new ContextMenuStrip();
            /** 创建打开主窗口的菜单项。 */
            ToolStripMenuItem openItem = new ToolStripMenuItem("打开 UT70 主窗口");
            /** 选择菜单项时恢复主窗口。 */
            openItem.Click += delegate { if (_showMain != null) _showMain(); };
            /** 加入打开主窗口的入口。 */
            _menu.Items.Add(openItem);
            /** 创建显示原有悬浮窗的菜单项。 */
            ToolStripMenuItem floatingItem = new ToolStripMenuItem("显示悬浮窗");
            /** 选择菜单项时显示原有悬浮窗。 */
            floatingItem.Click += delegate { if (_showFloating != null) _showFloating(); };
            /** 加入悬浮窗入口。 */
            _menu.Items.Add(floatingItem);
            /** 双击任务栏读数时恢复主窗口。 */
            MouseDoubleClick += delegate { if (_showMain != null) _showMain(); };
            /** 右键显示操作菜单。 */
            MouseUp += delegate(object sender, MouseEventArgs e)
            {
                /** 仅响应鼠标右键。 */
                if (e.Button == MouseButtons.Right) _menu.Show(this, e.Location);
            };
            /** 初始化提示文字。 */
            UpdateTooltip();
            /** 定时跟随任务栏布局和主题。 */
            _positionTimer = new Timer { Interval = 1000 };
            /** 任务栏移动后重新计算位置。 */
            _positionTimer.Tick += delegate
            {
                /** 暂时没有可用空间时隐藏读数，避免遮挡其他任务栏内容。 */
                if (!UpdatePlacement() && !IsDisposed) Hide();
            };
        }

        /// <summary>在合适的系统任务栏内创建电流读数。</summary>
        /// <param name="owner">主窗口句柄，用于选择显示器。</param>
        /// <param name="showMain">打开主窗口的操作。</param>
        /// <param name="showFloating">显示原有悬浮窗的操作。</param>
        /// <returns>成功时返回任务栏控件，否则返回空。</returns>
        public static TaskbarWidget TryCreate(IntPtr owner, Action showMain, Action showFloating)
        {
            /** 没有指定屏幕时保持原有任务栏选择规则。 */
            return TryCreate(owner, showMain, showFloating, String.Empty, String.Empty);
        }

        /// <summary>在优先显示器的任务栏创建读数，目标暂时不可用时允许回退。</summary>
        /// <param name="owner">主窗口句柄，用于选择临时回退任务栏。</param>
        /// <param name="showMain">打开主窗口的操作。</param>
        /// <param name="showFloating">显示原有悬浮窗的操作。</param>
        /// <param name="preferredInterfaceId">原目标显示器的接口标识。</param>
        /// <param name="preferredDeviceName">接口标识不可用时使用的设备名称。</param>
        /// <returns>成功时返回任务栏控件，否则返回空。</returns>
        internal static TaskbarWidget TryCreate(IntPtr owner, Action showMain, Action showFloating,
            string preferredInterfaceId, string preferredDeviceName)
        {
            /** 查找适合放置读数的系统任务栏。 */
            IntPtr taskbar = FindTaskbar(owner, preferredInterfaceId, preferredDeviceName);
            /** 系统任务栏不可用时由调用方使用悬浮窗。 */
            if (taskbar == IntPtr.Zero) return null;
            /** 跟随目标任务栏的 DPI 意识创建子窗口。 */
            IntPtr previousContext = IntPtr.Zero;
            /** 跟踪尚未交付的控件，失败时及时释放。 */
            TaskbarWidget widget = null;
            try
            {
                /** 临时切换线程上下文，避免影响主窗口的 DPI 设置。 */
                previousContext = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(taskbar));
                /** 系统不支持切换时不尝试跨 DPI 嵌入。 */
                if (previousContext == IntPtr.Zero) return null;
                /** 在任务栏上下文中创建控件和原生句柄。 */
                widget = new TaskbarWidget(taskbar, showMain, showFloating);
                /** 提前创建句柄以设置原生窗口样式。 */
                IntPtr window = widget.Handle;
                /** 将无边框顶层窗口改为真正的子窗口。 */
                int style = GetWindowLong(window, -16);
                /** 清除弹出窗口样式并设置子窗口样式。 */
                SetWindowLong(window, -16, (style & unchecked((int)0x7fffffff)) | 0x40000000);
                /** 启用分层绘制和不抢占焦点的窗口样式。 */
                SetWindowLong(window, -20, GetWindowLong(window, -20) | 0x00080000 | 0x08000000);
                /** 将控件嵌入系统任务栏。 */
                SetParent(window, taskbar);
                /** 父窗口未设置成功时放弃嵌入。 */
                if (GetParent(window) != taskbar) throw new InvalidOperationException("无法嵌入系统任务栏");
                /** 显示子窗口并定位到可用空间。 */
                widget.Show();
                /** 没有安全空间时回退到悬浮窗。 */
                if (!widget.UpdatePlacement()) throw new InvalidOperationException("任务栏没有可用空间");
                /** 开始跟随任务栏布局变化。 */
                widget._positionTimer.Start();
                /** 创建成功后由调用方管理窗口生命周期。 */
                return widget;
            }
            catch (Exception)
            {
                /** 创建失败时只释放本程序创建的窗口。 */
                if (widget != null) widget.Dispose();
                /** 让调用方使用原有悬浮窗。 */
                return null;
            }
            finally
            {
                /** 恢复线程原来的 DPI 意识，不改变主窗口缩放。 */
                if (previousContext != IntPtr.Zero) SetThreadDpiAwarenessContext(previousContext);
            }
        }

        /// <summary>读取窗口的 DPI 意识模式。</summary>
        /// <param name="window">需要检查的窗口句柄。</param>
        /// <returns>系统返回的 DPI 意识模式。</returns>
        internal static int GetWindowAwareness(IntPtr window)
        {
            /** 使用窗口自身的上下文判断缩放模式。 */
            return GetAwarenessFromDpiAwarenessContext(GetWindowDpiAwarenessContext(window));
        }

        /// <summary>更新测得的电流和累计电量。</summary>
        /// <param name="current">带单位的电流读数。</param>
        /// <param name="charge">带单位的累计电量读数。</param>
        public void SetReadings(string current, string charge)
        {
            /** 空引用统一替换为空文字。 */
            string nextCurrent = current ?? String.Empty;
            /** 空引用统一替换为空文字。 */
            string nextCharge = charge ?? String.Empty;
            /** 内容未变化时不重复重绘。 */
            if (_currentText == nextCurrent && _chargeText == nextCharge) return;
            /** 记录更新前实际显示的读数或状态。 */
            string previousDisplay = DisplayText;
            /** 保存最新电流。 */
            _currentText = nextCurrent;
            /** 任务栏只显示四舍五入后的整数。 */
            _integerCurrentText = FormatIntegerCurrent(nextCurrent);
            /** 保存最新累计电量。 */
            _chargeText = nextCharge;
            /** 同步可访问文字和悬停提示。 */
            UpdateTooltip();
            /** 整数读数未变化时不重复绘制任务栏。 */
            if (DisplayText != previousDisplay) UpdateLayeredContent();
        }

        /// <summary>将带单位的电流读数转换为整数显示。</summary>
        /// <param name="current">保留完整精度的电流读数。</param>
        /// <returns>四舍五入后的电流文字；无法解析时保留原文。</returns>
        private static string FormatIntegerCurrent(string current)
        {
            /** 查找数值和单位之间的空格。 */
            int separator = current.LastIndexOf(' ');
            /** 缺少数值或单位时保持原样。 */
            if (separator <= 0 || separator == current.Length - 1) return current;
            /** 接收按照固定小数点格式解析的电流。 */
            double value;
            /** 非数字或特殊值保持原样。 */
            if (!Double.TryParse(current.Substring(0, separator), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                Double.IsNaN(value) || Double.IsInfinity(value)) return current;
            /** 四舍五入为整数并保留原来的单位。 */
            return Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) +
                current.Substring(separator);
        }

        /// <summary>更新连接状态或数据超时状态。</summary>
        /// <param name="status">状态文字；空字符串表示数据有效。</param>
        public void SetStatus(string status)
        {
            /** 空引用统一表示数据有效。 */
            string next = status ?? String.Empty;
            /** 状态未变化时不重复重绘。 */
            if (_statusText == next) return;
            /** 保存当前状态。 */
            _statusText = next;
            /** 同步可访问文字和悬停提示。 */
            UpdateTooltip();
            /** 立即更新透明图层中的连接状态。 */
            UpdateLayeredContent();
        }

        /// <summary>更新完整读数的悬停提示。</summary>
        private void UpdateTooltip()
        {
            /** 辅助技术和任务栏使用相同的有效文字。 */
            AccessibleDescription = DisplayText;
            /** 有数据时显示完整电流与累计电量。 */
            string text = _statusText.Length == 0 ? "电流 " + _currentText + " | 电量 " + _chargeText : "UT70 · " + _statusText;
            /** 更新鼠标悬停提示。 */
            _tooltip.SetToolTip(this, text);
        }

        /// <summary>获取当前任务栏所在的显示器。</summary>
        internal Screen TaskbarScreen
        {
            /** 使用系统任务栏的窗口句柄确定所属显示器。 */
            get { return Screen.FromHandle(_taskbar); }
        }

        /// <summary>判断现有任务栏宿主是否仍位于可用的目标显示器。</summary>
        /// <param name="preferredInterfaceId">原目标显示器接口标识。</param>
        /// <param name="preferredDeviceName">接口标识缺失时使用的设备名称。</param>
        /// <returns>当前宿主仍可使用时返回真。</returns>
        internal bool IsUsableOnPreferredScreen(string preferredInterfaceId, string preferredDeviceName)
        {
            /** 检查当前任务栏句柄是否仍存在并且可见。 */
            bool valid = !IsDisposed && !Disposing && IsHandleCreated && IsWindow(_taskbar) && IsWindowVisible(_taskbar);
            /** 同时检查读数窗口是否仍然属于该任务栏。 */
            bool attached = valid && GetParent(Handle) == _taskbar;
            /** 已失效的句柄无需继续查询显示器。 */
            if (!valid || !attached) return false;
            /** 查找目标显示器当前的任务栏。 */
            IntPtr preferred = FindPreferredTaskbar(EnumerateTaskbars(), preferredInterfaceId, preferredDeviceName);
            /** 目标暂不可用时继续使用现有回退任务栏。 */
            return IsEmbeddedOnPreferredScreen(valid, attached, preferred != IntPtr.Zero, preferred == _taskbar);
        }

        /// <summary>判断有效宿主是否需要因目标任务栏恢复而重建。</summary>
        /// <param name="valid">任务栏句柄是否仍然有效。</param>
        /// <param name="attached">读数窗口是否仍然嵌入该任务栏。</param>
        /// <param name="preferredAvailable">原目标显示器是否存在可用任务栏。</param>
        /// <param name="onPreferred">当前宿主是否为目标显示器任务栏。</param>
        /// <returns>可以继续使用当前宿主时返回真。</returns>
        private static bool IsEmbeddedOnPreferredScreen(bool valid, bool attached, bool preferredAvailable, bool onPreferred)
        {
            /** 目标恢复后只接受原目标任务栏，缺席时允许回退。 */
            return valid && attached && (!preferredAvailable || onPreferred);
        }

        /// <summary>读取显示器的设备接口标识，避免依赖可能重新分配的显示器编号。</summary>
        /// <param name="screen">需要识别的活动显示器。</param>
        /// <returns>显示器接口标识；系统未提供时返回空字符串。</returns>
        internal static string GetScreenInterfaceIdentifier(Screen screen)
        {
            /** 缺少显示器时无法查询接口标识。 */
            if (screen == null) return String.Empty;
            /** 枚举该显示设备下的活动显示器。 */
            for (uint index = 0; index < 32; index++)
            {
                /** 每次查询均初始化正确的结构体长度。 */
                DisplayDevice display = new DisplayDevice();
                /** Windows 要求调用方设置结构体长度。 */
                display.Size = Marshal.SizeOf(typeof(DisplayDevice));
                /** 请求设备接口名称，枚举结束时停止。 */
                if (!EnumDisplayDevices(screen.DeviceName, index, ref display, 1)) break;
                /** 只使用当前活动显示器的非空接口标识。 */
                if ((display.Flags & 1) != 0 && !String.IsNullOrEmpty(display.DeviceId)) return display.DeviceId;
            }
            /** 没有可用接口标识时由调用方兼容旧设备名称。 */
            return String.Empty;
        }

        /// <summary>按稳定接口标识或旧设置中的设备名称查找目标显示器。</summary>
        /// <param name="preferredInterfaceId">原目标显示器接口标识。</param>
        /// <param name="preferredDeviceName">仅在接口标识缺失时使用的名称。</param>
        /// <param name="interfaceIds">当前显示器的接口标识。</param>
        /// <param name="deviceNames">当前显示器的设备名称。</param>
        /// <returns>匹配的显示器下标；不存在时返回负数。</returns>
        private static int FindPreferredScreenIndex(string preferredInterfaceId, string preferredDeviceName,
            string[] interfaceIds, string[] deviceNames)
        {
            /** 有稳定接口标识时不允许复用的显示器名称冒充原目标。 */
            if (!String.IsNullOrEmpty(preferredInterfaceId))
            {
                /** 按接口标识查找当前活动显示器。 */
                for (int index = 0; index < interfaceIds.Length; index++)
                    if (String.Equals(preferredInterfaceId, interfaceIds[index], StringComparison.OrdinalIgnoreCase)) return index;
                /** 目标暂时缺席时保持未匹配状态。 */
                return -1;
            }
            /** 旧设置没有接口标识时允许使用设备名称兼容。 */
            if (!String.IsNullOrEmpty(preferredDeviceName))
            {
                /** 查找与旧设置相同的设备名称。 */
                for (int index = 0; index < deviceNames.Length; index++)
                    if (String.Equals(preferredDeviceName, deviceNames[index], StringComparison.OrdinalIgnoreCase)) return index;
            }
            /** 没有匹配显示器时交由调用方使用临时回退。 */
            return -1;
        }

        /// <summary>根据原目标标识查找当前仍连接的显示器。</summary>
        /// <param name="preferredInterfaceId">原目标显示器接口标识。</param>
        /// <param name="preferredDeviceName">兼容旧设置的显示设备名称。</param>
        /// <returns>找到的活动显示器；不存在时返回空。</returns>
        internal static Screen FindPreferredScreen(string preferredInterfaceId, string preferredDeviceName)
        {
            /** 读取当前活动显示器列表。 */
            Screen[] screens = Screen.AllScreens;
            /** 为每台显示器收集稳定接口标识。 */
            string[] interfaceIds = new string[screens.Length];
            /** 同时收集兼容旧设置的设备名称。 */
            string[] names = new string[screens.Length];
            /** 一次遍历建立同序的标识列表。 */
            for (int index = 0; index < screens.Length; index++)
            {
                /** 查询当前显示器接口标识。 */
                interfaceIds[index] = GetScreenInterfaceIdentifier(screens[index]);
                /** 保存对应的显示设备名称。 */
                names[index] = screens[index].DeviceName;
            }
            /** 优先按接口标识匹配显示器。 */
            int selected = FindPreferredScreenIndex(preferredInterfaceId, preferredDeviceName, interfaceIds, names);
            /** 仅返回实际找到的活动显示器。 */
            return selected < 0 ? null : screens[selected];
        }

        /// <summary>枚举当前可见的系统主任务栏和副任务栏。</summary>
        /// <returns>当前可用的任务栏窗口句柄。</returns>
        private static List<IntPtr> EnumerateTaskbars()
        {
            /** 收集桌面上的主任务栏和副任务栏。 */
            List<IntPtr> taskbars = new List<IntPtr>();
            /** 枚举系统顶层窗口。 */
            EnumWindows(delegate(IntPtr window, IntPtr parameter)
            {
                /** 读取窗口类名以识别系统任务栏。 */
                string name = WindowClass(window);
                /** 忽略不可见或非任务栏窗口。 */
                if (IsWindowVisible(window) && (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")) taskbars.Add(window);
                /** 继续枚举其他显示器的任务栏。 */
                return true;
            }, IntPtr.Zero);
            /** 返回本次枚举得到的任务栏。 */
            return taskbars;
        }

        /// <summary>查找原目标显示器当前对应的任务栏。</summary>
        /// <param name="taskbars">已枚举的可见任务栏。</param>
        /// <param name="preferredInterfaceId">原目标显示器接口标识。</param>
        /// <param name="preferredDeviceName">接口标识缺失时使用的名称。</param>
        /// <returns>目标任务栏句柄；目标不可用时返回空句柄。</returns>
        private static IntPtr FindPreferredTaskbar(List<IntPtr> taskbars, string preferredInterfaceId, string preferredDeviceName)
        {
            /** 没有首选目标时不限制原有选择规则。 */
            if (String.IsNullOrEmpty(preferredInterfaceId) && String.IsNullOrEmpty(preferredDeviceName)) return IntPtr.Zero;
            /** 根据稳定标识查找当前活动显示器。 */
            Screen preferred = FindPreferredScreen(preferredInterfaceId, preferredDeviceName);
            /** 目标离线时不使用可能已被重分配的 DISPLAY 名称。 */
            if (preferred == null) return IntPtr.Zero;
            /** 使用窗口当前所属显示器查找对应任务栏。 */
            foreach (IntPtr taskbar in taskbars)
                if (String.Equals(Screen.FromHandle(taskbar).DeviceName, preferred.DeviceName,
                    StringComparison.OrdinalIgnoreCase)) return taskbar;
            /** 系统尚未为目标显示器创建任务栏。 */
            return IntPtr.Zero;
        }

        /// <summary>查找目标任务栏，未指定目标时优先靠近现有电池读数。</summary>
        /// <param name="owner">主窗口句柄。</param>
        /// <param name="preferredInterfaceId">原目标显示器接口标识。</param>
        /// <param name="preferredDeviceName">接口标识不可用时使用的设备名称。</param>
        /// <returns>目标任务栏句柄；未找到时返回空句柄。</returns>
        private static IntPtr FindTaskbar(IntPtr owner, string preferredInterfaceId, string preferredDeviceName)
        {
            /** 收集桌面上的主任务栏和副任务栏。 */
            List<IntPtr> taskbars = EnumerateTaskbars();
            /** 原目标任务栏可用时始终优先使用。 */
            IntPtr preferred = FindPreferredTaskbar(taskbars, preferredInterfaceId, preferredDeviceName);
            /** 找到原目标后不受主窗口和电池图标迁移影响。 */
            if (preferred != IntPtr.Zero) return preferred;
            /** 优先选择用户截图中电池图标所在的任务栏。 */
            foreach (IntPtr taskbar in taskbars) if (FindChild(taskbar, "WirelessBatteryWidget") != IntPtr.Zero) return taskbar;
            /** 未找到电池图标时优先选择主窗口所在显示器。 */
            IntPtr ownerMonitor = owner == IntPtr.Zero ? IntPtr.Zero : MonitorFromWindow(owner, 2);
            /** 查找与主窗口位于同一显示器的任务栏。 */
            foreach (IntPtr taskbar in taskbars)
                if (ownerMonitor != IntPtr.Zero && MonitorFromWindow(taskbar, 2) == ownerMonitor) return taskbar;
            /** 没有同屏任务栏时使用系统找到的第一个任务栏。 */
            return taskbars.Count == 0 ? IntPtr.Zero : taskbars[0];
        }

        /// <summary>查找任务栏内可见的指定类子窗口。</summary>
        /// <param name="parent">任务栏窗口句柄。</param>
        /// <param name="className">需要查找的窗口类名。</param>
        /// <returns>找到的窗口句柄；不存在时返回空句柄。</returns>
        private static IntPtr FindChild(IntPtr parent, string className)
        {
            /** 保存找到的第一个匹配窗口。 */
            IntPtr found = IntPtr.Zero;
            /** 枚举任务栏的子窗口。 */
            EnumChildWindows(parent, delegate(IntPtr window, IntPtr parameter)
            {
                /** 仅使用可见的目标窗口。 */
                if (IsWindowVisible(window) && WindowClass(window) == className) { found = window; return false; }
                /** 继续查找其他子窗口。 */
                return true;
            }, IntPtr.Zero);
            /** 返回查找结果。 */
            return found;
        }

        /// <summary>读取原生窗口类名。</summary>
        /// <param name="window">需要检查的窗口句柄。</param>
        /// <returns>窗口类名。</returns>
        private static string WindowClass(IntPtr window)
        {
            /** 创建类名缓冲区。 */
            StringBuilder name = new StringBuilder(256);
            /** 读取系统窗口类名。 */
            GetClassName(window, name, name.Capacity);
            /** 返回可比较的类名文字。 */
            return name.ToString();
        }

        /// <summary>跟随任务栏和其他图标更新显示位置。</summary>
        /// <returns>成功定位时返回真。</returns>
        private bool UpdatePlacement()
        {
            /** 任务栏重启后停止操作失效窗口。 */
            if (!IsEmbedded) return false;
            /** 临时切换到目标任务栏的 DPI 上下文。 */
            IntPtr previousContext = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(_taskbar));
            /** 切换失败时保留当前窗口位置。 */
            if (previousContext == IntPtr.Zero) return false;
            try
            {
                /** 读取任务栏的物理屏幕坐标。 */
                NativeRect taskbarBounds;
                /** 无法读取任务栏位置时停止本次更新。 */
                if (!GetWindowRect(_taskbar, out taskbarBounds)) return false;
                /** 根据任务栏尺寸判断纵向或横向布局。 */
                _vertical = taskbarBounds.Bottom - taskbarBounds.Top > taskbarBounds.Right - taskbarBounds.Left;
                /** 读取任务栏当前显示器的 DPI。 */
                uint dpi = GetDpiForWindow(_taskbar);
                /** 将物理尺寸换算为与示例图标一致的大小。 */
                _scale = dpi == 0 ? 1F : dpi / 96F;
                /** 优先紧邻现有电池读数。 */
                IntPtr anchor = FindChild(_taskbar, "WirelessBatteryWidget");
                /** 没有电池读数时放在系统通知区域之前。 */
                if (anchor == IntPtr.Zero) anchor = FindChild(_taskbar, "TrayNotifyWnd");
                /** 默认在任务栏末端为系统时钟预留空间。 */
                int anchorPosition = _vertical
                    ? taskbarBounds.Bottom - (int)Math.Round(86 * _scale)
                    : taskbarBounds.Right - (int)Math.Round(150 * _scale);
                /** 使用可见锚点的位置作为读数末端。 */
                NativeRect anchorBounds;
                /** 根据布局选择锚点的左边或上边。 */
                if (anchor != IntPtr.Zero && GetWindowRect(anchor, out anchorBounds))
                    anchorPosition = _vertical ? anchorBounds.Top : anchorBounds.Left;
                /** 纵向任务栏使用完整栏宽，横向任务栏使用适合电流文字的宽度。 */
                int width = _vertical ? taskbarBounds.Right - taskbarBounds.Left : (int)Math.Round(90 * _scale);
                /** 纵向任务栏为较大文字保留足够高度，横向任务栏使用完整栏高。 */
                int height = _vertical ? (int)Math.Round(40 * _scale) : taskbarBounds.Bottom - taskbarBounds.Top;
                /** 在相邻图标之间保留少量间距。 */
                int gap = Math.Max(1, (int)Math.Round(2 * _scale));
                /** 从锚点之前开始寻找可用位置。 */
                int position = anchorPosition - (_vertical ? height : width) - gap;
                /** 记录任务栏起点以限制搜索范围。 */
                int start = _vertical ? taskbarBounds.Top : taskbarBounds.Left;
                /** 默认尚未找到不遮挡其他窗口的位置。 */
                bool available = false;
                /** 保存最终屏幕坐标。 */
                Rectangle target = Rectangle.Empty;
                /** 逐项向任务栏起点搜索空闲空间。 */
                while (position >= start)
                {
                    /** 构建当前候选区域的屏幕坐标。 */
                    target = _vertical
                        ? new Rectangle(taskbarBounds.Left, position, width, height)
                        : new Rectangle(position, taskbarBounds.Top, width, height);
                    /** 不遮挡其他原生任务栏窗口时使用该位置。 */
                    if (!IntersectsOtherWindows(target)) { available = true; break; }
                    /** 当前区域被占用时继续向前寻找。 */
                    position -= (_vertical ? height : width) + gap;
                }
                /** 没有可用空间时不遮挡其他任务栏内容。 */
                if (!available) return false;
                /** 空间恢复后同步 WinForms 的可见状态。 */
                if (!Visible) Show();
                /** 转换成任务栏客户区坐标并保持控件位于任务栏内容之上。 */
                bool positioned = SetWindowPos(Handle, IntPtr.Zero, target.Left - taskbarBounds.Left,
                    target.Top - taskbarBounds.Top, target.Width, target.Height, 0x0010 | 0x0040);
                /** 根据系统浅色或深色任务栏更新文字颜色。 */
                _ink = ReadTaskbarInk();
                /** 同步透明画面并返回实际定位结果。 */
                return positioned && UpdateLayeredContent();
            }
            finally
            {
                /** 恢复原线程上下文，避免影响主界面。 */
                SetThreadDpiAwarenessContext(previousContext);
            }
        }

        /// <summary>检查候选区域是否遮挡其他任务栏窗口。</summary>
        /// <param name="candidate">屏幕坐标中的候选区域。</param>
        /// <returns>与其他可见窗口重叠时返回真。</returns>
        private bool IntersectsOtherWindows(Rectangle candidate)
        {
            /** 默认没有发现重叠。 */
            bool occupied = false;
            /** 枚举任务栏中的原生子窗口。 */
            EnumChildWindows(_taskbar, delegate(IntPtr window, IntPtr parameter)
            {
                /** 忽略本控件及不可见窗口。 */
                if (window == Handle || !IsWindowVisible(window)) return true;
                /** 读取窗口类名以跳过铺满任务栏的系统绘图层。 */
                string name = WindowClass(window);
                /** 系统内容桥本身不代表具体图标。 */
                if (name.StartsWith("Windows.UI.", StringComparison.Ordinal) || name == "TrayDummySearchControl") return true;
                /** 读取其他子窗口的物理边界。 */
                NativeRect bounds;
                /** 无法读取或没有实际尺寸的窗口不占用空间。 */
                if (!GetWindowRect(window, out bounds) || bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) return true;
                /** 检查候选区域是否与已有内容重叠。 */
                if (candidate.IntersectsWith(Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom)))
                {
                    /** 记录占用并结束枚举。 */
                    occupied = true;
                    /** 无须继续检查其他窗口。 */
                    return false;
                }
                /** 继续检查其他窗口。 */
                return true;
            }, IntPtr.Zero);
            /** 返回碰撞检查结果。 */
            return occupied;
        }

        /// <summary>读取与系统任务栏主题匹配的前景色。</summary>
        /// <returns>当前主题对应的文字和图标颜色。</returns>
        private static Color ReadTaskbarInk()
        {
            try
            {
                /** 读取 Windows 当前的浅色或深色系统主题。 */
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    /** 未提供设置时使用浅色任务栏的深色文字。 */
                    object value = key == null ? null : key.GetValue("SystemUsesLightTheme");
                    /** 深色系统主题使用白色文字。 */
                    if (value is int && (int)value == 0) return Color.White;
                }
            }
            catch (Exception) { }
            /** 浅色系统主题使用深色文字。 */
            return Color.FromArgb(20, 20, 20);
        }

        /// <summary>将透明图标和读数提交到系统任务栏。</summary>
        /// <returns>透明图层更新成功时返回真。</returns>
        private bool UpdateLayeredContent()
        {
            /** 控件尚未嵌入或没有有效尺寸时跳过绘制。 */
            if (!IsEmbedded || ClientSize.Width <= 0 || ClientSize.Height <= 0) return false;
            /** 创建具有预乘透明通道的物理像素位图。 */
            using (Bitmap bitmap = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppPArgb))
            {
                /** 在透明位图上绘制图标和文字。 */
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    /** 极低的不透明度保留整块区域的鼠标操作，同时透出任务栏背景。 */
                    graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                    /** 绘制清晰的图标和实时读数。 */
                    DrawContent(graphics);
                }
                /** 获取与屏幕兼容的设备上下文。 */
                IntPtr screen = GetDC(IntPtr.Zero);
                /** 无法获取屏幕上下文时放弃本次更新。 */
                if (screen == IntPtr.Zero) return false;
                /** 保存内存上下文和位图句柄以便统一释放。 */
                IntPtr memory = IntPtr.Zero;
                /** 保存原生位图句柄。 */
                IntPtr nativeBitmap = IntPtr.Zero;
                /** 保存设备上下文先前选中的图形对象。 */
                IntPtr previousBitmap = IntPtr.Zero;
                try
                {
                    /** 创建内存设备上下文。 */
                    memory = CreateCompatibleDC(screen);
                    /** 创建失败时不提交画面。 */
                    if (memory == IntPtr.Zero) return false;
                    /** 将带透明通道的位图转换为原生位图。 */
                    nativeBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                    /** 将位图选入内存设备上下文。 */
                    previousBitmap = SelectObject(memory, nativeBitmap);
                    /** 选择失败时不提交画面。 */
                    if (previousBitmap == IntPtr.Zero || previousBitmap == new IntPtr(-1)) return false;
                    /** 设置与当前窗口一致的物理尺寸。 */
                    NativeSize size = new NativeSize { Width = bitmap.Width, Height = bitmap.Height };
                    /** 从位图左上角开始读取。 */
                    NativePoint sourcePoint = new NativePoint { X = 0, Y = 0 };
                    /** 按位图的逐像素透明度进行混合。 */
                    BlendFunction blend = new BlendFunction { Operation = 0, Flags = 0, Alpha = 255, Format = 1 };
                    /** 让系统直接将透明图层合成到任务栏。 */
                    return UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, memory, ref sourcePoint, 0, ref blend, 2);
                }
                finally
                {
                    /** 恢复原有图形对象后才能删除位图。 */
                    if (previousBitmap != IntPtr.Zero && previousBitmap != new IntPtr(-1)) SelectObject(memory, previousBitmap);
                    /** 释放原生位图。 */
                    if (nativeBitmap != IntPtr.Zero) DeleteObject(nativeBitmap);
                    /** 释放内存设备上下文。 */
                    if (memory != IntPtr.Zero) DeleteDC(memory);
                    /** 释放屏幕设备上下文。 */
                    ReleaseDC(IntPtr.Zero, screen);
                }
            }
        }

        /// <summary>在透明图层上绘制任务栏图标和读数。</summary>
        /// <param name="graphics">接收图标和文字的绘图对象。</param>
        private void DrawContent(Graphics graphics)
        {
            /** 平滑绘制电池图标。 */
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            /** 在透明背景上使用不带彩色边缘的文字抗锯齿。 */
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            /** 按任务栏 DPI 计算图标尺寸。 */
            int iconWidth = Math.Max(8, (int)Math.Round(10 * _scale));
            /** 按任务栏 DPI 计算图标高度。 */
            int iconHeight = Math.Max(12, (int)Math.Round(13 * _scale));
            /** 纵向时居中绘制图标，横向时靠左绘制。 */
            int iconX = _vertical ? (ClientSize.Width - iconWidth) / 2 : Math.Max(2, (int)Math.Round(3 * _scale));
            /** 纵向时靠上，横向时垂直居中。 */
            int iconY = _vertical ? Math.Max(2, (int)Math.Round(3 * _scale)) : (ClientSize.Height - iconHeight) / 2;
            /** 创建电池外框。 */
            Rectangle battery = new Rectangle(iconX, iconY, iconWidth, iconHeight);
            /** 使用主题文字颜色绘制图标和读数。 */
            using (SolidBrush brush = new SolidBrush(_ink))
            /** 使用适合 DPI 的线宽绘制电池轮廓。 */
            using (Pen pen = new Pen(_ink, Math.Max(1F, _scale)))
            /** 创建电池的圆角轮廓。 */
            using (GraphicsPath path = Ui.RoundRect(battery, Math.Max(1, (int)Math.Round(2 * _scale))))
            {
                /** 绘制电池外框。 */
                graphics.DrawPath(pen, path);
                /** 绘制电池上方电极。 */
                graphics.FillRectangle(brush, battery.X + battery.Width / 3, battery.Y - Math.Max(1, (int)_scale),
                    Math.Max(2, battery.Width / 3), Math.Max(1, (int)_scale));
                /** 绘制电池内部的闪电符号。 */
                Point[] bolt = new Point[]
                {
                    new Point(battery.Left + battery.Width * 6 / 10, battery.Top + battery.Height * 2 / 10),
                    new Point(battery.Left + battery.Width * 3 / 10, battery.Top + battery.Height * 6 / 10),
                    new Point(battery.Left + battery.Width * 5 / 10, battery.Top + battery.Height * 6 / 10),
                    new Point(battery.Left + battery.Width * 4 / 10, battery.Top + battery.Height * 9 / 10),
                    new Point(battery.Left + battery.Width * 8 / 10, battery.Top + battery.Height * 4 / 10),
                    new Point(battery.Left + battery.Width * 6 / 10, battery.Top + battery.Height * 4 / 10)
                };
                /** 填充闪电图案。 */
                graphics.FillPolygon(brush, bolt);
                /** 纵向时读数放在图标下方，横向时放在图标右侧。 */
                RectangleF textBounds = _vertical
                    ? new RectangleF(1, ClientSize.Height * 0.52F, ClientSize.Width - 2, ClientSize.Height * 0.48F)
                    : new RectangleF(battery.Right + 2 * _scale, 0, ClientSize.Width - battery.Right - 3 * _scale, ClientSize.Height);
                /** 使用紧凑的单行文字布局。 */
                using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                {
                    /** 数值水平居中。 */
                    format.Alignment = StringAlignment.Center;
                    /** 数值垂直居中。 */
                    format.LineAlignment = StringAlignment.Center;
                    /** 保持读数和单位在同一行。 */
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    /** 使用与任务栏缩放匹配的较大字号。 */
                    float size = 13F * _scale;
                    /** 尺寸不足时逐步缩小，保证数值和单位完整显示。 */
                    while (size > 5F * _scale)
                    {
                        /** 用实际字体和排版方式测量文字。 */
                        using (Font font = new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
                            if (graphics.MeasureString(DisplayText, font, Int32.MaxValue, format).Width <= textBounds.Width &&
                                font.GetHeight(graphics) <= textBounds.Height) break;
                        /** 每次缩小半个逻辑像素。 */
                        size -= 0.5F * _scale;
                    }
                    /** 创建适合当前可用空间的字体。 */
                    using (Font font = new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
                        /** 绘制电流或数据状态。 */
                        graphics.DrawString(DisplayText, font, brush, textBounds, format);
                }
            }
        }

        /// <summary>释放任务栏窗口及其附属资源。</summary>
        /// <param name="disposing">为真时释放托管资源。</param>
        protected override void Dispose(bool disposing)
        {
            /** 释放本控件创建的托管对象。 */
            if (disposing)
            {
                /** 停止并释放位置更新定时器。 */
                if (_positionTimer != null) _positionTimer.Dispose();
                /** 释放悬停提示。 */
                if (_tooltip != null) _tooltip.Dispose();
                /** 释放右键菜单。 */
                if (_menu != null) _menu.Dispose();
            }
            /** 销毁本程序创建的任务栏子窗口。 */
            base.Dispose(disposing);
        }
    }
}
