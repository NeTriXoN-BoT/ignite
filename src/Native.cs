using System;
using System.Runtime.InteropServices;

// Load the Windows DLLs we call into only from System32, never from the (user-writable) program folder.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Ignite
{
    static class Native
    {
        [DllImport("kernel32.dll")]
        public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowW(string className, string windowName);

        /// <summary>The taskbar exists, so Explorer has drawn the desktop.</summary>
        public static bool ShellReady() => FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero;

        [DllImport("shell32.dll")]
        static extern int SHQueryUserNotificationState(out int state);

        /// <summary>A full-screen game, video or presentation is in front.</summary>
        public static bool FullscreenBusy()
        {
            try
            {
                if (SHQueryUserNotificationState(out int s) == 0)
                    return s == 2 || s == 3 || s == 4; // BUSY, RUNNING_D3D_FULL_SCREEN, PRESENTATION_MODE
            }
            catch { }
            return false;
        }

        [DllImport("wtsapi32.dll")]
        static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

        [DllImport("wtsapi32.dll")]
        static extern void WTSFreeMemory(IntPtr memory);

        /// <summary>When the user of this session signed in (WTSINFOW.LogonTime).</summary>
        public static DateTime? SessionLogonTime()
        {
            const int WTSSessionInfo = 24, CurrentSession = -1;
            // WTSINFOW: 8 DWORDs (32 bytes), WinStationName[32], Domain[17], UserName[21] -> 172, padded to 176,
            // then ConnectTime, DisconnectTime, LastInputTime, LogonTime (offset 200), CurrentTime -> 216 bytes.
            const int LogonOffset = 200, Size = 216;
            try
            {
                if (!WTSQuerySessionInformationW(IntPtr.Zero, CurrentSession, WTSSessionInfo, out IntPtr buf, out int bytes))
                    return null;
                try
                {
                    if (bytes < Size) return null;
                    long ft = Marshal.ReadInt64(buf, LogonOffset);
                    if (ft <= 0) return null;
                    return DateTime.FromFileTime(ft);
                }
                finally { WTSFreeMemory(buf); }
            }
            catch { return null; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        [DllImport("kernel32.dll")]
        public static extern uint GetTickCount();

        /// <summary>Tick of the last mouse/keyboard input in this session.</summary>
        static uint LastInputTick()
        {
            var i = new LASTINPUTINFO { cbSize = 8 };
            return GetLastInputInfo(ref i) ? i.dwTime : GetTickCount();
        }

        /// <summary>Someone used mouse or keyboard within the last <paramref name="ms"/> milliseconds.</summary>
        public static bool UserActiveWithin(int ms) => unchecked((int)(GetTickCount() - LastInputTick())) < ms;

        /// <summary>There was mouse or keyboard input after <paramref name="tick"/>.</summary>
        public static bool InputSince(uint tick) => unchecked((int)(LastInputTick() - tick)) > 0;

        [DllImport("user32.dll")]
        static extern int GetWindowLongW(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        static extern int SetWindowLongW(IntPtr hwnd, int index, int value);

        /// <summary>No Alt+Tab entry and never takes focus away from what you are doing.</summary>
        public static void MakeToolWindow(IntPtr hwnd)
        {
            const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            int ex = GetWindowLongW(hwnd, GWL_EXSTYLE);
            SetWindowLongW(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }
    }
}
