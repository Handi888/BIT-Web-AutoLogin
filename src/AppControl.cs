using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace BitWeb
{
    internal static class AppControl
    {
        internal static bool LegacyInstalled
        {
            get { return File.Exists(Path.Combine(AppPaths.StartupFolder, "BITWebAuto.lnk")); }
        }

        internal static bool Enabled
        {
            get { return Storage.HasLogin && File.Exists(Storage.Exe) && Startup.Kind() == "startup"; }
        }

        internal static bool RunningInstalledCopy
        {
            get { return String.Equals(Assembly.GetExecutingAssembly().Location, Storage.Exe, StringComparison.OrdinalIgnoreCase); }
        }

        internal static string LatestStatus()
        {
            try
            {
                if (File.Exists(Storage.Pause)) return "认证已暂停，请核对学号和密码后重新保存。";
                if (!File.Exists(Storage.LogFile)) return "";
                string last = "";
                using (var f = new FileStream(Storage.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(f, Encoding.UTF8))
                {
                    for (string line; (line = r.ReadLine()) != null; )
                        if (line.Length > 0 && line.Length <= 200) last = line;
                }
                if (last.Length > 21 && last[4] == '-' && last[10] == ' ') return last.Substring(11);
                return last;
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        private static bool Signal(string name)
        {
            try { using (var e = EventWaitHandle.OpenExisting(name)) { e.Set(); return true; } }
            catch (WaitHandleCannotBeOpenedException) { return false; }
        }

        private static bool Stop()
        {
            Signal(Agent.StopEvent);
            using (var m = new Mutex(false, Agent.Unique))
            {
                try { if (!m.WaitOne(15000)) return false; }
                catch (AbandonedMutexException) { }
                m.ReleaseMutex();
            }
            return true;
        }

        private static string Digest(string path)
        {
            using (var f = File.OpenRead(path))
            using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(f));
        }

        private static void InstallBinary()
        {
            Directory.CreateDirectory(Storage.Dir);
            if ((File.GetAttributes(Storage.Dir) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unexpected installation directory.");
            if (RunningInstalledCopy) return;
            string current = Assembly.GetExecutingAssembly().Location;
            string hash = Digest(current);
            if (File.Exists(Storage.Exe))
            {
                if ((File.GetAttributes(Storage.Exe) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unexpected file link.");
                if (Digest(Storage.Exe) == hash) return;
                if (FileVersionInfo.GetVersionInfo(Storage.Exe).ProductName != AppPaths.Name)
                    throw new IOException("Installation path already in use.");
            }
            string temp = Path.Combine(Storage.Dir, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(current, temp);
                if (Digest(temp) != hash) throw new IOException("Copy verification failed.");
                if (File.Exists(Storage.Exe))
                {
                    // The old worker may still be releasing its executable image.
                    for (int attempt = 0; ; attempt++)
                    {
                        try { File.Replace(temp, Storage.Exe, null); break; }
                        catch (IOException) { if (attempt == 9) throw; Thread.Sleep(200); }
                    }
                }
                else File.Move(temp, Storage.Exe);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void Enable(string id, string password)
        {
            if (!Storage.IsAccount(id) || String.IsNullOrEmpty(password) || password.Length > 256 || password.Contains("\0"))
                throw new ArgumentException("请检查学号和密码。");
            if (LegacyInstalled)
                throw new InvalidOperationException("检测到旧版自动登录，请先在旧版中停用，避免重复提交。");
            bool existing = Enabled;
            bool hadLogin = Storage.HasLogin;
            if (!Stop()) throw new IOException("Worker busy.");
            try
            {
                InstallBinary();
                Startup.Enable();
                Storage.Save(id, password);
                Storage.Log("已加密保存登录信息，正在检查网络。");
                Check();
            }
            catch
            {
                if (!existing)
                {
                    Startup.Disable();
                    if (!hadLogin) Storage.Forget();
                }
                else if (Enabled) Check();
                throw;
            }
        }

        internal static void Check()
        {
            if (!Enabled) throw new InvalidOperationException("请先保存并启用。");
            if (Signal(Agent.CheckEvent)) return;
#if !TESTING
            using (var p = Process.Start(new ProcessStartInfo(Storage.Exe, "--watch") {
                UseShellExecute = false, WorkingDirectory = Storage.Dir, CreateNoWindow = true
            })) { }
#endif
        }

        internal static void Disable()
        {
            Startup.Disable();
            bool stopped = Stop();
            Storage.Forget();
            Storage.Log("已停用并清除本机登录信息。");
            if (!stopped) throw new IOException("Worker is shutting down.");
        }
    }
}
