using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Xml;

namespace UT70Dashboard
{
    /// <summary>检查任务栏读数跨显示器的目标保持与回退恢复。</summary>
    internal static class TaskbarScreenChecks
    {
        /// <summary>记录当前独立检查的断言数量。</summary>
        private static int _assertions;

        /// <summary>运行任务栏目标屏幕的隔离回归检查。</summary>
        /// <returns>成功执行的断言数量。</returns>
        internal static int Run()
        {
            /** 首先确认浮动读数会保存显示器接口标识。 */
            CheckReadoutScreenIdentitySaved();
            /** 确认临时回退不会覆盖离线目标和原始坐标。 */
            CheckReadoutFallbackPreservesTarget();
            /** 确认悬浮窗被系统移走后能回到原显示器。 */
            CheckReadoutReturnsToPreferredScreen();
            /** 确认接口标识优先于可能变化的显示器名称。 */
            CheckPreferredScreenSelection();
            /** 确认有效但迁移到错误屏幕的任务栏句柄会失效。 */
            CheckMigratedTaskbarHostIsRejected();
            /** 通过当前桌面的真实任务栏验证屏幕选择与恢复条件。 */
            CheckRealTaskbarHosts();
            /** 验证主界面在目标离线和恢复时保留原有目标。 */
            CheckDashboardTaskbarRecovery();
            /** 返回本轮隔离检查的断言总数。 */
            return _assertions;
        }

        /// <summary>检查浮动读数设置包含屏幕接口标识和当前设备名。</summary>
        private static void CheckReadoutScreenIdentitySaved()
        {
            /** 为本项检查创建独立的临时设置路径。 */
            string settingsPath = CreateSettingsPath();
            /** 选择当前桌面上的一台显示器作为拖动目标。 */
            Screen targetScreen = Screen.AllScreens[0];
            /** 将读数窗口位置放在目标显示器的可见区域内。 */
            Point targetLocation = new Point(targetScreen.Bounds.Left + targetScreen.Bounds.Width / 2,
                targetScreen.Bounds.Top + targetScreen.Bounds.Height / 2);
            try
            {
                /** 使用真实读数窗体执行设置保存逻辑。 */
                using (TaskbarReadoutForm readout = new TaskbarReadoutForm(settingsPath))
                {
                    /** 模拟用户将读数拖到目标显示器。 */
                    readout.Location = targetLocation;
                    /** 调用窗体自身的持久化方法。 */
                    InvokeInstance(readout, "SaveSettings");
                }
                /** 读取刚刚生成的设置文件。 */
                XmlDocument settings = LoadSettings(settingsPath);
                /** 获取读数窗体的设置根节点。 */
                XmlElement root = settings.DocumentElement;
                /** 要求新设置同时记录显示器接口标识字段。 */
                Assert(root != null && root.HasAttribute("screenInterfaceId"),
                    "readout settings include a monitor interface identifier");
                /** 要求新设置同时记录仅用于兼容回退的设备名称。 */
                Assert(root != null && root.GetAttribute("screenDeviceName") == targetScreen.DeviceName,
                    "readout settings retain the screen device name");
                /** 获取 Windows 为目标显示器报告的接口标识。 */
                string expectedInterfaceId = GetScreenInterfaceIdentifier(targetScreen);
                /** 接口标识可用时要求设置原样保存该稳定标识。 */
                if (!String.IsNullOrEmpty(expectedInterfaceId))
                    Assert(root.GetAttribute("screenInterfaceId") == expectedInterfaceId,
                        "readout settings preserve the monitor interface identifier");
            }
            finally
            {
                /** 仅删除本项检查创建的临时设置文件。 */
                DeleteSettingsFile(settingsPath);
            }
        }

