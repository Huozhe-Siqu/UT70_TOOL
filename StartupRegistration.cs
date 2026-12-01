using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace UT70Dashboard
{
    /// <summary>管理当前 Windows 用户的程序登录启动项。</summary>
    internal sealed class StartupRegistration
    {
        /// <summary>Windows 当前用户的登录启动项路径。</summary>
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        /// <summary>本程序在启动项中的固定名称。</summary>
        private const string ValueName = "UT70PowerLab";
        /// <summary>需要读取和修改的注册表路径。</summary>
        private readonly string _registryPath;
        /// <summary>开启自启动时运行的程序路径。</summary>
        private readonly string _executablePath;

        /// <summary>使用当前程序路径和用户启动项初始化。</summary>
        public StartupRegistration() : this(RunKeyPath, Application.ExecutablePath) { }

        /// <summary>使用指定注册表路径和程序路径初始化。</summary>
        /// <param name="registryPath">当前用户下的注册表路径。</param>
        /// <param name="executablePath">需要自动启动的程序路径。</param>
        internal StartupRegistration(string registryPath, string executablePath)
        {
            /** 保存需要操作的注册表位置。 */
            _registryPath = registryPath;
            /** 保存完整的程序路径。 */
            _executablePath = executablePath;
        }

        /// <summary>读取本程序是否存在有效的启动项。</summary>
        /// <returns>存在非空启动命令时返回真。</returns>
        public bool IsEnabled()
        {
            /** 以只读方式检查当前用户的启动项。 */
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_registryPath, false))
            {
                /** 注册表项不存在时表示尚未开启。 */
                if (key == null) return false;
                /** 仅将非空字符串命令视为有效的启动配置。 */
                return !String.IsNullOrWhiteSpace(key.GetValue(ValueName) as string);
            }
        }

        /// <summary>开启或关闭本程序的登录启动项。</summary>
        /// <param name="enabled">为真时添加启动项，为假时删除启动项。</param>
        public void SetEnabled(bool enabled)
        {
            /** 开启时保存带引号的完整路径，兼容路径中的空格。 */
            if (enabled)
            {
                /** 将完整程序路径包在引号内。 */
                string command = "\"" + _executablePath + "\"";
                /** Windows 登录启动项不接受超过 260 个字符的命令。 */
                if (command.Length > 260)
                    throw new InvalidOperationException("程序路径过长，请移动到较短的路径后重试");
                /** 创建或打开当前用户的启动项位置。 */
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_registryPath))
                {
                    /** 无法打开注册表时交由界面显示错误。 */
                    if (key == null) throw new InvalidOperationException("无法打开当前用户的启动项");
                    /** 使用字符串类型保存完整可执行文件路径。 */
                    key.SetValue(ValueName, command, RegistryValueKind.String);
                }
                /** 启动项写入后无需执行删除分支。 */
                return;
            }
            /** 关闭时仅打开已有位置，不创建新的注册表项。 */
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_registryPath, true))
            {
                /** 只删除本程序的启动项，不影响其他应用。 */
                if (key != null) key.DeleteValue(ValueName, false);
            }
        }
    }
}
