using System;
using System.Linq;
using System.Windows;
using Arcadia.Core.Services;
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

        protected override void OnExit(ExitEventArgs e)
        {
            _runtimeMetrics?.Dispose();
            base.OnExit(e);
        }
    }
}
