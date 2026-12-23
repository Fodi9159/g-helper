// Source-contract checks: the WinForms click handlers and InputDispatcher can't run without a
// message loop, so these verify that both entry points call the shared theme path.
internal static class ThemeEntryPointChecks
{
    public static (string Name, Action Run)[] All { get; } =
    {
        (nameof(Settings_ButtonsUseSharedSetTheme), Settings_ButtonsUseSharedSetTheme),
        (nameof(Settings_ToggleThemeUsesThemeControl), Settings_ToggleThemeUsesThemeControl),
        (nameof(Settings_HasNoCallerSideTaskRun), Settings_HasNoCallerSideTaskRun),
        (nameof(DarkModeKey_UsesToggleTheme), DarkModeKey_UsesToggleTheme),
        (nameof(WindowsUiMode_UsesThemeControl), WindowsUiMode_UsesThemeControl),
        (nameof(ThemeControl_BroadcastsAndRefreshesSettingsSplash), ThemeControl_BroadcastsAndRefreshesSettingsSplash),
    };

    private static void Settings_ButtonsUseSharedSetTheme()
    {
        string settings = Read("app/Settings.cs");
        Contains("buttonLightMode.Click += ButtonLightMode_Click", settings, "Settings.cs");
        Contains("SetTheme(false)", settings, "Settings.cs");
        Contains("SetTheme(true)", settings, "Settings.cs");
    }

    private static void Settings_ToggleThemeUsesThemeControl()
    {
        string settings = Read("app/Settings.cs");
        Contains("public bool ToggleTheme()", settings, "Settings.cs");
        Contains("ThemeControl.ToggleDark()", settings, "Settings.cs");
    }

    private static void Settings_HasNoCallerSideTaskRun()
    {
        NotContains("Task.Run(() => ThemeControl.SetDark", Read("app/Settings.cs"), "Settings.cs");
    }

    private static void DarkModeKey_UsesToggleTheme()
    {
        string input = Read("app/Input/InputDispatcher.cs");
        Contains("Program.settingsForm.ToggleTheme()", input, "InputDispatcher.cs");
        NotContains("!ThemeControl.IsDark()", DarkModeCase(input), "InputDispatcher.cs darkmode case");
    }

    private static void WindowsUiMode_UsesThemeControl()
    {
        string branch = WindowsBranch(Read("app/UI/RForm.cs"));
        Contains("return GHelper.Helpers.ThemeControl.IsDark();", branch, "RForm.cs ui_mode=windows branch");
        NotContains("CheckSystemDarkModeStatus()", branch, "RForm.cs ui_mode=windows branch");
    }

    private static void ThemeControl_BroadcastsAndRefreshesSettingsSplash()
    {
        string theme = Read("app/Helpers/ThemeControl.cs");
        Contains("WM_THEMECHANGED", theme, "ThemeControl.cs");
        Contains("SettingsSplashRefresh.Refresh()", theme, "ThemeControl.cs");

        string splash = Read("app/Helpers/SettingsSplashRefresh.cs");
        Contains("ApplicationFrameHost", splash, "SettingsSplashRefresh.cs");
        Contains("IsWindowVisible", splash, "SettingsSplashRefresh.cs");
    }

    private static string DarkModeCase(string source)
    {
        int start = IndexOf(source, "case \"darkmode\":", "InputDispatcher.cs");
        int end = IndexOf(source, "case \"touchpad\":", "InputDispatcher.cs");
        return source.Substring(start, end - start);
    }

    private static string WindowsBranch(string source)
    {
        int start = IndexOf(source, "== \"windows\"", "RForm.cs");
        int end = source.IndexOf('}', start);
        if (end < 0) throw new InvalidOperationException("RForm.cs: ui_mode=windows branch has no closing brace");
        return source.Substring(start, end - start);
    }

    private static int IndexOf(string haystack, string needle, string label)
    {
        int index = haystack.IndexOf(needle, StringComparison.Ordinal);
        if (index < 0) throw new InvalidOperationException($"{label}: missing '{needle}'");
        return index;
    }

    private static void Contains(string needle, string haystack, string label)
    {
        if (!haystack.Contains(needle, StringComparison.Ordinal))
            throw new InvalidOperationException($"{label}: missing '{needle}'");
    }

    private static void NotContains(string needle, string haystack, string label)
    {
        if (haystack.Contains(needle, StringComparison.Ordinal))
            throw new InvalidOperationException($"{label}: unexpected '{needle}'");
    }

    private static string Read(string relativePath)
    {
        return File.ReadAllText(Path.Combine(RepoRoot(), relativePath));
    }

    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir, "app", "Settings.cs"))) return dir;
            dir = Path.GetDirectoryName(dir);
        }
        throw new InvalidOperationException("Repository root not found above " + AppContext.BaseDirectory);
    }
}
