using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Ignite
{
    /// <summary>Counts the enabled startup apps (Run keys + Startup folders), like Task Manager's Startup page.</summary>
    public static class StartupApps
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        public static int Count()
        {
            int n = 0;
            try
            {
                using (var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    n += CountRun(hkcu, Run, hkcu, "Run");
                    n += CountRun(hklm, Run, hklm, "Run");
                    n += CountRun(hklm, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", hklm, "Run32");
                    n += CountFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), hkcu);
                    n += CountFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), hklm);
                }
            }
            catch { }
            return n;
        }

        static int CountRun(RegistryKey hive, string path, RegistryKey approvedHive, string approvedKey)
        {
            try
            {
                using (var k = hive.OpenSubKey(path))
                {
                    if (k == null) return 0;
                    return k.GetValueNames().Count(name => name.Length > 0 && !Disabled(approvedHive, approvedKey, name));
                }
            }
            catch { return 0; }
        }

        static int CountFolder(string dir, RegistryKey approvedHive)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
                return Directory.GetFiles(dir)
                    .Select(Path.GetFileName)
                    .Count(f => !f.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && !Disabled(approvedHive, "StartupFolder", f));
            }
            catch { return 0; }
        }

        // Task Manager writes 02/06 for enabled and 03/07 for disabled entries.
        static bool Disabled(RegistryKey hive, string sub, string name)
        {
            try
            {
                using (var k = hive.OpenSubKey(Approved + sub))
                    return k?.GetValue(name) is byte[] b && b.Length > 0 && (b[0] & 1) == 1;
            }
            catch { return false; }
        }
    }
}
