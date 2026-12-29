using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Arcadia.Setup;

/// <summary>Creates and removes per-user Windows shortcuts through the built-in WScript.Shell object.</summary>
public sealed class WindowsShortcutService : IShortcutService
{
    public void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) throw new InvalidOperationException("Windows Script Host is not available.");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType) ?? throw new InvalidOperationException("Windows Script Host could not be started.");
            dynamic dynamicShell = shell;
            shortcut = dynamicShell.CreateShortcut(shortcutPath);
            dynamic link = shortcut;
            link.TargetPath = targetPath;
            link.WorkingDirectory = workingDirectory;
            link.Description = description;
            link.IconLocation = targetPath + ",0";
            link.Save();
            Marshal.FinalReleaseComObject(shortcut);
            shortcut = null;
            Marshal.FinalReleaseComObject(shell);
            shell = null;
        }
        finally
        {
            if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }

    public void DeleteShortcut(string shortcutPath)
    {
        if (File.Exists(shortcutPath)) File.Delete(shortcutPath);
    }
}

/// <summary>Writes the per-user "Apps &amp; features" entry under HKCU. No administrator rights are needed.</summary>
public sealed class WindowsUninstallRegistration : IUninstallRegistration
{
    private const string KeyPath = ArcadiaInstallLayout.UninstallRegistryKeyPath;

    public void Register(string installDirectory, string version, int estimatedSizeKb)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true)
            ?? throw new InvalidOperationException("The uninstall registry key could not be created.");
        string executable = Path.Combine(installDirectory, ArcadiaInstallLayout.ExecutableName);
        key.SetValue("DisplayName", ArcadiaInstallLayout.ProductName);
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", ArcadiaInstallLayout.ProductName);
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("DisplayIcon", executable);
        key.SetValue("UninstallString", $"\"{executable}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{executable}\" --uninstall --silent");
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", Math.Max(1, estimatedSizeKb), RegistryValueKind.DWord);
    }

    public void Remove() => Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);

    public string? GetInstalledVersion() => Read("DisplayVersion");

    public string? GetInstallLocation() => Read("InstallLocation");

    private static string? Read(string valueName)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(valueName) as string;
    }
}
