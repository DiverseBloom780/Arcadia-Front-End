using System.Reflection;

namespace Arcadia.Setup;

public static class ArcadiaInstallLayout
{
    public const string ProductName = "Arcadia";
    public const string ExecutableName = "Arcadia.exe";
    public const string ManifestFileName = "install.json";
    public const string BackupDirectoryName = "backup";
    public const string BackupExecutableName = "Arcadia.previous.exe";
    public const string UninstallRegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Arcadia";

    public static string DefaultInstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", ProductName);

    public static string StartMenuShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ProductName + ".lnk");

    public static string DesktopShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ProductName + ".lnk");
}

public sealed class InstallManifest
{
    public string Version { get; set; } = string.Empty;
    public string InstalledAtUtc { get; set; } = string.Empty;
}

public sealed class InstallResult
{
    public string InstallDirectory { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

public interface IShortcutService
{
    void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description);
    void DeleteShortcut(string shortcutPath);
}

public interface IUninstallRegistration
{
    void Register(string installDirectory, string version, int estimatedSizeKb);
    void Remove();
    string? GetInstalledVersion();
    string? GetInstallLocation();
}

public static class SetupVersion
{
    public static string Current { get; } = Resolve();

    private static string Resolve()
    {
        var assembly = typeof(SetupVersion).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            int metadata = informational.IndexOf('+');
            if (metadata >= 0) informational = informational[..metadata];
            informational = informational.Trim();
            if (informational.Length > 0) return informational;
        }
        Version? version = assembly.GetName().Version;
        return version == null ? "1.0.0" : $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }
}
