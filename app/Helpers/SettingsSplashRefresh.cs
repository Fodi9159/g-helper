using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper.Helpers
{
    // ApplicationFrameHost draws the Windows Settings splash screen from cached title-bar
    // colors (PersistedTitleBarData), which only refresh while a live Settings frame is open.
    // A light/dark switch made outside Settings therefore leaves the next splash on the old
    // theme until the host restarts. When the host has no visible window it is idle, so
    // ending it closes nothing; Windows starts a fresh host on demand and the next Settings
    // launch shows the new theme.
    internal static class SettingsSplashRefresh
    {
        private const string HostProcess = "ApplicationFrameHost";

        public static void Refresh()
        {
            try
            {
                Process[] hosts = Process.GetProcessesByName(HostProcess);
                if (hosts.Length == 0) return;

                try
                {
                    if (HasVisibleWindow(hosts)) return;

                    foreach (Process host in hosts)
                    {
                        try
                        {
                            host.Kill();
                            Logger.WriteLine("Restarted idle " + HostProcess + " to refresh Settings splash theme");
                        }
                        catch (Exception ex)
                        {
                            Logger.WriteLine("Can't stop " + HostProcess + ": " + ex.Message);
                        }
                    }
                }
                finally
                {
                    foreach (Process host in hosts) host.Dispose();
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't refresh Settings splash theme: " + ex.Message);
            }
        }

        // The host's visible top-level windows are the UWP frames it is displaying (hidden
        // windows such as IME helpers do not count). explorer.exe also owns a visible window
        // of the frame class, so match on the host's process ids only.
        private static bool HasVisibleWindow(Process[] hosts)
        {
            var hostIds = new HashSet<int>();
            foreach (Process host in hosts) hostIds.Add(host.Id);

            bool found = false;
            EnumWindows((hWnd, lParam) =>
            {
                if (found) return false;
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!hostIds.Contains((int)pid)) return true;
                found = true;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}
