using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace BitWeb
{
    internal static class Startup
    {
        // Use the Unicode shell interface directly. WScript.Shell may reject a
        // profile or shortcut path outside the system ANSI code page.
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr data, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string value);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string value);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder value, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string value);
            void GetHotkey(out ushort key);
            void SetHotkey(ushort key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }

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
                WithShortcut(link =>
                {
                    link.SetPath(Storage.Exe);
                    link.SetArguments(args);
                    link.SetWorkingDirectory(Storage.Dir);
                    link.SetDescription(Description);
                    ((IPersistFile)link).Save(temp, true);
                    return true;
                });
                if (!IsOurs(temp, args)) throw new IOException("Shortcut verification failed.");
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
                return WithShortcut(link =>
                {
                    ((IPersistFile)link).Load(path, 0);
                    var desc = new StringBuilder(256);
                    var arguments = new StringBuilder(256);
                    var target = new StringBuilder(32768);
                    link.GetDescription(desc, desc.Capacity);
                    link.GetArguments(arguments, arguments.Capacity);
                    link.GetPath(target, target.Capacity, IntPtr.Zero, 4);
                    return desc.ToString() == Description && arguments.ToString() == args &&
                           String.Equals(target.ToString(), Storage.Exe, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (COMException) { return false; }
            catch (ArgumentException) { return false; }
            catch (IOException) { return false; }
        }

        private static bool WithShortcut(Func<IShellLinkW, bool> action)
        {
            var clsid = new Guid("00021401-0000-0000-C000-000000000046");
            var shortcut = (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
            try { return action(shortcut); }
            finally { Marshal.ReleaseComObject(shortcut); }
        }
    }
}
