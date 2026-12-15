using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BitWeb
{
    internal static class Storage
    {
        internal static readonly string Dir = AppPaths.Dir;
        internal static readonly string Exe = Path.Combine(Dir, AppPaths.Name + ".exe");
        internal static readonly string Login = Path.Combine(Dir, "login.dpapi");
        internal static readonly string Pause = Path.Combine(Dir, "paused");
        internal static readonly string LastTry = Path.Combine(Dir, "last-attempt");
        internal static readonly string LogFile = Path.Combine(Dir, "status.log");
        private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("BIT-Web / personal sign-in / 1");
        internal static bool HasLogin { get { return File.Exists(Login); } }

        internal static bool IsAccount(string s)
        {
            return s != null && Regex.IsMatch(s, @"\A[0-9]{6,18}\z");
        }

        internal static void Save(string id, string password)
        {
            if (!IsAccount(id) || String.IsNullOrEmpty(password) || password.Length > 256 || password.Contains("\0"))
                throw new ArgumentException();
            Directory.CreateDirectory(Dir);
            byte[] clear = Encoding.UTF8.GetBytes(id + "\0" + password);
            string tmp = Login + "." + Guid.NewGuid().ToString("N");
            try
            {
                byte[] cipher = ProtectedData.Protect(clear, Purpose, DataProtectionScope.CurrentUser);
                byte[] check = ProtectedData.Unprotect(cipher, Purpose, DataProtectionScope.CurrentUser);
                try
                {
                    if (check.Length != clear.Length) throw new CryptographicException();
                    for (int i=0; i<clear.Length; i++) if(clear[i]!=check[i]) throw new CryptographicException();
                }
                finally { Array.Clear(check, 0, check.Length); }
                File.WriteAllBytes(tmp, cipher);
                if (HasLogin) File.Replace(tmp, Login, null); else File.Move(tmp, Login);
                File.Delete(LastTry);
                File.Delete(Pause);
            }
            finally
            {
                Array.Clear(clear, 0, clear.Length);
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        internal static string[] Load()
        {
            return Decrypt(File.ReadAllBytes(Login));
        }

        internal static string[] Decrypt(byte[] encrypted)
        {
            byte[] data = ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser);
            try
            {
                string[] pair = Encoding.UTF8.GetString(data).Split('\0');
                if (pair.Length != 2 || !IsAccount(pair[0]) || pair[1].Length < 1) throw new CryptographicException();
                return pair;
            }
            finally { Array.Clear(data, 0, data.Length); }
        }

        internal static void Forget()
        {
            File.Delete(Login);
            File.Delete(Pause);
            File.Delete(LastTry);
        }

        // Only pass constant status messages. Never log HTTP or exception text.
        internal static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 32768) File.Delete(LogFile);
                File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
