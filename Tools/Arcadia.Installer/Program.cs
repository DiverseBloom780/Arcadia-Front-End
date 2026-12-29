using System.Diagnostics;
using System.Text;
using Arcadia.Setup;

namespace Arcadia.Installer;

internal static class Program
{
    internal const string PayloadResourceName = "ArcadiaSetup.payload.zip";
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "ArcadiaSetup.log");

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        bool silentRequested = args.Any(arg => string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase));
        if (!InstallerOptions.TryParse(args, out InstallerOptions options, out string? error))
        {
            WriteLog("Invalid setup options: " + error);
            if (!silentRequested) MessageBox.Show(error, "Arcadia Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
        if (options.Silent) return RunSilent(options);
        Application.Run(new MainForm(options));
        return 0;
    }

    internal static Stream? OpenPayload() =>
        typeof(Program).Assembly.GetManifestResourceStream(PayloadResourceName);

    private static int RunSilent(InstallerOptions options)
    {
        try
        {
            using Stream? payload = OpenPayload();
            if (payload == null)
            {
                WriteLog("The setup file has no embedded Arcadia payload.");
                return 3;
            }
            var engine = new InstallEngine();
            InstallResult result = engine.Install(payload, SetupVersion.Current, options, WriteLog);
            foreach (string warning in result.Warnings) WriteLog("Warning: " + warning);
            WriteLog($"Installed Arcadia {result.Version} to {result.InstallDirectory}");
            if (options.Relaunch)
            {
                string executable = Path.Combine(result.InstallDirectory, ArcadiaInstallLayout.ExecutableName);
                if (File.Exists(executable))
                    Process.Start(new ProcessStartInfo { FileName = executable, WorkingDirectory = result.InstallDirectory, UseShellExecute = true });
            }
            return 0;
        }
        catch (Exception ex)
        {
            WriteLog("Install failed: " + ex.Message);
            return 1;
        }
    }

    internal static void WriteLog(string message)
    {
        try { File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}", Encoding.UTF8); }
        catch { }
    }
}
