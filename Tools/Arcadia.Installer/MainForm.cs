using System.Diagnostics;
using Arcadia.Setup;

namespace Arcadia.Installer;

internal sealed class MainForm : Form
{
    private readonly InstallerOptions _options;
    private readonly InstallEngine _engine = new();
    private readonly WindowsUninstallRegistration _registration = new();
    private readonly string _version = SetupVersion.Current;
    private readonly TextBox _directoryBox = new();
    private readonly Button _browseButton = new();
    private readonly CheckBox _desktopShortcutBox = new();
    private readonly CheckBox _launchBox = new();
    private readonly Button _installButton = new();
    private readonly Button _closeButton = new();
    private readonly Label _statusLabel = new();
    private readonly ProgressBar _progressBar = new();
    private bool _installing;

    public MainForm(InstallerOptions options)
    {
        _options = options;
        string? installedVersion = SafeInstalledVersion();
        string initialDirectory;
        try { initialDirectory = _engine.ResolveInstallDirectory(options); }
        catch { initialDirectory = ArcadiaInstallLayout.DefaultInstallDirectory; }
        BuildUi(installedVersion, initialDirectory);
    }

    private string? SafeInstalledVersion()
    {
        try { return _registration.GetInstalledVersion(); }
        catch { return null; }
    }

    private void BuildUi(string? installedVersion, string initialDirectory)
    {
        Text = installedVersion == null ? "Arcadia Setup" : "Arcadia Setup - Update";
        ClientSize = new Size(560, 350);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = true;
        BackColor = Color.FromArgb(15, 22, 38);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10f);

        var header = new Label
        {
            Text = "ARCADIA",
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = Color.FromArgb(140, 123, 255),
            AutoSize = true,
            Location = new Point(22, 16)
        };
        var subtitle = new Label
        {
            Text = installedVersion == null
                ? $"Install Arcadia {_version} for this user. No administrator rights are needed."
                : $"Arcadia {installedVersion} is installed. This updates it to {_version}. Your library, settings and media are kept.",
            ForeColor = Color.FromArgb(200, 210, 228),
            Location = new Point(24, 66),
            Size = new Size(512, 44)
        };
        var folderLabel = new Label
        {
            Text = "Install folder",
            ForeColor = Color.FromArgb(160, 176, 208),
            AutoSize = true,
            Location = new Point(24, 116)
        };
        _directoryBox.Location = new Point(24, 140);
        _directoryBox.Size = new Size(420, 28);
        _directoryBox.Text = initialDirectory;
        _directoryBox.BackColor = Color.FromArgb(22, 32, 52);
        _directoryBox.ForeColor = Color.White;
        _directoryBox.BorderStyle = BorderStyle.FixedSingle;
        _browseButton.Text = "Browse...";
        _browseButton.Location = new Point(452, 139);
        _browseButton.Size = new Size(84, 29);
        StyleSecondaryButton(_browseButton);
        _browseButton.Click += BrowseButton_Click;

        _desktopShortcutBox.Text = "Create a desktop shortcut";
        _desktopShortcutBox.Checked = _options.CreateDesktopShortcut;
        _desktopShortcutBox.AutoSize = true;
        _desktopShortcutBox.Location = new Point(24, 182);
        _desktopShortcutBox.ForeColor = Color.White;

        _launchBox.Text = "Launch Arcadia when setup finishes";
        _launchBox.Checked = true;
        _launchBox.AutoSize = true;
        _launchBox.Location = new Point(24, 208);
        _launchBox.ForeColor = Color.White;

        _progressBar.Location = new Point(24, 244);
        _progressBar.Size = new Size(512, 8);
        _progressBar.Minimum = 0;
        _progressBar.Maximum = 100;
        _progressBar.Style = ProgressBarStyle.Continuous;

        _statusLabel.Text = "Ready to install.";
        _statusLabel.Location = new Point(24, 258);
        _statusLabel.Size = new Size(512, 24);
        _statusLabel.ForeColor = Color.FromArgb(159, 176, 208);

        _installButton.Text = installedVersion == null ? "INSTALL ARCADIA" : "UPDATE ARCADIA";
        _installButton.Location = new Point(24, 296);
        _installButton.Size = new Size(210, 40);
        _installButton.BackColor = Color.FromArgb(140, 123, 255);
        _installButton.ForeColor = Color.White;
        _installButton.FlatStyle = FlatStyle.Flat;
        _installButton.FlatAppearance.BorderSize = 0;
        _installButton.Click += InstallButton_Click;

