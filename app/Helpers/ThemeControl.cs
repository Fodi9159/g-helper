using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace GHelper.Helpers
{
    public static class ThemeControl
    {

        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        // Same broadcasts Windows Settings and PowerToys Light Switch send so apps and the
        // shell re-read the theme.
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint WM_THEMECHANGED = 0x031A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string? lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        public static bool IsDark()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
                object? value = key?.GetValue("AppsUseLightTheme");
                if (value is null) return false;
                return Convert.ToInt32(value) <= 0;
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't read theme registry: " + ex.Message);
                return false;
            }
        }

        // Switches are applied one at a time by this queue, so rapid clicks or key presses
        // can't interleave registry writes or finish on a stale state. Requests made while a
        // switch is applying are coalesced into one follow-up apply of the latest target.
        private static readonly LatestRequestQueue themeRequests = new(
            IsDark,
            ApplyDark,
            work => Task.Run(work),
            ex => Logger.WriteLine("Theme request failed: " + ex.Message));

        // Apps re-read the theme only when they receive the ImmersiveColorSet broadcast.
        // During a rapid burst an app can miss the final broadcast (it's busy applying an
        // earlier one), so re-broadcast a moment after the LAST toggle — the timer is
        // reset on every apply, so it fires only once the burst has settled.
        private static readonly System.Threading.Timer followUpTimer = new(
            _ => BroadcastThemeChange(), null, Timeout.Infinite, Timeout.Infinite);

        // Non-blocking: the switch is queued and applied in order on a background thread.
        public static void SetDark(bool dark) => themeRequests.Request(dark);

        // Toggles from the latest requested state (or the registry when idle) and returns the
        // queued target, so callers can show the result without reading the registry themselves.
        public static bool ToggleDark() => themeRequests.Toggle();

        // Called only by the request queue, one call at a time.
        private static void ApplyDark(bool dark)
        {
            int value = dark ? 0 : 1;

            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(PersonalizeKey);
                key.SetValue("AppsUseLightTheme", value, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", value, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't set theme registry: " + ex.Message);
            }

            // Re-theme GHelper itself right away — the registry is already written, so the
            // visible window flips now instead of waiting for the broadcast round-trip. When
            // the broadcast arrives later, InitTheme sees no change and skips the heavy work.
            try
            {
                // The form can be disposed mid-shutdown between the check and the call
                Program.settingsForm?.BeginInvoke(() =>
                {
                    Program.settingsForm.InitTheme();
                    Program.settingsForm.VisualiseIcon(true);
                    Program.settingsForm.VisualiseTheme();
                });
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Can't re-theme main form on switch: " + ex.Message);
            }

            // Windows Settings switches the mode by writing AppsUseLightTheme /
            // SystemUsesLightTheme in HKCU. The visual switch happens when the
            // ImmersiveColorSet broadcast arrives below.
            BroadcastThemeChange();

            // The Settings splash is drawn by ApplicationFrameHost from cached title-bar
            // colors that only refresh while a Settings frame is open. End the idle host
            // so the next Settings launch matches the switch.
            SettingsSplashRefresh.Refresh();

            // The 1s follow-up re-broadcast covers apps that were too busy to apply it in time.
            followUpTimer.Change(1000, Timeout.Infinite);
        }

        private static void BroadcastThemeChange()
        {
            // Broadcast WM_SETTINGCHANGE (ImmersiveColorSet) and WM_THEMECHANGED to all windows.
            // SMTO_ABORTIFHUNG with a short timeout keeps one slow app from stalling the switch.
            // Windows that were too busy to apply it in time get a second chance from the
            // 1s follow-up re-broadcast.
            UIntPtr result;
            SendMessageTimeout((IntPtr)0xFFFF, WM_SETTINGCHANGE, UIntPtr.Zero, "ImmersiveColorSet", SMTO_ABORTIFHUNG, 500, out result);
            SendMessageTimeout((IntPtr)0xFFFF, WM_THEMECHANGED, UIntPtr.Zero, null, SMTO_ABORTIFHUNG, 500, out result);
        }

    }
}
