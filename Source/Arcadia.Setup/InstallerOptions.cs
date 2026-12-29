namespace Arcadia.Setup;

/// <summary>
/// Command-line options for ArcadiaSetup. The updater uses --silent, --wait-for and --relaunch;
/// installs are per-user and never request administrator rights.
/// </summary>
public sealed class InstallerOptions
{
    public bool Silent { get; init; }
    public string? InstallDirectory { get; init; }
    public int? WaitForProcessId { get; init; }
    public bool Relaunch { get; init; }
    public bool CreateDesktopShortcut { get; init; } = true;
    public bool CreateStartMenuShortcut { get; init; } = true;
    public bool WriteUninstallRegistry { get; init; } = true;

    public static bool TryParse(IReadOnlyList<string> args, out InstallerOptions options, out string? error)
    {
        bool silent = false, relaunch = false, desktop = true, startMenu = true, registry = true;
        string? directory = null;
        int? waitFor = null;
        options = new InstallerOptions();
        error = null;
        for (int index = 0; index < args.Count; index++)
        {
            string argument = args[index] ?? string.Empty;
            string name = argument;
            string? inlineValue = null;
            int equals = argument.IndexOf('=');
            if (equals > 0)
            {
                name = argument[..equals];
                inlineValue = argument[(equals + 1)..];
            }
            switch (name.ToLowerInvariant())
            {
                case "--silent": silent = true; break;
                case "--relaunch": relaunch = true; break;
                case "--no-desktop-shortcut": desktop = false; break;
                case "--no-start-menu-shortcut": startMenu = false; break;
                case "--no-registry": registry = false; break;
                case "--dir":
                    directory = inlineValue ?? NextValue(args, ref index);
                    if (string.IsNullOrWhiteSpace(directory))
                    {
                        error = "--dir requires a directory path.";
                        return false;
                    }
                    break;
                case "--wait-for":
                    string? value = inlineValue ?? NextValue(args, ref index);
                    if (!int.TryParse(value, out int processId) || processId <= 0)
                    {
                        error = "--wait-for requires a process ID.";
                        return false;
                    }
                    waitFor = processId;
                    break;
                default:
                    error = $"Unknown setup option: {argument}";
                    return false;
            }
        }
        if (directory != null)
        {
            directory = directory.Trim();
            if (!Path.IsPathFullyQualified(directory))
            {
                error = "--dir requires a full directory path.";
                return false;
            }
            directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        }
        options = new InstallerOptions
        {
            Silent = silent,
            InstallDirectory = directory,
            WaitForProcessId = waitFor,
            Relaunch = relaunch,
            CreateDesktopShortcut = desktop,
            CreateStartMenuShortcut = startMenu,
            WriteUninstallRegistry = registry
        };
        return true;
    }

    private static string? NextValue(IReadOnlyList<string> args, ref int index) =>
        index + 1 < args.Count ? args[++index] : null;
}