        _closeButton.Text = "Cancel";
        _closeButton.Location = new Point(246, 296);
        _closeButton.Size = new Size(100, 40);
        StyleSecondaryButton(_closeButton);
        _closeButton.Click += (_, _) => Close();

        Controls.AddRange(new Control[]
        {
            header, subtitle, folderLabel, _directoryBox, _browseButton, _desktopShortcutBox, _launchBox,
            _progressBar, _statusLabel, _installButton, _closeButton
        });
        AcceptButton = _installButton;
        CancelButton = _closeButton;
        FormClosing += (_, e) => { if (_installing) e.Cancel = true; };
        Shown += (_, _) =>
        {
            if (Program.OpenPayload() == null)
            {
                _statusLabel.Text = "This setup file has no embedded payload.";
                _installButton.Enabled = false;
            }
        };
    }

    private static void StyleSecondaryButton(Button button)
    {
        button.BackColor = Color.FromArgb(30, 42, 68);
        button.ForeColor = Color.White;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
    }

    private void BrowseButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the Arcadia install folder",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(_directoryBox.Text) ? _directoryBox.Text : ArcadiaInstallLayout.DefaultInstallDirectory
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            string selected = dialog.SelectedPath;
            if (!string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(selected)), ArcadiaInstallLayout.ProductName, StringComparison.OrdinalIgnoreCase))
                selected = Path.Combine(selected, ArcadiaInstallLayout.ProductName);
            _directoryBox.Text = selected;
        }
    }

    private async void InstallButton_Click(object? sender, EventArgs e)
    {
        if (_installing) return;
        string directory;
        try { directory = InstallEngine.ValidateInstallDirectory(_directoryBox.Text); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Arcadia Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (Program.OpenPayload() == null)
        {
            MessageBox.Show(this, "This setup file does not contain the Arcadia app payload. Build it with build-installer.ps1.",
                "Arcadia Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var installOptions = new InstallerOptions
        {
            Silent = false,
            InstallDirectory = directory,
            WaitForProcessId = _options.WaitForProcessId,
            Relaunch = false,
            CreateDesktopShortcut = _desktopShortcutBox.Checked,
            CreateStartMenuShortcut = true,
            WriteUninstallRegistry = true
        };
        bool launch = _launchBox.Checked || _options.Relaunch;
        _installing = true;
        SetBusy(true);
        _progressBar.Style = ProgressBarStyle.Marquee;
        _statusLabel.Text = "Installing...";
        try
        {
            InstallResult result = await Task.Run(() =>
            {
                using Stream payload = Program.OpenPayload() ?? throw new InvalidOperationException("The setup payload is missing.");
                return _engine.Install(payload, _version, installOptions, message =>
                {
                    try
                    {
                        if (!IsDisposed && IsHandleCreated) BeginInvoke(() => _statusLabel.Text = message);
                    }
                    catch { }
                });
            });
            foreach (string warning in result.Warnings) Program.WriteLog("Warning: " + warning);
            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Value = 100;
            _statusLabel.Text = $"Arcadia {result.Version} is installed.";
            if (launch) StartInstalledApp(result.InstallDirectory);
            _installing = false;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Program.WriteLog("Install failed: " + ex.Message);
            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Value = 0;
            _statusLabel.Text = "Install failed.";
            _installing = false;
            SetBusy(false);
            MessageBox.Show(this, "Arcadia could not be installed:\n\n" + ex.Message, "Arcadia Setup",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void StartInstalledApp(string installDirectory)
    {
        string executable = Path.Combine(installDirectory, ArcadiaInstallLayout.ExecutableName);
        if (!File.Exists(executable)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = installDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Program.WriteLog("Could not start Arcadia after install: " + ex.Message);
        }
    }

    private void SetBusy(bool busy)
    {
        _directoryBox.Enabled = !busy;
        _browseButton.Enabled = !busy;
        _desktopShortcutBox.Enabled = !busy;
        _launchBox.Enabled = !busy;
        _installButton.Enabled = !busy;
        _closeButton.Enabled = !busy;
    }
}
