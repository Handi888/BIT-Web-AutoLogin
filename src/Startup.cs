using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BitWeb
{
    internal static class Startup
    {
        private const string Arguments = "--watch";
        private const string Description = "BIT-Web-AutoLogin";
        internal static readonly string LinkPath = Path.Combine(AppPaths.StartupFolder, "BIT-Web-AutoLogin.lnk");
        internal static readonly string SettingsPath = Path.Combine(AppPaths.ProgramsFolder, "BIT-Web 自动登录.lnk");

        internal static void Enable()
        {
            InstallShortcut(SettingsPath, "");
            InstallShortcut(LinkPath, Arguments);
        }

        private static void InstallShortcut(string path, string args)
        {
            if (IsOurs(path, args)) return;
            if (File.Exists(path) || Directory.Exists(path)) throw new IOException("Shortcut name in use.");
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, "BITWeb-" + Guid.NewGuid().ToString("N") + ".lnk");
            try
            {
                WithShortcut(temp, link =>
                {
                    link.TargetPath = Storage.Exe;
                    if (args.Length > 0) link.Arguments = args;
                    link.WorkingDirectory = Storage.Dir;
                    link.Description = Description;
                    link.Save();
                    return true;
                });
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void Disable()
        {
            if (IsOurs(LinkPath, Arguments)) File.Delete(LinkPath);
        }

        internal static string Kind()
        {
            return IsOurs(LinkPath, Arguments) ? "startup" : "none";
        }

        private static bool IsOurs(string path, string args)
        {
            if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
            try
            {
                return WithShortcut(path, link =>
                    (string)link.Description == Description &&
                    ((string)link.Arguments ?? "") == args &&
                    String.Equals((string)link.TargetPath, Storage.Exe, StringComparison.OrdinalIgnoreCase));
            }
            catch (COMException) { return false; }
        }

        private static bool WithShortcut(string path, Func<dynamic, bool> action)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            object shortcut = null;
            try
            {
                shortcut = ((dynamic)shell).CreateShortcut(path);
                return action(shortcut);
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                Marshal.ReleaseComObject(shell);
            }
        }
    }
}