        /// <summary>检查目标显示器不可用时回退不会覆盖原目标。</summary>
        private static void CheckReadoutFallbackPreservesTarget()
        {
            /** 为离线目标检查创建独立的临时设置路径。 */
            string settingsPath = CreateSettingsPath();
            /** 使用当前桌面作为暂时显示位置。 */
            Rectangle fallbackArea = Screen.PrimaryScreen.WorkingArea;
            /** 使用当前系统不可能匹配的接口标识模拟目标离线。 */
            string preferredInterfaceId = @"\\?\DISPLAY#UT70_MISSING#TASKBAR_SCREEN_CHECK";
            /** 使用不存在的 GDI 名称验证不会按名称误认目标。 */
            string preferredDeviceName = @"\\.\DISPLAY999";
            /** 保留远离当前桌面的原始位置作为恢复依据。 */
            Point savedLocation = new Point(32000, 32000);
            try
            {
                /** 预置包含离线目标身份和原始位置的设置文件。 */
                SaveSettings(settingsPath, preferredInterfaceId, preferredDeviceName, savedLocation);
                /** 使用真实浮动读数窗体验证离线回退。 */
                using (TaskbarReadoutForm readout = new TaskbarReadoutForm(settingsPath))
                {
                    /** 只计算回退位置而不显示测试窗口。 */
                    InvokeInstance(readout, "PositionAboveTaskbar", fallbackArea);
                    /** 确认暂时位置落在调用方提供的可用区域。 */
                    Assert(fallbackArea.Contains(new Rectangle(readout.Location, readout.Size)),
                        "offline readout target uses the supplied fallback area");
                    /** 切换布局以触发设置写入，覆盖回退期间的常见保存路径。 */
                    readout.SetVertical(true);
                }
                /** 重新读取布局保存后的设置文件。 */
                XmlDocument settings = LoadSettings(settingsPath);
                /** 获取当前持久化的目标和坐标。 */
                XmlElement root = settings.DocumentElement;
                /** 确认临时回退没有替换原目标接口标识。 */
                Assert(root != null && root.GetAttribute("screenInterfaceId") == preferredInterfaceId,
                    "fallback does not replace the unavailable monitor interface identifier");
                /** 确认临时回退没有把新屏幕名称写成目标屏幕。 */
                Assert(root != null && root.GetAttribute("screenDeviceName") == preferredDeviceName,
                    "fallback does not replace the unavailable target device name");
                /** 确认临时回退没有覆盖原目标位置。 */
                Assert(root != null && root.GetAttribute("x") == savedLocation.X.ToString() &&
                    root.GetAttribute("y") == savedLocation.Y.ToString(),
                    "fallback does not replace the saved target coordinates");
            }
            finally
            {
                /** 仅删除本项检查创建的临时设置文件。 */
                DeleteSettingsFile(settingsPath);
            }
        }

