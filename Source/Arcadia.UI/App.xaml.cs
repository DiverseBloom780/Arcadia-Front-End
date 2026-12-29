using System;
using System.IO;
using System.Linq;
using System.Windows;
using Arcadia.Core.Services;
using Arcadia.Setup;
using Arcadia.UI.Services;

namespace Arcadia.UI
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        private WpfRuntimeMetricsRecorder? _runtimeMetrics;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (e.Args.Any(arg => string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase)))
            {
                RunUninstall(e.Args);
                return;
            }
            try
            {
                bool measureRuntime = e.Args.Contains("--measure-runtime", StringComparer.OrdinalIgnoreCase);
                if (measureRuntime && !e.Args.Contains("--test-mode", StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("--measure-runtime is allowed only with --test-mode and an explicit --data-root.");
                // Resolve and validate the selected profile before constructing any writer-capable service.
                var dataPaths = ApplicationDataPaths.Resolve(e.Args);
                dataPaths.ValidateIsolation();
                if (measureRuntime) _runtimeMetrics = new WpfRuntimeMetricsRecorder(dataPaths);
                var mainWindow = new MainWindow(dataPaths, _runtimeMetrics);
                mainWindow.ContentRendered += (_, _) => _runtimeMetrics?.MarkWindowRendered();
                mainWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Arcadia could not establish a safe application data profile and will close.\n\n{ex.Message}",
                    "Arcadia Startup Safety", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(-1);
            }
        }

        /// <summary>
        /// Removes the per-user program files, shortcuts and uninstall entry. The Arcadia data
        /// folder in %AppData%\Arcadia (library, settings, media) is kept.
        /// </summary>
        private static void RunUninstall(string[] args)
        {
            bool silent = args.Any(arg => string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase));
            string? processPath = Environment.ProcessPath;
            string installDirectory = processPath == null ? string.Empty : Path.GetDirectoryName(processPath) ?? string.Empty;
            var registration = new WindowsUninstallRegistration();
            string? registeredDirectory = null;
            try { registeredDirectory = registration.GetInstallLocation(); }
            catch { }
            bool isInstalledCopy = !string.IsNullOrWhiteSpace(installDirectory) &&
                                   !string.IsNullOrWhiteSpace(registeredDirectory) &&
                                   string.Equals(
                                       Path.TrimEndingDirectorySeparator(Path.GetFullPath(registeredDirectory)),
                                       Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDirectory)),
                                       StringComparison.OrdinalIgnoreCase) &&
                                   File.Exists(Path.Combine(installDirectory, ArcadiaInstallLayout.ExecutableName));
            if (!isInstalledCopy)
            {
                if (!silent)
                    MessageBox.Show("Arcadia is not installed in this folder. Nothing was removed.", "Uninstall Arcadia",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                Current.Shutdown(1);
                return;
            }
            if (!silent && MessageBox.Show(
                    "Remove Arcadia from this PC?\n\nYour game library, settings, artwork and media in %AppData%\\Arcadia are kept.",
                    "Uninstall Arcadia", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                Current.Shutdown(0);
                return;
            }
            UninstallService.RemoveWindowsIntegration(new WindowsShortcutService(), registration);
            UninstallService.ScheduleInstallDirectoryRemovalAfterExit(installDirectory);
            if (!silent)
                MessageBox.Show("Arcadia is being removed. Your library, settings and media were kept.", "Uninstall Arcadia",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            Current.Shutdown(0);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _runtimeMetrics?.Dispose();
            base.OnExit(e);
        }
    }
}
