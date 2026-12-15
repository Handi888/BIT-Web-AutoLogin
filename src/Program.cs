using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("BIT-Web 自动登录")]
[assembly: AssemblyDescription("为北京理工大学 BIT-Web 提供的非官方 Windows 自动登录工具")]
[assembly: AssemblyProduct("BIT-Web-AutoLogin")]
[assembly: AssemblyCompany("Handi888")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace BitWeb
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try
            {
                if (args.Length != 0)
                {
                    if (args.Length != 1 || args[0] != "--watch") return 2;
                    if (!AppControl.RunningInstalledCopy || !AppControl.Enabled) return 3;
                    return Agent.Watch();
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool owner;
                using (var guard = new Mutex(true, AppPaths.Scope + ".Settings", out owner))
                {
                    if (!owner)
                    {
                        MessageBox.Show("设置窗口已经打开，请在任务栏中查看。", "BIT-Web");
                        return 0;
                    }
                    using (var form = new Settings())
                    {
                        form.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                        Application.Run(form);
                    }
                }
                return 0;
            }
            catch (Exception)
            {
                if (args.Length == 0)
                    MessageBox.Show("无法打开设置。请确认你可以写入本机用户目录。", "BIT-Web",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                else Storage.Log("启动失败，请重新打开设置。");
                return 1;
            }
        }
    }

    internal static class AppPaths
    {
        internal const string Name = "BIT-Web-AutoLogin";
#if TESTING
        // Tests never use real profile locations or signal an installed worker.
        internal static readonly string TestRoot = Path.Combine(Path.GetTempPath(), "BitWeb-Test-" + Guid.NewGuid().ToString("N"));
        internal static readonly string Scope = @"Local\BitWebTest-" + Guid.NewGuid().ToString("N");
        internal static readonly string Dir = Path.Combine(TestRoot, "应用目录");
        internal static readonly string StartupFolder = Path.Combine(TestRoot, "启动");
        internal static readonly string ProgramsFolder = Path.Combine(TestRoot, "开始菜单");
#else
        internal const string Scope = @"Local\BITWebAutoLogin";
        internal static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BITWebAutoLogin");
        internal static readonly string StartupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        internal static readonly string ProgramsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
#endif
    }
}
