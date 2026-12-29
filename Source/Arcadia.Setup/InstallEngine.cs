using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace Arcadia.Setup;

/// <summary>
/// Installs the embedded single-file app payload for the current user. Existing program files are
/// backed up before replacement; user data in %AppData%\Arcadia is never touched.
/// </summary>
public sealed class InstallEngine
{
    private const long MaxPayloadBytes = 1024L * 1024L * 1024L;
    private const int MaxPayloadEntries = 5000;
    private readonly IShortcutService _shortcuts;
    private readonly IUninstallRegistration _registration;

    public InstallEngine(IShortcutService? shortcuts = null, IUninstallRegistration? registration = null)
    {
        _shortcuts = shortcuts ?? new WindowsShortcutService();
        _registration = registration ?? new WindowsUninstallRegistration();
    }

    public string ResolveInstallDirectory(InstallerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        string? registered = options.InstallDirectory == null ? TryGetInstalledLocation() : null;
        string candidate = options.InstallDirectory ??
                           (!string.IsNullOrWhiteSpace(registered) ? registered : ArcadiaInstallLayout.DefaultInstallDirectory);
        return ValidateInstallDirectory(candidate);
    }

    public static string ValidateInstallDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("An install folder is required.");
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string? root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrWhiteSpace(fullPath) || string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Arcadia cannot be installed in a drive root.");
        return fullPath;
    }

    public InstallResult Install(Stream payloadZip, string version, InstallerOptions options, Action<string>? report = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payloadZip);
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(version)) throw new ArgumentException("A version is required.", nameof(version));
        string installDirectory = ResolveInstallDirectory(options);
        if (options.WaitForProcessId is int waitFor) WaitForProcess(waitFor, TimeSpan.FromSeconds(90));
        WaitForRunningArcadia(installDirectory, options.Silent ? TimeSpan.FromSeconds(20) : TimeSpan.FromSeconds(5));

        string staging = Path.Combine(Path.GetTempPath(), "ArcadiaSetup-" + Guid.NewGuid().ToString("N"));
        try
        {
            report?.Invoke("Extracting Arcadia...");
            Directory.CreateDirectory(staging);
            ExtractPayload(payloadZip, staging, cancellationToken);
            string stagedExecutable = Path.Combine(staging, ArcadiaInstallLayout.ExecutableName);
            if (!File.Exists(stagedExecutable))
                throw new InvalidOperationException("The setup payload does not contain Arcadia.exe.");

            Directory.CreateDirectory(installDirectory);
            string installedExecutable = Path.Combine(installDirectory, ArcadiaInstallLayout.ExecutableName);
            string? backupPath = null;
            if (File.Exists(installedExecutable))
            {
                report?.Invoke("Backing up the previous version...");
                string backupDirectory = Path.Combine(installDirectory, ArcadiaInstallLayout.BackupDirectoryName);
                Directory.CreateDirectory(backupDirectory);
                backupPath = Path.Combine(backupDirectory, ArcadiaInstallLayout.BackupExecutableName);
                File.Copy(installedExecutable, backupPath, overwrite: true);
            }

            report?.Invoke("Installing Arcadia...");
            try
            {
                CopyDirectory(staging, installDirectory, cancellationToken);
            }
            catch
            {
                if (backupPath != null && File.Exists(backupPath))
                    File.Copy(backupPath, installedExecutable, overwrite: true);
                throw;
            }
            WriteManifest(installDirectory, version);

            var warnings = new List<string>();
            report?.Invoke("Creating shortcuts...");
            if (options.CreateStartMenuShortcut)
                TryIntegration(() => _shortcuts.CreateShortcut(ArcadiaInstallLayout.StartMenuShortcutPath,
                    installedExecutable, installDirectory, "Arcadia game frontend"), "Start Menu shortcut", warnings);
            if (options.CreateDesktopShortcut)
                TryIntegration(() => _shortcuts.CreateShortcut(ArcadiaInstallLayout.DesktopShortcutPath,
                    installedExecutable, installDirectory, "Arcadia game frontend"), "Desktop shortcut", warnings);
            if (options.WriteUninstallRegistry)
            {
                long sizeBytes = new FileInfo(installedExecutable).Length;
                int estimatedSizeKb = (int)Math.Clamp(sizeBytes / 1024, 1, int.MaxValue);
                TryIntegration(() => _registration.Register(installDirectory, version, estimatedSizeKb),
                    "uninstall entry", warnings);
            }
            report?.Invoke("Arcadia is installed.");
            return new InstallResult { InstallDirectory = installDirectory, Version = version, Warnings = warnings };
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
        }
    }

    public static void ScheduleRemovalAfterExit(string installDirectory)
    {
        string fullPath = ValidateInstallDirectory(installDirectory);
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{fullPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(startInfo)?.Dispose();
    }

    private string? TryGetInstalledLocation()
    {
        try { return _registration.GetInstallLocation(); }
        catch { return null; }
    }

    private static void ExtractPayload(Stream payloadZip, string staging, CancellationToken cancellationToken)
    {
        using var archive = new ZipArchive(payloadZip, ZipArchiveMode.Read, leaveOpen: true);
        string stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        long totalBytes = 0;
        int entryCount = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++entryCount > MaxPayloadEntries)
                throw new InvalidOperationException("The setup payload contains too many files.");
            string name = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (name.StartsWith('/') || name.Contains(':') || name.Split('/').Any(part => part == ".."))
                throw new InvalidOperationException("The setup payload contains an unsafe path.");
            string destination = Path.GetFullPath(Path.Combine(staging, name));
            if (!destination.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The setup payload contains an unsafe path.");
            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            totalBytes += entry.Length;
            if (totalBytes > MaxPayloadBytes)
                throw new InvalidOperationException("The setup payload is too large.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static void CopyDirectory(string source, string destination, CancellationToken cancellationToken)
    {
        foreach (string directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static void WriteManifest(string installDirectory, string version)
    {
        var manifest = new InstallManifest { Version = version, InstalledAtUtc = DateTime.UtcNow.ToString("O") };
        File.WriteAllText(Path.Combine(installDirectory, ArcadiaInstallLayout.ManifestFileName),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void WaitForProcess(int processId, TimeSpan timeout)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.HasExited && !process.WaitForExit((int)timeout.TotalMilliseconds))
                throw new InvalidOperationException("Arcadia is still running. Close it and run setup again.");
        }
        catch (ArgumentException) { }
    }

    private static void WaitForRunningArcadia(string installDirectory, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (HasRunningArcadia(installDirectory))
        {
            if (stopwatch.Elapsed >= timeout)
                throw new InvalidOperationException("Arcadia is running. Close Arcadia and run setup again.");
            Thread.Sleep(250);
        }
    }

    private static bool HasRunningArcadia(string installDirectory)
    {
        string prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDirectory)) + Path.DirectorySeparatorChar;
        foreach (Process process in Process.GetProcessesByName("Arcadia"))
        {
            try
            {
                if (!process.HasExited && process.MainModule?.FileName is string path &&
                    path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            finally { process.Dispose(); }
        }
        return false;
    }

    private static void TryIntegration(Action action, string label, List<string> warnings)
    {
        try { action(); }
        catch (Exception ex) { warnings.Add($"Could not create the {label}: {ex.Message}"); }
    }
}
