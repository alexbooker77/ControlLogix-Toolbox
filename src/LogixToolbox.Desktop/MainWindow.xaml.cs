using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Windows.Media;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace LogixToolbox.Desktop;

public partial class MainWindow : Window
{
    private Process? _process;
    private bool _running;
    private bool _checkingUpdates;
    private string? _lastValidationReport;
    private bool _organizerPreviewReady;
    private bool _organizerCopyRequested;

    public MainWindow()
    {
        InitializeComponent();
        Title = "Logix Toolbox " + UpdateChannel.DisplayName;
        SetUpdateStatus(UpdateChannel.ReleaseTag, "Installed version. GitHub update check has not completed.");
        UpdateSdkStatus();
        ContentRendered += async (_, _) => await CheckForUpdatesCoreAsync(showNoUpdate: false);
    }

    private const string GithubReleases =
        "https://github.com/alexbooker77/ra-logix-designer-vcs-custom-tools/releases";

    private static void OpenReleasePage(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not open GitHub in your browser: " + ex.Message +
                "\\n\\nYou can visit " + GithubReleases + " manually.",
                "Open downloads", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenBetaDownloads(object sender, RoutedEventArgs e) =>
        OpenReleasePage(GithubReleases);

    private void OpenStableDownloads(object sender, RoutedEventArgs e) =>
        OpenReleasePage(GithubReleases + "/latest");

    private void SetUpdateStatus(string message, string explanation, bool warning = false)
    {
        UpdateStatusText.Text = UpdateChannel.DisplayName + " · " + message;
        UpdateStatusText.ToolTip = UpdateChannel.DisplayName + " " + ReleaseUpdater.InstalledTag +
            "\\n" + explanation;
        UpdateStatusText.Foreground = warning
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(157, 83, 9))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(86, 101, 121));
    }

    private static (string status, string explanation) ExplainUpdateError(Exception ex, bool downloading)
    {
        var action = downloading ? "download failed" : "not checked";
        if (ex is TaskCanceledException || ex is OperationCanceledException)
            return ("Connection timed out · " + action,
                "The request to GitHub took too long. Check internet connectivity, VPN or firewall, then try Tools → Check for updates.");

        if (ex is HttpRequestException http)
        {
            if (http.StatusCode == HttpStatusCode.Forbidden ||
                http.StatusCode == HttpStatusCode.TooManyRequests)
                return ("GitHub access limited · " + action,
                    "GitHub returned an access or rate-limit error (HTTP " + (int)http.StatusCode.Value +
                    "). Try again later or check your network's GitHub access.");
            if (http.StatusCode is { } status)
                return ("GitHub HTTP " + (int)status + " · " + action,
                    "GitHub responded with HTTP " + (int)status +
                    ". The application cannot confirm a newer version.");
            return ("GitHub unreachable · " + action,
                "Logix Toolbox could not connect to GitHub. Wi-Fi, internet access, DNS, a proxy, VPN, or a firewall might be the cause. The installed version still works offline.");
        }
        if (ex is System.Text.Json.JsonException)
            return ("Invalid release data · " + action,
                "GitHub responded with release information that could not be parsed. No update was installed.");
        if (ex is InvalidOperationException)
            return ("Verification issue · " + action,
                ex.Message + " The application did not install an unverified update.");
        return ("Update error · " + action,
            ex.GetType().Name + ": " + ex.Message);
    }

    private void CopyLog(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(LogBox.Text))
            System.Windows.Clipboard.SetText(LogBox.Text);
    }

    private void OpenReport(object sender, RoutedEventArgs e)
    {
        if (_lastValidationReport is null || !File.Exists(_lastValidationReport)) return;
        try
        {
            Process.Start(new ProcessStartInfo(_lastValidationReport) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not open validation report: " + ex.Message,
                "Open report", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BrowseReport(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text report (*.txt)|*.txt",
            DefaultExt = ".txt",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog() == true) ReportPath.Text = dialog.FileName;
    }

    private static string SuggestedReportPath(string originalL5x)
    {
        var folder = Path.GetDirectoryName(originalL5x);
        if (string.IsNullOrWhiteSpace(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(folder, Path.GetFileNameWithoutExtension(originalL5x) +
            "_validation_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
    }

    private void ShowPrerequisites(object sender, RoutedEventArgs e)
    {
        System.Windows.MessageBox.Show(PrerequisiteChecks.Summary(),
            "Logix Toolbox — Prerequisite checks", MessageBoxButton.OK, MessageBoxImage.Information);
        UpdateSdkStatus();
    }

    private async void CheckForUpdates(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesCoreAsync(showNoUpdate: true);

    private async Task CheckForUpdatesCoreAsync(bool showNoUpdate)
    {
        if (_checkingUpdates || _running) return;
        _checkingUpdates = true;
        CheckUpdatesMenuItem.IsEnabled = false;
        SetUpdateStatus("Checking updates…", "Contacting GitHub for " + UpdateChannel.DisplayName + " releases.");
        bool downloading = false;
        try
        {
            var update = await ReleaseUpdater.FindUpdateAsync();
            if (update is null)
            {
                SetUpdateStatus(ReleaseUpdater.InstalledTag + " · Up to date", "GitHub was reached. No newer " + UpdateChannel.DisplayName + " release was found.");
                if (showNoUpdate)
                    System.Windows.MessageBox.Show("You're running the latest published Logix Toolbox " + UpdateChannel.DisplayName + " release.",
                        "No update available", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SetUpdateStatus(update.Tag + " available", "A newer " + UpdateChannel.DisplayName + " installer is published on GitHub.");
            if (_running) return;
            var decision = System.Windows.MessageBox.Show(
                "Logix Toolbox " + UpdateChannel.DisplayName + " " + update.Tag + " is available.\n\n" +
                "Download the installer from the official GitHub Release, verify its SHA-256 checksum, " +
                "then run the installer?\n\n" +
                "The app will close after the installer starts. " +
                "Your existing Rockwell SDK installation and local integration worker will not be deliberately removed.",
                "Update Logix Toolbox " + UpdateChannel.DisplayName, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (decision != MessageBoxResult.Yes) return;

            downloading = true;
            SetUpdateStatus("Downloading update…", "Downloading and checking the SHA-256 of the " + UpdateChannel.DisplayName + " installer.");
            var installer = await ReleaseUpdater.DownloadVerifiedInstallerAsync(update);
            if (_running)
            {
                SetUpdateStatus("Close active operation", "Finish or cancel the current operation before updating.", warning: true);
                return;
            }
            ReleaseUpdater.LaunchInstaller(installer);
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            var (status, explanation) = ExplainUpdateError(ex, downloading);
            SetUpdateStatus(status, explanation, warning: true);
            if (showNoUpdate)
                System.Windows.MessageBox.Show(explanation +
                    "\n\nInstalled version: " + UpdateChannel.ReleaseTag +
                    "\nChannel: " + UpdateChannel.DisplayName +
                    "\n\nManual downloads: " + GithubReleases,
                    "Could not check for updates", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _checkingUpdates = false;
            CheckUpdatesMenuItem.IsEnabled = !_running;
        }
    }

    private bool IsExplode => OperationBox.SelectedIndex == 0;
    private bool IsImplode => OperationBox.SelectedIndex == 1;
    private bool IsAcdToL5x => OperationBox.SelectedIndex == 2;
    private void ToggleOptionalVerification(object sender, RoutedEventArgs e)
    {
        if (OriginalReferencePanel is null || VerifyAfterBuildCheck is null) return;
        OriginalReferencePanel.Visibility = VerifyAfterBuildCheck.IsChecked == true
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BrowseVerificationReference(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Logix XML (*.L5X)|*.L5X" };
        if (dialog.ShowDialog() == true) VerificationReferencePath.Text = dialog.FileName;
    }

    private bool IsValidate => OperationBox.SelectedIndex == 3;
    private bool IsOrganizer => OperationBox.SelectedIndex == 4;

    private void OrganizerInputChanged(object sender, TextChangedEventArgs e)
    {
        _organizerPreviewReady = false;
        if (OrganizerCopyButton is not null) OrganizerCopyButton.IsEnabled = false;
    }

    private void OrganizerDragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = IsOrganizer && !_running &&
            e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)
            ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void OrganizerDrop(object sender, System.Windows.DragEventArgs e)
    {
        if (!IsOrganizer || _running ||
            !e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;
        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] paths &&
            paths.Length == 1 && (Directory.Exists(paths[0]) || File.Exists(paths[0])))
        {
            InputPath.Text = paths[0];
            e.Handled = true;
        }
    }

    private void BrowseSourceFolder(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog();
        if (Directory.Exists(InputPath.Text)) dialog.SelectedPath = InputPath.Text;
        if (dialog.ShowDialog() == Forms.DialogResult.OK) InputPath.Text = dialog.SelectedPath;
    }

    private void CopyOrganizer(object sender, RoutedEventArgs e)
    {
        if (!IsOrganizer || !_organizerPreviewReady || _running) return;
        var confirm = System.Windows.MessageBox.Show(
            "Create organized COPIES beneath the selected destination and site?\\n\\n" +
            "Your original source files will remain unchanged. " +
            "If an existing destination contains different content, copying stops instead of overwriting it.\\n\\n" +
            "Review the generated preview report first.",
            "Copy proposed PLC backup structure", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes) return;
        _organizerCopyRequested = true;
        RunOperation(sender, e);
    }


    private static string SdkSetupScript =>
        Path.Combine(AppContext.BaseDirectory, "sdk-setup", "Install-LocalSdkWorker.ps1");

    private void ConfigureSdk(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(SdkSetupScript))
        {
            System.Windows.MessageBox.Show("SDK setup files are missing. Install the latest Logix Toolbox release.",
                "SDK setup missing", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        var confirm = System.Windows.MessageBox.Show(
            "This will open a PowerShell window to build the optional SDK worker locally. " +
            "The licensed Rockwell Logix Designer SDK and .NET 10 SDK must already be installed. " +
            "No Rockwell SDK files are downloaded or distributed by Logix Toolbox. Continue?",
            "Configure Rockwell SDK", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            var start = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(SdkSetupScript)!
            };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NoExit");
            start.ArgumentList.Add("-ExecutionPolicy");
            start.ArgumentList.Add("RemoteSigned");
            start.ArgumentList.Add("-File");
            start.ArgumentList.Add(SdkSetupScript);
            start.ArgumentList.Add("-Channel");
            start.ArgumentList.Add(UpdateChannel.Name);
            Process.Start(start);
            SdkStatusText.Text = "SDK setup window launched. When setup completes, restart Logix Toolbox.";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Cannot launch SDK setup: " + ex.Message,
                "SDK setup error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string SdkWorkerPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            UpdateChannel.SdkWorkerSubfolder, "SdkWorker", "LogixToolbox.SdkWorker.exe");

    private void UpdateSdkStatus()
    {
        if (!File.Exists(SdkWorkerPath))
        {
            SdkStatusText.Text = "SDK worker not configured. Click Configure Rockwell SDK integration.";
            return;
        }
        try
        {
            var version = FileVersionInfo.GetVersionInfo(SdkWorkerPath);
            SdkStatusText.Text = version.FileMajorPart < 0 || version.FileMinorPart < 0 ||
                new Version(Math.Max(0, version.FileMajorPart), Math.Max(0, version.FileMinorPart),
                    Math.Max(0, version.FileBuildPart)) < new Version(0, 3, 2)
                ? "Older SDK worker detected. Click Configure Rockwell SDK integration to rebuild the diagnostic worker after updating the app."
                : "SDK worker detected. Rockwell SDK licensing and Studio 5000 compatibility must still be validated with an ACD conversion.";
        }
        catch (Exception)
        {
            SdkStatusText.Text = "SDK worker detected, version unknown. Click Configure Rockwell SDK integration to rebuild it.";
        }
    }

    private void OperationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InputLabel is null || OutputLabel is null || OperationHint is null
            || CompatibilityCheck is null || SdkStatusText is null || SdkSetupPanel is null) return;
        InputLabel.Text = IsOrganizer ? "Backup folder, ZIP archive, or PLC file" :
            IsExplode || IsValidate ? "Original L5X file" :
            IsImplode ? "Source exploded folder" : "Source ACD project";
        OutputLabel.Text = IsOrganizer ? "Destination parent folder (existing)" :
            IsValidate ? "Exploded project folder to validate" :
            IsExplode ? "New destination folder" :
            IsAcdToL5x ? "Output folder (L5X named after source ACD)" : "New destination L5X file";
        OperationHint.Text = IsOrganizer
            ? "Index .ACD/.L5X/.L5K backups by site and estimated PLC/date. Preview first, then optionally copy into organized folders."
            : IsValidate
            ? "Rebuild L5X in a temporary folder and compare all exported XML structure and content against the original. ACD/Studio 5000 verification remains separate."
            : IsExplode
                ? "Break an L5X export into Git-friendly files. Compatibility bypass requires explicit confirmation."
                : IsImplode
                    ? "Reassemble a previously extracted folder into an L5X file."
                    : "Export ACD via the locally installed Rockwell SDK. Older v20-v30 projects may need an explicit upgrade of a COPY to v31+.";
        CompatibilityCheck.Visibility = IsExplode ? Visibility.Visible : Visibility.Collapsed;
        BackupOrganizerPanel.Visibility = IsOrganizer ? Visibility.Visible : Visibility.Collapsed;
        BrowseSourceFolderButton.Visibility = IsOrganizer ? Visibility.Visible : Visibility.Collapsed;
        OrganizerCopyButton.Visibility = IsOrganizer ? Visibility.Visible : Visibility.Collapsed;
        OrganizerCopyButton.IsEnabled = false;
        _organizerPreviewReady = false;
        _organizerCopyRequested = false;
        RunButton.Content = IsOrganizer ? "Preview organization" : "Run operation";
        CompatibilityCheck.IsChecked = false;
        SdkSetupPanel.Visibility = IsAcdToL5x ? Visibility.Visible : Visibility.Collapsed;
        ValidationReportPanel.Visibility = IsValidate ? Visibility.Visible : Visibility.Collapsed;
        OptionalVerifyPanel.Visibility = IsImplode ? Visibility.Visible : Visibility.Collapsed;
        VerifyAfterBuildCheck.IsChecked = false;
        OriginalReferencePanel.Visibility = Visibility.Collapsed;
        VerificationReferencePath.Text = "";
        UpdateSdkStatus();
        InputPath.Text = "";
        OutputPath.Text = "";
        ReportPath.Text = "";
    }

    private void BrowseInput(object sender, RoutedEventArgs e)
    {
        if (IsOrganizer)
        {
            var chooser = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "PLC backups or ZIP (*.ACD;*.L5X;*.L5K;*.zip)|*.ACD;*.L5X;*.L5K;*.zip|All files (*.*)|*.*"
            };
            if (chooser.ShowDialog() == true) InputPath.Text = chooser.FileName;
            return;
        }
        if (IsImplode)
        {
            using var folderDialog = new Forms.FolderBrowserDialog();
            if (folderDialog.ShowDialog() == Forms.DialogResult.OK)
            {
                InputPath.Text = folderDialog.SelectedPath;
                OutputPath.Text = folderDialog.SelectedPath.TrimEnd(Path.DirectorySeparatorChar) + "_rebuilt.L5X";
            }
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = IsAcdToL5x ? "Logix project (*.ACD)|*.ACD" : "Logix XML (*.L5X)|*.L5X"
        };
        if (dialog.ShowDialog() == true)
        {
            InputPath.Text = dialog.FileName;
            OutputPath.Text = IsExplode
                ? Path.Combine(Path.GetDirectoryName(dialog.FileName)!,
                    Path.GetFileNameWithoutExtension(dialog.FileName) + "_exploded")
                : IsValidate ? "" : Path.GetDirectoryName(dialog.FileName)!;
            if (IsValidate) ReportPath.Text = SuggestedReportPath(dialog.FileName);
        }
    }

    private void BrowseOutput(object sender, RoutedEventArgs e)
    {
        if (IsExplode || IsAcdToL5x || IsValidate || IsOrganizer)
        {
            using var dialog = new Forms.FolderBrowserDialog();
            if (Directory.Exists(OutputPath.Text)) dialog.SelectedPath = OutputPath.Text;
            if (dialog.ShowDialog() == Forms.DialogResult.OK)
                OutputPath.Text = IsExplode
                    ? Path.Combine(dialog.SelectedPath,
                        Path.GetFileNameWithoutExtension(InputPath.Text.Trim()) + "_exploded")
                    : dialog.SelectedPath;
        }
        else
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Logix XML (*.L5X)|*.L5X",
                DefaultExt = ".L5X",
                AddExtension = true,
                OverwritePrompt = true
            };
            if (dialog.ShowDialog() == true)
                OutputPath.Text = dialog.FileName;
        }
    }

    private static string EnginePath =>
        Path.Combine(AppContext.BaseDirectory, "engine", "LogixToolbox.Engine.exe");

    private void Log(string line)
    {
        Dispatcher.BeginInvoke(() =>
        {
            LogBox.AppendText(line + Environment.NewLine);
            LogBox.ScrollToEnd();
        });
    }

    private void SetRunning(bool running)
    {
        _running = running;
        RunButton.IsEnabled = !running;
        CheckUpdatesMenuItem.IsEnabled = !running && !_checkingUpdates;
        CancelButton.IsEnabled = running;
        OperationBox.IsEnabled = !running;
        CompatibilityCheck.IsEnabled = !running;
        VerifyAfterBuildCheck.IsEnabled = !running;
        VerificationReferencePath.IsEnabled = !running;
        OpenReportButton.IsEnabled = !running && _lastValidationReport is not null && File.Exists(_lastValidationReport);
        OrganizerCopyButton.IsEnabled = !running && IsOrganizer && _organizerPreviewReady;
        if (running) StatusText.Text = "Working…";
    }

    private async void RunOperation(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        string input;
        string output;
        try
        {
            input = Path.GetFullPath(InputPath.Text.Trim().Trim('"'));
            output = Path.GetFullPath(OutputPath.Text.Trim().Trim('"'));
            if (IsOrganizer)
            {
                if (!File.Exists(input) && !Directory.Exists(input))
                    throw new InvalidOperationException("Choose a backup directory, ZIP archive or PLC project file.");
                if (!Directory.Exists(output))
                    throw new InvalidOperationException("Choose an existing destination parent folder.");
                if (string.IsNullOrWhiteSpace(SiteNameBox.Text))
                    throw new InvalidOperationException("Enter a site name such as Garden City or Cass City.");
                if (!Directory.Exists(input) &&
                    !new[] { ".zip", ".acd", ".l5x", ".l5k" }
                        .Contains(Path.GetExtension(input), StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Choose a folder, ZIP archive, ACD, L5X or L5K file.");
            }
            else if (IsExplode)
            {
                if (!File.Exists(input) || !Path.GetExtension(input).Equals(".L5X", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Choose an existing .L5X source file.");
                if (Directory.Exists(output))
                    throw new InvalidOperationException("Destination folder already exists. Choose a new folder.");
                if (File.Exists(output)) throw new InvalidOperationException("A file already exists at the destination.");
            }
            else if (IsImplode)
            {
                if (!Directory.Exists(input))
                    throw new InvalidOperationException("Choose an existing exploded directory.");
                if (!File.Exists(Path.Combine(input, "RSLogix5000Content", "export-options.yaml")))
                    throw new InvalidOperationException("The source folder does not contain RSLogix5000Content/export-options.yaml.");
                if (!Path.GetExtension(output).Equals(".L5X", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Destination file must have an .L5X extension.");
                if (File.Exists(output) || Directory.Exists(output))
                    throw new InvalidOperationException("The destination already exists. Choose a new output filename.");
            }
            else if (IsValidate)
            {
                if (!File.Exists(input) || !Path.GetExtension(input).Equals(".L5X", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Choose the original exported .L5X file.");
                if (!Directory.Exists(output) ||
                    !File.Exists(Path.Combine(output, "RSLogix5000Content", "export-options.yaml")))
                    throw new InvalidOperationException("Choose the exploded project folder, including RSLogix5000Content/export-options.yaml.");
                var report = Path.GetFullPath(ReportPath.Text.Trim().Trim('"'));
                if (!report.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The validation report must be a .txt file.");
                if (File.Exists(report) || Directory.Exists(report))
                    throw new InvalidOperationException("The report already exists. Choose a new filename.");
                if (!Directory.Exists(Path.GetDirectoryName(report)))
                    throw new InvalidOperationException("Choose an existing report output folder.");
            }
            else if (IsAcdToL5x)
            {
                if (!File.Exists(input) || !Path.GetExtension(input).Equals(".ACD", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Choose an existing .ACD source project.");
                if (!Directory.Exists(output))
                    throw new InvalidOperationException("Choose an existing output folder.");
                output = Path.Combine(output, Path.GetFileNameWithoutExtension(input) + ".L5X");
                if (File.Exists(output) || Directory.Exists(output))
                    throw new InvalidOperationException("That folder already contains an L5X with the source project's name. Choose a different folder.");
            }
            if (IsImplode && VerifyAfterBuildCheck.IsChecked == true)
            {
                var reference = VerificationReferencePath.Text.Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(reference) ||
                    !File.Exists(reference) ||
                    !Path.GetExtension(reference).Equals(".L5X", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("To verify the rebuild, select the original exported L5X reference.");
            }
            if (string.Equals(input.TrimEnd('\\'), output.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Source and destination must be different.");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Check input", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (IsExplode && CompatibilityCheck.IsChecked == true)
        {
            var reply = System.Windows.MessageBox.Show(
                "Compatibility mode ignores missing dependency information for encoded/source-protected AOIs. " +
                "This can change AOI ordering in a rebuilt L5X and lead to import errors. " +
                "Do NOT use rebuilt output without Studio 5000 validation. Continue with extraction?",
                "Unsafe compatibility mode — explicit approval required",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (reply != MessageBoxResult.Yes) return;
        }

        string executable = IsAcdToL5x ? SdkWorkerPath : EnginePath;
        if (!File.Exists(executable))
        {
            System.Windows.MessageBox.Show(IsAcdToL5x
                ? "The optional SDK converter is not configured. Select the ACD → L5X operation and click Configure Rockwell SDK integration. A licensed Rockwell SDK and .NET 10 SDK are required."
                : "The L5X engine was not found. Reinstall Logix Toolbox.",
                "Required converter not found", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = IsAcdToL5x ? Path.GetDirectoryName(SdkWorkerPath)! : AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        bool organizerCopy = IsOrganizer && _organizerCopyRequested;
        _organizerCopyRequested = false;
        start.ArgumentList.Add(IsOrganizer ? (organizerCopy ? "organize-copy" : "organize-preview") :
            IsAcdToL5x ? "acd2l5x" : IsValidate ? "validate" : IsExplode ? "explode" : "implode");
        start.ArgumentList.Add(input);
        start.ArgumentList.Add(output);
        if (IsValidate) start.ArgumentList.Add(Path.GetFullPath(ReportPath.Text.Trim().Trim('"')));
        if (IsOrganizer) start.ArgumentList.Add(SiteNameBox.Text.Trim());
        if (IsExplode && CompatibilityCheck.IsChecked == true)
            start.ArgumentList.Add("--allow-missing-dependencies");

        bool verifyAfterBuild = IsImplode && VerifyAfterBuildCheck.IsChecked == true;
        string? verificationReference = verifyAfterBuild
            ? Path.GetFullPath(VerificationReferencePath.Text.Trim().Trim('"')) : null;
        _lastValidationReport = null;
        OpenReportButton.IsEnabled = false;

        LogBox.Clear();
        if (IsOrganizer)
        {
            Log(organizerCopy ? "Copying the reviewed organization proposal..." :
                "Generating proposed folder structure; no PLC files will be copied...");
            _lastValidationReport = null;
        }
        if (IsImplode)
            Log(verifyAfterBuild ? "Verification enabled: benchmark both rebuild and comparison." :
                "Verification disabled: benchmarking rebuild only.");
        if (IsValidate)
        {
            _lastValidationReport = Path.GetFullPath(ReportPath.Text.Trim().Trim('"'));
            OpenReportButton.IsEnabled = false;
            Log("Validation report: " + _lastValidationReport);
        }
        if (IsAcdToL5x) Log("Export file: " + output);
        Log("Starting " + (IsOrganizer ? "PLC backup organization" : IsValidate ? "L5X round-trip validation" : IsExplode ? "extract" : IsImplode ? "build" : "ACD to L5X SDK conversion") + "...");
        SetRunning(true);
        bool dependencyError = false;
        bool conversionSucceeded = false;
        try
        {
            string? organizationReport = null;
            var rebuildTimer = Stopwatch.StartNew();
            using var process = new Process { StartInfo = start };
            _process = process;
            if (!process.Start()) throw new InvalidOperationException("Failed to start the conversion worker.");
            var stdout = Task.Run(async () =>
            {
                while (await process.StandardOutput.ReadLineAsync() is { } line)
                {
                    if (IsOrganizer && line.StartsWith("Organization report: ", StringComparison.Ordinal))
                        organizationReport = line["Organization report: ".Length..];
                    Log(line);
                }
            });
            var stderr = Task.Run(async () =>
            {
                while (await process.StandardError.ReadLineAsync() is { } line)
                {
                    if (line.Contains("without the 'Dependencies' export option", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("missing dependency information", StringComparison.OrdinalIgnoreCase))
                        dependencyError = true;
                    Log("ERROR: " + line);
                }
            });
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync());
            rebuildTimer.Stop();
            var result = process.ExitCode;
            if (IsImplode)
                Log("Rebuild elapsed: " + rebuildTimer.Elapsed.TotalSeconds.ToString("F3") + " seconds.");
            if (verifyAfterBuild && result == 0)
            {
                string report = Path.Combine(Path.GetDirectoryName(output)!,
                    Path.GetFileNameWithoutExtension(output) + "_verification_" +
                    DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".txt");
                var check = new ProcessStartInfo(EnginePath)
                {
                    WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                check.ArgumentList.Add("validate-built");
                check.ArgumentList.Add(verificationReference!);
                check.ArgumentList.Add(input);
                check.ArgumentList.Add(output);
                check.ArgumentList.Add(report);
                Log("Verification started: comparing existing rebuilt L5X against the original.");
                var verificationTimer = Stopwatch.StartNew();
                using var verifier = new Process { StartInfo = check };
                _process = verifier;
                if (!verifier.Start())
                    throw new InvalidOperationException("Could not launch L5X verifier.");
                var verifyOut = Task.Run(async () =>
                {
                    while (await verifier.StandardOutput.ReadLineAsync() is { } line) Log(line);
                });
                var verifyErr = Task.Run(async () =>
                {
                    while (await verifier.StandardError.ReadLineAsync() is { } line) Log("ERROR: " + line);
                });
                await Task.WhenAll(verifyOut, verifyErr, verifier.WaitForExitAsync());
                verificationTimer.Stop();
                Log("Verification elapsed: " + verificationTimer.Elapsed.TotalSeconds.ToString("F3") + " seconds.");
                Log("Total elapsed (rebuild + verification): " +
                    (rebuildTimer.Elapsed + verificationTimer.Elapsed).TotalSeconds.ToString("F3") + " seconds.");
                _lastValidationReport = File.Exists(report) ? report : null;
                if (_lastValidationReport is not null)
                    Log("Verification report: " + report);
                result = verifier.ExitCode;
                if (result == 0)
                    Log("Rebuild and L5X comparison passed. Studio 5000/ACD verification was NOT run.");
                else if (result == 3)
                    Log("Rebuild completed, but L5X comparison found differences. Review the report.");
                else
                    Log("Rebuild completed, but verification could not finish.");
            }
            if (IsOrganizer && result == 0)
            {
                _lastValidationReport = organizationReport;
                _organizerPreviewReady = true;
                Log(organizerCopy ? "Organized backups copied. Originals remain untouched." :
                    "Preview generated. Review the report, then choose Copy proposed folders.");
            }
            conversionSucceeded = result == 0;
            Log(result == 0
                ? (IsValidate ? "L5X XML round-trip MATCH. Studio 5000 and ACD checks not run." :
                    verifyAfterBuild ? "Build + verification completed." : "Completed successfully.")
                : result == 3 && (IsValidate || verifyAfterBuild) ? "Verification found L5X differences — review the report." : $"Operation failed (exit code {result}).");
            StatusText.Text = result == 0 ? (IsOrganizer ? (organizerCopy ? "Backup copies created" : "Preview ready") :
                IsValidate || verifyAfterBuild ? "L5X match — review report" : "Completed") :
                result == 3 && (IsValidate || verifyAfterBuild) ? "Differences found" : "Failed";
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            StatusText.Text = "Failed";
        }
        finally
        {
            _process = null;
            SetRunning(false);
        }

        // Offer an opt-in retry only for the specific missing dependency error.
        // No silent bypass and no retry if a partial destination exists.
        if (!conversionSucceeded && dependencyError && IsExplode &&
            CompatibilityCheck.IsChecked != true && !Directory.Exists(output) && !File.Exists(output))
        {
            var retry = System.Windows.MessageBox.Show(
                "This export is missing protected-AOI dependency information. You can retry extraction " +
                "with legacy compatibility mode, but AOI order might be wrong if rebuilt. " +
                "You must verify reconstructed L5X in Studio 5000. Retry using compatibility mode?",
                "Legacy L5X compatibility available",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (retry == MessageBoxResult.Yes)
            {
                CompatibilityCheck.IsChecked = true;
                RunOperation(sender, e);
            }
        }
    }

    private void CancelRun(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_process is { HasExited: false } process)
            {
                process.Kill(entireProcessTree: true);
                Log("Cancellation requested.");
            }
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception ex) { Log("Unable to cancel: " + ex.Message); }
    }
}
