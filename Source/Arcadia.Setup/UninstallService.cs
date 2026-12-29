namespace Arcadia.Setup;

public static class UninstallService
{
    /// <summary>Removes the per-user uninstall entry and shortcuts. User data is not touched.</summary>
    public static IReadOnlyList<string> RemoveWindowsIntegration(IShortcutService shortcuts, IUninstallRegistration registration)
    {
        var warnings = new List<string>();
        try { registration.Remove(); }
        catch (Exception ex) { warnings.Add("The uninstall entry was not removed: " + ex.Message); }
        foreach (string shortcut in new[] { ArcadiaInstallLayout.StartMenuShortcutPath, ArcadiaInstallLayout.DesktopShortcutPath })
        {
            try { shortcuts.DeleteShortcut(shortcut); }
            catch (Exception ex) { warnings.Add("A shortcut was not removed: " + ex.Message); }
        }
        return warnings;
    }

    /// <summary>Schedules removal of the program folder after the running Arcadia process exits.</summary>
    public static void ScheduleInstallDirectoryRemovalAfterExit(string installDirectory)
    {
        InstallEngine.ScheduleRemovalAfterExit(installDirectory);
    }
}