        /// <summary>模拟系统移动悬浮窗，检查目标屏幕可用时自动恢复。</summary>
        private static void CheckReadoutReturnsToPreferredScreen()
        {
            /** 需要两台活动显示器才能模拟跨屏移动。 */
            Screen[] screens = Screen.AllScreens;
            /** 单屏环境不改变系统设置，直接跳过本项检查。 */
            if (screens.Length < 2) return;
            /** 使用独立设置文件保存测试目标。 */
            string settingsPath = CreateSettingsPath();
            /** 在第一台显示器上选择容易辨认的窗口位置。 */
            Point target = new Point(screens[0].Bounds.Left + 50, screens[0].Bounds.Top + 50);
            /** 在另一台显示器上构造系统迁移后的临时位置。 */
            Point moved = new Point(screens[1].Bounds.Left + 50, screens[1].Bounds.Top + 50);
            try
            {
                /** 创建独立悬浮窗而不显示或连接设备。 */
                using (TaskbarReadoutForm readout = new TaskbarReadoutForm(settingsPath))
                {
                    /** 将原目标保存到第一台显示器。 */
                    readout.Location = target;
                    /** 执行与用户设置相同的保存操作。 */
                    InvokeInstance(readout, "SaveSettings");
                    /** 模拟 Windows 将窗口移动到另一台显示器。 */
                    readout.Location = moved;
                    /** 定时恢复前切换布局，不应把系统迁移位置写成用户的新目标。 */
                    readout.SetVertical(true);
                    /** 读取系统迁移期间写入的设置。 */
                    XmlElement saved = LoadSettings(settingsPath).DocumentElement;
                    /** 原目标屏幕和位置必须在恢复之前保持不变。 */
                    Assert(saved != null && saved.GetAttribute("screenDeviceName") == screens[0].DeviceName &&
                        saved.GetAttribute("x") == target.X.ToString() && saved.GetAttribute("y") == target.Y.ToString(),
                        "layout changes cannot save a system-migrated location as the preferred monitor");
                    /** 触发界面的定时恢复检查。 */
                    readout.RestorePreferredScreenIfNeeded();
                    /** 原目标可用时必须恢复原显示器及相对位置。 */
                    Assert(readout.Location == target, "moved readout returns to its preferred display position");
                    /** 模拟用户主动开始拖动，而不是系统自动迁移。 */
                    InvokeInstance(readout, "OnMouseDown",
                        new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0));
                    /** 模拟用户把悬浮窗拖到另一台显示器。 */
                    readout.Location = moved;
                    /** 结束拖动并保存用户的新目标。 */
                    InvokeInstance(readout, "OnMouseUp",
                        new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0));
                    /** 读取用户主动拖动后保存的位置。 */
                    XmlElement changed = LoadSettings(settingsPath).DocumentElement;
                    /** 手动拖动应允许用户更换目标显示器。 */
                    Assert(changed != null && changed.GetAttribute("screenDeviceName") == screens[1].DeviceName &&
                        changed.GetAttribute("x") == moved.X.ToString() && changed.GetAttribute("y") == moved.Y.ToString(),
                        "a user drag updates the preferred monitor and position");
                }
            }
            finally
            {
                /** 只清理本项检查创建的临时设置。 */
                DeleteSettingsFile(settingsPath);
            }
        }

        /// <summary>使用真实任务栏句柄检查屏幕偏好和临时回退。</summary>
        private static void CheckRealTaskbarHosts()
        {
            /** 读取当前桌面上的活动显示器。 */
            Screen[] screens = Screen.AllScreens;
            /** 需要两台显示器才能验证跨屏宿主选择。 */
            if (screens.Length < 2) return;
            /** 获取第一台显示器的稳定接口标识。 */
            string firstId = GetScreenInterfaceIdentifier(screens[0]);
            /** 获取第二台显示器的稳定接口标识。 */
            string secondId = GetScreenInterfaceIdentifier(screens[1]);
            /** 无法区分显示器时不假设系统提供了稳定标识。 */
            if (String.IsNullOrEmpty(firstId) || String.IsNullOrEmpty(secondId) ||
                String.Equals(firstId, secondId, StringComparison.OrdinalIgnoreCase)) return;
            /** 测试窗口仅用于提供句柄，不会连接仪表。 */
            using (Form owner = new Form())
            /** 在第一台显示器任务栏创建合成读数。 */
            using (TaskbarWidget first = TaskbarWidget.TryCreate(owner.Handle, null, null, firstId, screens[0].DeviceName))
            /** 在第二台显示器任务栏创建合成读数。 */
            using (TaskbarWidget second = TaskbarWidget.TryCreate(owner.Handle, null, null, secondId, screens[1].DeviceName))
            {
                /** 当前桌面若没有两个可嵌入任务栏，则跳过原生多屏检查。 */
                if (first == null || second == null ||
                    !String.Equals(first.TaskbarScreen.DeviceName, screens[0].DeviceName, StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(second.TaskbarScreen.DeviceName, screens[1].DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    /** 明确报告本机未满足双任务栏检查条件。 */
                    Console.WriteLine("Taskbar screens: skipped native host comparison; two usable taskbars are required.");
                    /** 不对用户的显示设置做任何修改。 */
                    return;
                }
                /** 当前宿主位于目标显示器时应保持嵌入。 */
                Assert(first.IsUsableOnPreferredScreen(firstId, screens[0].DeviceName),
                    "native host remains attached on the preferred display");
                /** 另一个目标任务栏可用时，当前错误宿主必须重新创建。 */
                Assert(!first.IsUsableOnPreferredScreen(secondId, screens[1].DeviceName),
                    "native host on another display is rejected when the target is available");
                /** 原目标暂时不可见时保留有效的回退宿主。 */
                Assert(first.IsUsableOnPreferredScreen("UT70_OFFLINE_MONITOR", screens[0].DeviceName),
                    "native fallback host remains valid while the preferred monitor is absent");
                /** 记录两台显示器上的原生任务栏检查已执行。 */
                Console.WriteLine("Taskbar screens: verified preferred, migrated and fallback hosts on two taskbars.");
            }
        }

        /// <summary>通过真实主界面验证任务栏目标切换、临时回退和恢复。</summary>
        private static void CheckDashboardTaskbarRecovery()
        {
            /** 获取当前桌面上的活动显示器。 */
            Screen[] screens = Screen.AllScreens;
            /** 单屏环境不能运行双屏宿主迁移检查。 */
            if (screens.Length < 2) return;
            /** 查询两台显示器的接口标识。 */
            string firstId = GetScreenInterfaceIdentifier(screens[0]);
            /** 第二个标识用于模拟目标任务栏重新出现。 */
            string secondId = GetScreenInterfaceIdentifier(screens[1]);
            /** 系统未提供可区分标识时不假设两屏可被正确识别。 */
            if (String.IsNullOrEmpty(firstId) || String.IsNullOrEmpty(secondId) ||
                String.Equals(firstId, secondId, StringComparison.OrdinalIgnoreCase)) return;
            /** 用独立设置创建主界面，不连接 USB。 */
            using (DashboardForm form = new DashboardForm(String.Empty))
            {
                /** 停止后台定时器，显式控制任务栏恢复时间。 */
                ((System.Windows.Forms.Timer)GetDashboardField(form, "_clockTimer")).Stop();
                /** 获取真实恢复方法。 */
                MethodInfo ensure = typeof(DashboardForm).GetMethod("EnsureTaskbarWidget",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                /** 确保主界面确实提供任务栏恢复入口。 */
                Assert(ensure != null, "dashboard exposes its taskbar recovery path");
                /** 模拟首选第一台显示器。 */
                SetDashboardField(form, "_taskbarScreenInterfaceId", firstId);
                /** 保留对应设备名称用于兼容。 */
                SetDashboardField(form, "_taskbarScreenDeviceName", screens[0].DeviceName);
                /** 通过主界面创建目标任务栏读数。 */
                ensure.Invoke(form, new object[] { 100L });
                /** 读取主界面真正持有的任务栏窗口。 */
                TaskbarWidget initial = (TaskbarWidget)GetDashboardField(form, "_taskbarWidget");
                /** 某些桌面不提供可嵌入的副任务栏。 */
                if (initial == null || !String.Equals(initial.TaskbarScreen.DeviceName,
                    screens[0].DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    /** 不修改显示设置来强制执行本项检查。 */
                    Console.WriteLine("Taskbar screens: skipped dashboard recovery; preferred host unavailable.");
                    /** 停止本项检查并释放窗口。 */
                    return;
                }
                /** 模拟原任务栏句柄仍有效，但目标已迁移到另一屏幕。 */
                SetDashboardField(form, "_taskbarScreenInterfaceId", secondId);
                /** 同步另一屏幕的兼容名称。 */
                SetDashboardField(form, "_taskbarScreenDeviceName", screens[1].DeviceName);
                /** 在下一次允许重试时运行真实恢复路径。 */
                ensure.Invoke(form, new object[] { 106L });
                /** 恢复后应选择另一台显示器的任务栏。 */
                TaskbarWidget relocated = (TaskbarWidget)GetDashboardField(form, "_taskbarWidget");
                /** 原目标恢复后即使旧句柄有效也必须重新附着。 */
                Assert(relocated != null && String.Equals(relocated.TaskbarScreen.DeviceName,
                    screens[1].DeviceName, StringComparison.OrdinalIgnoreCase),
                    "dashboard reattaches a still-valid host to the preferred monitor");
                /** 模拟目标暂时离线且其旧显示器名称被复用。 */
                SetDashboardField(form, "_taskbarScreenInterfaceId", "UT70_OFFLINE_MONITOR");
                /** 使用有效旧名称验证不会错误替换接口标识。 */
                SetDashboardField(form, "_taskbarScreenDeviceName", screens[0].DeviceName);
                /** 目标离线期间继续检查当前宿主。 */
                ensure.Invoke(form, new object[] { 112L });
                /** 临时回退不得覆盖不可用的原目标。 */
                Assert(Object.ReferenceEquals(relocated, GetDashboardField(form, "_taskbarWidget")) &&
                    (string)GetDashboardField(form, "_taskbarScreenInterfaceId") == "UT70_OFFLINE_MONITOR",
                    "dashboard retains the fallback host and offline target identity");
                /** 模拟离线期间原有任务栏句柄被系统销毁。 */
                relocated.Dispose();
                /** 通过正常重试路径创建临时任务栏读数。 */
                ensure.Invoke(form, new object[] { 113L });
                /** 读取重建后的临时任务栏控件。 */
                TaskbarWidget fallback = (TaskbarWidget)GetDashboardField(form, "_taskbarWidget");
                /** 新的临时控件也不能取代原目标的身份。 */
                Assert(fallback != null && fallback.IsEmbedded &&
                    (string)GetDashboardField(form, "_taskbarScreenInterfaceId") == "UT70_OFFLINE_MONITOR",
                    "recreating a fallback taskbar does not overwrite the offline target");
                /** 模拟原目标再次可用。 */
                SetDashboardField(form, "_taskbarScreenInterfaceId", firstId);
                /** 恢复原目标的兼容名称。 */
                SetDashboardField(form, "_taskbarScreenDeviceName", screens[0].DeviceName);
                /** 再次运行真实恢复路径。 */
                ensure.Invoke(form, new object[] { 119L });
                /** 获取重新附着后的任务栏控件。 */
                TaskbarWidget restored = (TaskbarWidget)GetDashboardField(form, "_taskbarWidget");
                /** 原屏幕恢复后必须重新回到该屏幕。 */
                Assert(restored != null && String.Equals(restored.TaskbarScreen.DeviceName,
                    screens[0].DeviceName, StringComparison.OrdinalIgnoreCase) &&
                    (string)GetDashboardField(form, "_taskbarScreenInterfaceId") == firstId,
                    "dashboard restores the original target after temporary fallback");
                /** 记录真实主界面恢复路径已执行。 */
                Console.WriteLine("Taskbar screens: dashboard reattachment and offline fallback verified.");
            }
        }

        /// <summary>读取主界面的内部状态以验证真实恢复流程。</summary>
        /// <param name="form">需要检查的主界面。</param>
        /// <param name="name">需要读取的字段名称。</param>
        /// <returns>字段当前保存的值。</returns>
        private static object GetDashboardField(DashboardForm form, string name)
        {
            /** 查找主界面内部字段。 */
            FieldInfo field = typeof(DashboardForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            /** 缺少字段时明确报告检查失败。 */
            Assert(field != null, "dashboard field exists: " + name);
            /** 返回主界面实际状态。 */
            return field.GetValue(form);
        }

        /// <summary>设置主界面的模拟屏幕状态。</summary>
        /// <param name="form">需要检查的主界面。</param>
        /// <param name="name">需要设置的字段名称。</param>
        /// <param name="value">模拟的字段值。</param>
        private static void SetDashboardField(DashboardForm form, string name, object value)
        {
            /** 查找主界面内部字段。 */
            FieldInfo field = typeof(DashboardForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            /** 确保模拟的是实际存在的状态。 */
            Assert(field != null, "dashboard field exists: " + name);
            /** 将测试值写入真实主界面。 */
            field.SetValue(form, value);
        }

        /// <summary>检查显示器接口标识匹配和旧设备名兼容规则。</summary>
        private static void CheckPreferredScreenSelection()
        {
            /** 获取任务栏控件的接口标识选择函数。 */
            MethodInfo findScreen = typeof(TaskbarWidget).GetMethod("FindPreferredScreenIndex",
                BindingFlags.Static | BindingFlags.NonPublic);
            /** 确认生产代码提供可隔离验证的屏幕选择逻辑。 */
            Assert(findScreen != null, "taskbar widget exposes a testable preferred screen selector");
            /** 构造显示器名称变化且枚举顺序变化后的当前拓扑。 */
            int selectedIndex = (int)findScreen.Invoke(null, new object[]
            {
                "MONITOR_INTERFACE_B",
                @"\\.\DISPLAY2",
                new string[] { "MONITOR_INTERFACE_B", "MONITOR_INTERFACE_A" },
                new string[] { @"\\.\DISPLAY1", @"\\.\DISPLAY2" }
            });
            /** 要求稳定接口标识优先于旧设备名与数组顺序。 */
            Assert(selectedIndex == 0, "monitor interface identity survives device name and order changes");
            /** 构造旧接口标识缺席但 DISPLAY 名称重用的情形。 */
            int missingIndex = (int)findScreen.Invoke(null, new object[]
            {
                "MONITOR_INTERFACE_MISSING",
                @"\\.\DISPLAY2",
                new string[] { "MONITOR_INTERFACE_OTHER" },
                new string[] { @"\\.\DISPLAY2" }
            });
            /** 有稳定接口标识时禁止使用相同 DISPLAY 名称冒充目标。 */
            Assert(missingIndex == -1, "a reused display name cannot impersonate a missing monitor");
            /** 构造旧配置只包含设备名称的升级情形。 */
            int legacyIndex = (int)findScreen.Invoke(null, new object[]
            {
                String.Empty,
                @"\\.\DISPLAY2",
                new string[] { "MONITOR_INTERFACE_A", "MONITOR_INTERFACE_B" },
                new string[] { @"\\.\DISPLAY1", @"\\.\DISPLAY2" }
            });
            /** 仅在没有接口标识的旧配置中允许按设备名称兼容匹配。 */
            Assert(legacyIndex == 1, "legacy settings can fall back to a stored device name");
        }

        /// <summary>检查屏幕迁移后的有效旧任务栏句柄会被重新创建。</summary>
        private static void CheckMigratedTaskbarHostIsRejected()
        {
            /** 获取任务栏父窗口有效性判断函数。 */
            MethodInfo validateHost = typeof(TaskbarWidget).GetMethod("IsEmbeddedOnPreferredScreen",
                BindingFlags.Static | BindingFlags.NonPublic);
            /** 确认生产代码提供可隔离验证的宿主屏幕判断逻辑。 */
            Assert(validateHost != null, "taskbar widget exposes a testable host screen check");
            /** 模拟句柄有效但系统已将宿主迁移到错误屏幕。 */
            bool migratedHostAccepted = (bool)validateHost.Invoke(null, new object[] { true, true, true, false });
            /** 要求错误屏幕上的有效句柄仍视为需要重建。 */
            Assert(!migratedHostAccepted, "a valid taskbar handle on the wrong monitor is rejected");
            /** 模拟原目标暂时缺席时当前回退任务栏仍有效。 */
            bool fallbackHostAccepted = (bool)validateHost.Invoke(null, new object[] { true, true, false, false });
            /** 允许在目标不可用时暂时保留有效回退宿主。 */
            Assert(fallbackHostAccepted, "a valid fallback host remains usable while the target is absent");
            /** 模拟 Windows 已销毁或改写任务栏父窗口句柄。 */
            bool staleHandleAccepted = (bool)validateHost.Invoke(null, new object[] { false, false, true, true });
            /** 要求失效的任务栏句柄触发重新创建。 */
            Assert(!staleHandleAccepted, "a destroyed or detached taskbar host is rejected");
        }

        /// <summary>获取显示器对应的 Windows 接口标识。</summary>
        /// <param name="screen">需要查询接口标识的显示器。</param>
        /// <returns>Windows 显示器接口标识或空字符串。</returns>
        private static string GetScreenInterfaceIdentifier(Screen screen)
        {
            /** 获取任务栏控件提供的显示器接口标识查询函数。 */
            MethodInfo getIdentifier = typeof(TaskbarWidget).GetMethod("GetScreenInterfaceIdentifier",
                BindingFlags.Static | BindingFlags.NonPublic);
            /** 确认生产代码提供实际 Windows 接口标识查询。 */
            Assert(getIdentifier != null, "taskbar widget exposes monitor interface identity lookup");
            /** 返回真实系统报告的显示器接口标识。 */
            return (string)getIdentifier.Invoke(null, new object[] { screen });
        }

        /// <summary>创建当前检查专用的临时设置路径。</summary>
        /// <returns>位于系统临时目录的唯一 XML 路径。</returns>
        private static string CreateSettingsPath()
        {
            /** 生成不会与用户设置或其他检查冲突的文件名。 */
            return Path.Combine(Path.GetTempPath(), "UT70TaskbarScreen-" + Guid.NewGuid().ToString("N") + ".xml");
        }

        /// <summary>写入模拟任务栏读数屏幕偏好的设置文件。</summary>
        /// <param name="settingsPath">本项检查的临时设置路径。</param>
        /// <param name="screenInterfaceId">需要保持的目标显示器接口标识。</param>
        /// <param name="screenDeviceName">兼容旧配置的目标设备名称。</param>
        /// <param name="location">需要保持的目标坐标。</param>
        private static void SaveSettings(string settingsPath, string screenInterfaceId,
            string screenDeviceName, Point location)
        {
            /** 创建任务栏读数设置文档。 */
            XmlDocument settings = new XmlDocument();
            /** 创建配置根节点。 */
            XmlElement root = settings.CreateElement("taskbarReadout");
            /** 保存水平布局初始状态。 */
            root.SetAttribute("vertical", Boolean.FalseString);
            /** 保存紧凑布局初始状态。 */
            root.SetAttribute("compact", Boolean.TrueString);
            /** 保存完全不透明的初始状态。 */
            root.SetAttribute("opacity", "100");
            /** 保存原始目标显示器接口标识。 */
            root.SetAttribute("screenInterfaceId", screenInterfaceId);
            /** 保存原始目标设备名称。 */
            root.SetAttribute("screenDeviceName", screenDeviceName);
            /** 保存原始目标横坐标。 */
            root.SetAttribute("x", location.X.ToString());
            /** 保存原始目标纵坐标。 */
            root.SetAttribute("y", location.Y.ToString());
            /** 将配置根节点加入文档。 */
            settings.AppendChild(root);
            /** 将模拟设置写入隔离临时文件。 */
            settings.Save(settingsPath);
        }

        /// <summary>从隔离路径读取任务栏读数设置文件。</summary>
        /// <param name="settingsPath">本项检查的临时设置路径。</param>
        /// <returns>已载入的设置 XML 文档。</returns>
        private static XmlDocument LoadSettings(string settingsPath)
        {
            /** 载入指定的隔离设置文件。 */
            XmlDocument settings = new XmlDocument();
            /** 读取当前检查生成的 XML。 */
            settings.Load(settingsPath);
            /** 返回已载入的设置供断言检查。 */
            return settings;
        }

        /// <summary>调用真实读数窗体中的指定实例方法。</summary>
        /// <param name="readout">需要检查的任务栏读数窗体。</param>
        /// <param name="methodName">需要调用的方法名称。</param>
        /// <param name="arguments">传递给方法的参数。</param>
        private static void InvokeInstance(TaskbarReadoutForm readout, string methodName, params object[] arguments)
        {
            /** 查找私有或公开的实例方法。 */
            MethodInfo method = typeof(TaskbarReadoutForm).GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            /** 确认被测方法存在后执行真实窗体逻辑。 */
            Assert(method != null, "readout method exists: " + methodName);
            /** 通过反射调用真实窗体方法。 */
            method.Invoke(readout, arguments);
        }

        /// <summary>仅删除本检查创建的临时设置文件。</summary>
        /// <param name="settingsPath">本项检查唯一的临时设置路径。</param>
        private static void DeleteSettingsFile(string settingsPath)
        {
            /** 只在本检查的精确路径存在时删除该文件。 */
            if (File.Exists(settingsPath)) File.Delete(settingsPath);
        }

        /// <summary>检查隔离回归断言并报告失败原因。</summary>
        /// <param name="condition">需要满足的预期结果。</param>
        /// <param name="message">失败时输出的行为说明。</param>
        private static void Assert(bool condition, string message)
        {
            /** 统计当前检查中的断言数量。 */
            _assertions++;
            /** 失败时抛出包含行为名称的错误。 */
            if (!condition) throw new InvalidOperationException("Taskbar screen check failed: " + message);
        }

#if TASKBAR_SCREEN_CHECKS_STANDALONE
        /// <summary>运行独立任务栏屏幕检查程序。</summary>
        [STAThread]
        private static void Main()
        {
            /** 启用当前用户桌面的 WinForms 绘制设置。 */
            Application.EnableVisualStyles();
            /** 使用与生产程序相同的文本渲染兼容设置。 */
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                /** 执行全部隔离检查并打印断言数量。 */
                Console.WriteLine("Taskbar screen checks passed: " + Run());
            }
            catch (Exception error)
            {
                /** 输出简短断言原因，避免终端编码影响异常堆栈格式化。 */
                Console.WriteLine("Taskbar screen checks failed: " + error.Message);
                /** 通过非零退出码报告检查失败。 */
                Environment.ExitCode = 1;
            }
        }
#endif
    }
}
