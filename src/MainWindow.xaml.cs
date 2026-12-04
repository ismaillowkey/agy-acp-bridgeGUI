using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace AgyAcpBridge
{
    /// <summary>
    /// Main application window that prepares portable tools, clones/updates rassyy/agy-acp-bridge,
    /// verifies Antigravity CLI prerequisites, and runs the bridge silently without visible CMD windows.
    /// </summary>
    public partial class MainWindow : Window
    {
        private static readonly string AppVersion = ReadAssemblyVersion();
        private const string RepoUrl = "https://github.com/rassyy/agy-acp-bridge";
        private const string GuiRepoUrl = "https://github.com/ismaillowkey/agy-acp-bridgeGUI";
        private const string GuiReleasesPageUrl = "https://github.com/ismaillowkey/agy-acp-bridgeGUI/releases";
        private const string GuiLatestReleaseApi = "https://api.github.com/repos/ismaillowkey/agy-acp-bridgeGUI/releases/latest";
        private const string LatestPythonVersion = "3.11.9";
        private const string PythonEmbedUrl = "https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip";
        private const string GitLatestReleaseApi = "https://api.github.com/repos/git-for-windows/git/releases/latest";
        private const int BridgePort = 20130;
        private const string AdminToken = "admin123";
        private const string DefaultModel = "gemini-4-hydrogen-medium";

        private enum AlertActionKind
        {
            None,
            InstallAgy,
            LoginAgy,
            DownloadPortableTools
        }

        private readonly string _appDir;
        private readonly string _bridgeDir;
        private readonly string _gitExe;
        private readonly string _pythonExe;
        private Process _bridgeProcess;
        private CancellationTokenSource _runCts;
        private bool _isStartingOrRunning;
        private AlertActionKind _pendingAlertAction = AlertActionKind.None;
        private string _detectedAgyPath = string.Empty;
        private Forms.NotifyIcon _trayIcon;
        private bool _isExplicitExit;
        private DispatcherTimer _guiUpdateTimer;
        private string _latestGuiReleaseUrl = GuiReleasesPageUrl;
        private string _lastNotifiedGuiVersion = string.Empty;

        public MainWindow()
        {
            InitializeComponent();
            Title = "Antigravity ACP Bridge v" + AppVersion;
            HeaderTitleText.Text = "Antigravity ACP Bridge v" + AppVersion;
            BottomStatusText.Text = "Antigravity ACP Bridge v" + AppVersion;
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _bridgeDir = Path.Combine(_appDir, "app");
            _gitExe = Path.Combine(_appDir, "portable", "git", "cmd", "git.exe");
            _pythonExe = Path.Combine(_appDir, "portable", "python", "python.exe");
            InitializeTrayIcon();
            InitializeGuiUpdateTimer();
        }

        private void InitializeGuiUpdateTimer()
        {
            _guiUpdateTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(30)
            };
            _guiUpdateTimer.Tick += async (s, args) =>
            {
                await CheckGuiUpdateAsync(isBackgroundCheck: true);
            };
        }

        private static string ReadAssemblyVersion()
        {
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrEmpty(info.ProductVersion))
                    {
                        int plusIdx = info.ProductVersion.IndexOf('+');
                        if (plusIdx > 0)
                        {
                            return info.ProductVersion.Substring(0, plusIdx);
                        }
                        return info.ProductVersion;
                    }
                }

                Version ver = Assembly.GetExecutingAssembly().GetName().Version;
                if (ver != null)
                {
                    return ver.Major + "." + ver.Minor + "." + ver.Build;
                }
            }
            catch
            {
                // Fallback below
            }

            return "0.0.0";
        }

        private void InitializeTrayIcon()
        {
            Drawing.Icon appIcon = null;
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    appIcon = Drawing.Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch
            {
                appIcon = null;
            }

            if (appIcon == null)
            {
                appIcon = Drawing.SystemIcons.Application;
            }

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            Forms.ToolStripMenuItem openItem = new Forms.ToolStripMenuItem("Open");
            openItem.Click += (s, args) => RestoreFromTray();

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("Exit");
            exitItem.Click += (s, args) => ExitApplication();

            menu.Items.Add(openItem);
            menu.Items.Add(exitItem);

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = appIcon,
                Text = "Antigravity ACP Bridge",
                Visible = true,
                ContextMenuStrip = menu
            };

            _trayIcon.DoubleClick += (s, args) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Show();
                if (WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
                Activate();
            }));
        }

        private void MinimizeToTray()
        {
            Hide();
            if (_trayIcon != null)
            {
                _trayIcon.ShowBalloonTip(
                    2000,
                    "Antigravity ACP Bridge",
                    "Bridge is still running in the system tray. Right-click the tray icon to Open or Exit.",
                    Forms.ToolTipIcon.Info);
            }
        }

        private void ExitApplication()
        {
            _isExplicitExit = true;
            if (_guiUpdateTimer != null)
            {
                _guiUpdateTimer.Stop();
            }
            StopBridgeProcess();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            Application.Current.Shutdown();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_guiUpdateTimer != null && !_guiUpdateTimer.IsEnabled)
            {
                _guiUpdateTimer.Start();
            }
            _ = CheckGuiUpdateAsync(isBackgroundCheck: true);
            await RefreshEnvironmentStatusAsync();
            await StartBridgeAsync();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_isExplicitExit)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }

            StopBridgeProcess();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }

        private void MinimizeToTrayMenu_Click(object sender, RoutedEventArgs e)
        {
            MinimizeToTray();
        }

        private void ExitMenu_Click(object sender, RoutedEventArgs e)
        {
            ExitApplication();
        }

        private void OpenRepoPageMenu_Click(object sender, RoutedEventArgs e)
        {
            OpenExternalUrl(RepoUrl);
        }

        private void OpenGuiRepoPageMenu_Click(object sender, RoutedEventArgs e)
        {
            OpenExternalUrl(GuiRepoUrl);
        }

        private void AboutMenu_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "Antigravity ACP Bridge\nVersion " + AppVersion + "\n\nOpenAI-compatible local gateway backed by official Google Antigravity CLI (agy acp).\nRepository: " + RepoUrl,
                "About Antigravity ACP Bridge",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async void CheckForUpdateMenu_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(_gitExe) || !Directory.Exists(Path.Combine(_bridgeDir, ".git")))
            {
                MessageBox.Show(
                    "Portable Git or local repository is not initialized yet. Download Portable Git and click Start first.",
                    "Check for Update",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            SetStatus("Status: Checking for repository updates...", Brushes.DarkGoldenrod);
            (bool ok, string localHash, string remoteHash) = await Task.Run(() => CheckRepoHashes(_gitExe));

            if (!ok)
            {
                SetStatus("Status: Update check failed", Brushes.Crimson);
                MessageBox.Show(
                    "Could not check remote repository for updates. Please verify your internet connection.",
                    "Check for Update",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase))
            {
                if (_isStartingOrRunning)
                {
                    SetStatus("Status: Running (Port " + BridgePort + ")", Brushes.ForestGreen);
                }
                else
                {
                    SetStatus("Status: Ready", Brushes.ForestGreen);
                }

                MessageBox.Show(
                    "AGY ACP Bridge repository is already up to date (" + localHash + ").",
                    "Update Repo AGY ACP Bridge",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            MessageBoxResult answer = MessageBox.Show(
                "A repository update is available.\n\nLocal: " + localHash + "\nRemote: " + remoteHash + "\n\nDo you want to update now?",
                "Update Repo AGY ACP Bridge",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (answer == MessageBoxResult.Yes)
            {
                await RunRepoUpdateAsync();
            }
        }

        private async void CheckForGuiUpdateMenu_Click(object sender, RoutedEventArgs e)
        {
            await CheckGuiUpdateAsync(isBackgroundCheck: false);
        }

        private void UpdateStatusLink_Click(object sender, RoutedEventArgs e)
        {
            OpenExternalUrl(_latestGuiReleaseUrl);
        }

        private void UpdateStatusLink_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            OpenExternalUrl(_latestGuiReleaseUrl);
        }

        private async Task CheckGuiUpdateAsync(bool isBackgroundCheck)
        {
            if (!isBackgroundCheck)
            {
                SetStatus("Status: Checking for App GUI updates...", Brushes.DarkGoldenrod);
            }

            (bool ok, string latestTag, string releaseUrl, string errorDetail) = await Task.Run(() => FetchLatestGuiRelease());

            if (!isBackgroundCheck)
            {
                if (_isStartingOrRunning)
                {
                    SetStatus("Status: Running (Port " + BridgePort + ")", Brushes.ForestGreen);
                }
                else
                {
                    SetStatus("Status: Ready", Brushes.ForestGreen);
                }
            }

            if (!ok)
            {
                Dispatcher.Invoke(() =>
                {
                    UpdateStatusLink.Visibility = Visibility.Collapsed;
                    NoUpdateText.Visibility = Visibility.Collapsed;
                });

                if (isBackgroundCheck)
                {
                    return;
                }

                MessageBoxResult openAnyway = MessageBox.Show(
                    "Could not read latest release information (" + errorDetail + ").\n\nDo you want to open the GitHub Releases page in your browser?\n" + GuiReleasesPageUrl,
                    "Check for Update App GUI",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (openAnyway == MessageBoxResult.Yes)
                {
                    OpenExternalUrl(GuiReleasesPageUrl);
                }
                return;
            }

            if (IsNewerVersion(AppVersion, latestTag))
            {
                string targetUrl = GuiReleasesPageUrl;
                if (!string.IsNullOrEmpty(releaseUrl))
                {
                    targetUrl = releaseUrl;
                }
                _latestGuiReleaseUrl = targetUrl;

                Dispatcher.Invoke(() =>
                {
                    NoUpdateText.Visibility = Visibility.Collapsed;
                    UpdateStatusLink.Visibility = Visibility.Visible;
                });

                bool shouldShowPopup = !isBackgroundCheck || !string.Equals(_lastNotifiedGuiVersion, latestTag, StringComparison.OrdinalIgnoreCase);
                if (shouldShowPopup)
                {
                    _lastNotifiedGuiVersion = latestTag;
                    MessageBoxResult answer = MessageBox.Show(
                        "A new version of Antigravity ACP Bridge GUI is available.\n\nCurrent Version: v" + AppVersion + "\nLatest Version: " + latestTag + "\n\nOpen the GitHub Releases page to download?",
                        "App GUI Update Available",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (answer == MessageBoxResult.Yes)
                    {
                        OpenExternalUrl(targetUrl);
                    }
                }
                return;
            }

            Dispatcher.Invoke(() =>
            {
                UpdateStatusLink.Visibility = Visibility.Collapsed;
                NoUpdateText.Text = "No update available";
                NoUpdateText.Visibility = Visibility.Visible;
            });

            if (isBackgroundCheck)
            {
                return;
            }

            MessageBox.Show(
                "You are already using the latest App GUI version (v" + AppVersion + ").",
                "Check for Update App GUI",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private static (bool ok, string tag, string url, string error) FetchLatestGuiRelease()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "AgyAcpBridge/" + AppVersion);
                    string json = wc.DownloadString(GuiLatestReleaseApi);

                    Match tagMatch = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    Match urlMatch = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+/releases/tag/[^\"]+)\"");

                    string tag = string.Empty;
                    if (tagMatch.Success)
                    {
                        tag = tagMatch.Groups[1].Value.Trim();
                    }

                    string url = GuiReleasesPageUrl;
                    if (urlMatch.Success)
                    {
                        url = urlMatch.Groups[1].Value.Trim();
                    }
                    if (string.IsNullOrEmpty(tag))
                    {
                        return (false, string.Empty, GuiReleasesPageUrl, "No release tag found");
                    }
                    return (true, tag, url, string.Empty);
                }
            }
            catch (Exception ex)
            {
                return (false, string.Empty, GuiReleasesPageUrl, ex.Message);
            }
        }

        private static bool IsNewerVersion(string currentVersionText, string latestTagText)
        {
            Match curMatch = Regex.Match(currentVersionText ?? string.Empty, @"(\d+\.\d+\.\d+)");
            Match latMatch = Regex.Match(latestTagText ?? string.Empty, @"(\d+\.\d+\.\d+)");
            if (!curMatch.Success || !latMatch.Success)
            {
                return false;
            }

            Version curVer;
            Version latVer;
            if (Version.TryParse(curMatch.Groups[1].Value, out curVer) && Version.TryParse(latMatch.Groups[1].Value, out latVer))
            {
                return latVer > curVer;
            }
            return false;
        }

        private void OpenExternalUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                AppendLog("[WARN] Failed to open URL: " + ex.Message);
            }
        }

        private async void RefreshStatusButton_Click(object sender, RoutedEventArgs e)
        {
            await RefreshEnvironmentStatusAsync();
        }

        private async void GitActionButton_Click(object sender, RoutedEventArgs e)
        {
            await DownloadOrUpdatePortableGitAsync();
        }

        private async void PythonActionButton_Click(object sender, RoutedEventArgs e)
        {
            await DownloadOrUpdatePortablePythonAsync();
        }

        private void AgyActionButton_Click(object sender, RoutedEventArgs e)
        {
            LaunchAgyInstallerTerminal();
        }

        private void LoginActionButton_Click(object sender, RoutedEventArgs e)
        {
            LaunchAgySignInTerminal();
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            await StartBridgeAsync();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopBridgeProcess();
            SetStatus("Status: Stopped", Brushes.DarkOrange);
            AppendLog("[INFO] Server stopped.");
        }

        private void OpenAdminButton_Click(object sender, RoutedEventArgs e)
        {
            OpenAdminInBrowser();
        }

        private void CopyBaseUrl_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(BaseUrlBox.Text);
        }

        private void CopyAdminUrl_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(AdminUrlBox.Text);
        }

        private void CopyModelId_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null && btn.Tag is string modelId && !string.IsNullOrEmpty(modelId))
            {
                Clipboard.SetText(modelId);
                AppendLog("[INFO] Model copied to clipboard: " + modelId);
            }
        }

        private async void AlertActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (_pendingAlertAction == AlertActionKind.InstallAgy)
            {
                LaunchAgyInstallerTerminal();
                return;
            }

            if (_pendingAlertAction == AlertActionKind.LoginAgy)
            {
                LaunchAgySignInTerminal();
                return;
            }

            if (_pendingAlertAction == AlertActionKind.DownloadPortableTools)
            {
                if (!File.Exists(_gitExe))
                {
                    await DownloadOrUpdatePortableGitAsync();
                }
                if (!File.Exists(_pythonExe))
                {
                    await DownloadOrUpdatePortablePythonAsync();
                }
                await RefreshEnvironmentStatusAsync();
            }
        }

        private void LaunchAgyInstallerTerminal()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoExit -ExecutionPolicy Bypass -Command \"irm https://antigravity.google/cli/install.ps1 | iex; Write-Host ''; Write-Host 'Once installation completes, run agy to sign in and then click Refresh Status / Start in the app.' -ForegroundColor Green\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowAlert(
                    "Failed to Launch Antigravity CLI Installer",
                    "Could not open PowerShell automatically: " + ex.Message + " Please run manually in PowerShell: irm https://antigravity.google/cli/install.ps1 | iex",
                    AlertActionKind.None,
                    string.Empty);
            }
        }

        private void LaunchAgySignInTerminal()
        {
            string agyExe = _detectedAgyPath;
            if (string.IsNullOrEmpty(agyExe))
            {
                agyExe = FindAgyBinary();
            }

            if (string.IsNullOrEmpty(agyExe))
            {
                ShowAlert(
                    "Antigravity CLI Not Installed",
                    "agy.exe was not found. Click Install CLI, complete setup, and then click Refresh Status.",
                    AlertActionKind.InstallAgy,
                    "Install Antigravity CLI");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/k \"\"" + agyExe + "\"\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowAlert(
                    "Failed to Open agy Sign-In",
                    "Could not launch the agy terminal window: " + ex.Message,
                    AlertActionKind.None,
                    string.Empty);
            }
        }

        private async Task RefreshEnvironmentStatusAsync()
        {
            bool gitExists = File.Exists(_gitExe);
            bool pythonExists = File.Exists(_pythonExe);
            string agyExe = FindAgyBinary();
            _detectedAgyPath = agyExe;
            bool agyExists = !string.IsNullOrEmpty(agyExe);
            bool loggedIn = agyExists && IsAgyLoggedIn();

            string gitVer = string.Empty;
            string pyVer = string.Empty;
            string latestGitUrl = string.Empty;
            string latestGitVer = string.Empty;

            if (gitExists)
            {
                gitVer = await Task.Run(() => RunExeVersion(_gitExe, "--version"));
                (latestGitUrl, latestGitVer) = await Task.Run(() => TryFetchLatestMinGitInfo());
            }

            if (pythonExists)
            {
                pyVer = await Task.Run(() => RunExeVersion(_pythonExe, "--version"));
            }

            if (!gitExists)
            {
                SetBadge(GitBadge, GitBadgeText, "Not Installed (internet required to download)", BadgeState.Error);
                Dispatcher.Invoke(() =>
                {
                    GitActionButton.Content = "Download";
                    GitActionButton.IsEnabled = true;
                });
            }
            else
            {
                bool gitHasUpdate = !string.IsNullOrEmpty(latestGitVer) && IsGitUpdateAvailable(gitVer, latestGitVer);
                if (gitHasUpdate)
                {
                    SetBadge(GitBadge, GitBadgeText, "Installed (" + gitVer + ") — Update available: " + latestGitVer, BadgeState.Warning);
                    Dispatcher.Invoke(() =>
                    {
                        GitActionButton.Content = "Update (" + latestGitVer + ")";
                        GitActionButton.IsEnabled = true;
                    });
                }
                else
                {
                    string label = string.IsNullOrEmpty(gitVer) ? "Installed" : "Installed (" + gitVer + ")";
                    SetBadge(GitBadge, GitBadgeText, label, BadgeState.Success);
                    Dispatcher.Invoke(() =>
                    {
                        GitActionButton.Content = "Up to Date";
                        GitActionButton.IsEnabled = false;
                    });
                }
            }

            if (!pythonExists)
            {
                SetBadge(PythonBadge, PythonBadgeText, "Not Installed (internet required to download)", BadgeState.Error);
                Dispatcher.Invoke(() =>
                {
                    PythonActionButton.Content = "Download";
                    PythonActionButton.IsEnabled = true;
                });
            }
            else
            {
                bool pythonHasUpdate = !string.IsNullOrEmpty(pyVer) && !pyVer.Contains(LatestPythonVersion);
                if (pythonHasUpdate)
                {
                    SetBadge(PythonBadge, PythonBadgeText, "Installed (" + pyVer + ") — Update available: " + LatestPythonVersion, BadgeState.Warning);
                    Dispatcher.Invoke(() =>
                    {
                        PythonActionButton.Content = "Update (" + LatestPythonVersion + ")";
                        PythonActionButton.IsEnabled = true;
                    });
                }
                else
                {
                    string label = string.IsNullOrEmpty(pyVer) ? "Installed" : "Installed (" + pyVer + ")";
                    SetBadge(PythonBadge, PythonBadgeText, label, BadgeState.Success);
                    Dispatcher.Invoke(() =>
                    {
                        PythonActionButton.Content = "Up to Date";
                        PythonActionButton.IsEnabled = false;
                    });
                }
            }

            if (agyExists)
            {
                SetBadge(AgyBadge, AgyBadgeText, "Installed (" + agyExe + ")", BadgeState.Success);
                Dispatcher.Invoke(() =>
                {
                    AgyActionButton.Content = "Installed";
                    AgyActionButton.IsEnabled = false;
                });
            }
            else
            {
                SetBadge(AgyBadge, AgyBadgeText, "Not Installed", BadgeState.Error);
                Dispatcher.Invoke(() =>
                {
                    AgyActionButton.Content = "Install CLI";
                    AgyActionButton.IsEnabled = true;
                });
            }

            if (!agyExists)
            {
                SetBadge(LoginBadge, LoginBadgeText, "Unavailable (install agy.exe first)", BadgeState.Warning);
                Dispatcher.Invoke(() =>
                {
                    LoginActionButton.Content = "Sign In";
                    LoginActionButton.IsEnabled = false;
                });
            }
            else if (loggedIn)
            {
                SetBadge(LoginBadge, LoginBadgeText, "Signed In (active local session)", BadgeState.Success);
                Dispatcher.Invoke(() =>
                {
                    LoginActionButton.Content = "Signed In";
                    LoginActionButton.IsEnabled = false;
                });
            }
            else
            {
                SetBadge(LoginBadge, LoginBadgeText, "Not Signed In", BadgeState.Error);
                Dispatcher.Invoke(() =>
                {
                    LoginActionButton.Content = "Sign In";
                    LoginActionButton.IsEnabled = true;
                });
            }

            if (gitExists && Directory.Exists(Path.Combine(_bridgeDir, ".git")))
            {
                (bool repoOk, string localHash, string remoteHash) = await Task.Run(() => CheckRepoHashes(_gitExe));
                if (repoOk && !string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase))
                {
                    Dispatcher.Invoke(() =>
                    {
                        UpdateRepoMenuItem.Header = "_Update Repo AGY ACP Bridge (Update Available)";
                    });
                }
                else
                {
                    Dispatcher.Invoke(() =>
                    {
                        UpdateRepoMenuItem.Header = "_Update Repo AGY ACP Bridge";
                    });
                }
            }
        }

        private static (string url, string version) TryFetchLatestMinGitInfo()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string url = FetchLatestMinGitUrl();
                if (string.IsNullOrEmpty(url))
                {
                    return (string.Empty, string.Empty);
                }

                string fileName = Path.GetFileName(url);
                Match m = Regex.Match(fileName, @"MinGit-(\d+\.\d+\.\d+(?:\.\d+)?)-64-bit\.zip", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    return (url, m.Groups[1].Value);
                }
                return (url, string.Empty);
            }
            catch
            {
                return (string.Empty, string.Empty);
            }
        }

        private static bool IsGitUpdateAvailable(string localVersionText, string remoteVersionText)
        {
            Match localMatch = Regex.Match(localVersionText ?? string.Empty, @"(\d+\.\d+\.\d+)");
            Match remoteMatch = Regex.Match(remoteVersionText ?? string.Empty, @"(\d+\.\d+\.\d+)");
            if (!localMatch.Success || !remoteMatch.Success)
            {
                return false;
            }

            Version localVer;
            Version remoteVer;
            if (Version.TryParse(localMatch.Groups[1].Value, out localVer) && Version.TryParse(remoteMatch.Groups[1].Value, out remoteVer))
            {
                return remoteVer > localVer;
            }
            return false;
        }

        private static string RunExeVersion(string exePath, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        return string.Empty;
                    }
                    string output = proc.StandardOutput.ReadToEnd().Trim();
                    if (string.IsNullOrEmpty(output))
                    {
                        output = proc.StandardError.ReadToEnd().Trim();
                    }
                    proc.WaitForExit(5000);
                    return output;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private async Task DownloadOrUpdatePortableGitAsync()
        {
            bool wasRunning = _isStartingOrRunning;
            if (wasRunning)
            {
                StopBridgeProcess();
                AppendLog("[INFO] Server stopped temporarily to update Portable Git...");
            }

            GitActionButton.IsEnabled = false;
            HideAlert();
            SetStatus("Status: Downloading Portable Git...", Brushes.DarkGoldenrod);
            SetBadge(GitBadge, GitBadgeText, "Downloading latest MinGit...", BadgeState.Pending);

            bool ok = await Task.Run(() => InstallOrUpdatePortableGit());
            GitActionButton.IsEnabled = true;

            await RefreshEnvironmentStatusAsync();
            if (ok)
            {
                SetStatus("Status: Portable Git ready", Brushes.ForestGreen);
                if (wasRunning)
                {
                    await StartBridgeAsync();
                }
            }
            else
            {
                SetStatus("Status: Portable Git download failed", Brushes.Crimson);
                ShowAlert(
                    "Portable Git Download Failed",
                    "Could not download Portable Git from GitHub. Verify you are connected to the internet and try clicking Download / Update again.",
                    AlertActionKind.DownloadPortableTools,
                    "Retry Download");
            }
        }

        private async Task DownloadOrUpdatePortablePythonAsync()
        {
            bool wasRunning = _isStartingOrRunning;
            if (wasRunning)
            {
                StopBridgeProcess();
                AppendLog("[INFO] Server stopped temporarily to update Portable Python...");
            }

            PythonActionButton.IsEnabled = false;
            HideAlert();
            SetStatus("Status: Downloading Portable Python...", Brushes.DarkGoldenrod);
            SetBadge(PythonBadge, PythonBadgeText, "Downloading Python 3.11.9 Embeddable...", BadgeState.Pending);

            bool ok = await Task.Run(() => InstallOrUpdatePortablePython());
            PythonActionButton.IsEnabled = true;

            await RefreshEnvironmentStatusAsync();
            if (ok)
            {
                SetStatus("Status: Portable Python ready", Brushes.ForestGreen);
                if (wasRunning)
                {
                    await StartBridgeAsync();
                }
            }
            else
            {
                SetStatus("Status: Portable Python download failed", Brushes.Crimson);
                ShowAlert(
                    "Portable Python Download Failed",
                    "Could not download Portable Python from python.org. Verify you are connected to the internet and try clicking Download / Update again.",
                    AlertActionKind.DownloadPortableTools,
                    "Retry Download");
            }
        }

        private async Task RunRepoUpdateAsync()
        {
            if (!File.Exists(_gitExe))
            {
                ShowAlert(
                    "Portable Git Not Installed",
                    "Download Portable Git first before updating the repository.",
                    AlertActionKind.DownloadPortableTools,
                    "Download Portable Tools");
                return;
            }

            bool wasRunning = _isStartingOrRunning;
            if (wasRunning)
            {
                StopBridgeProcess();
                AppendLog("[INFO] Server stopped temporarily for repository update...");
            }

            UpdateRepoMenuItem.IsEnabled = false;
            SetStatus("Status: Updating repository from GitHub...", Brushes.DarkGoldenrod);

            bool updated = await Task.Run(() => UpdateOrCloneRepo(_gitExe));
            UpdateRepoMenuItem.IsEnabled = true;

            if (updated)
            {
                HideAlert();
                SetStatus("Status: Repository updated", Brushes.ForestGreen);
                if (wasRunning)
                {
                    await StartBridgeAsync();
                }
            }
            else
            {
                SetStatus("Status: Repository update failed", Brushes.Crimson);
                ShowAlert(
                    "Repository Update Failed",
                    "Could not update the repository from GitHub. Check your internet connection or inspect Bridge Logs for details.",
                    AlertActionKind.None,
                    string.Empty);
            }
        }

        private async Task StartBridgeAsync()
        {
            if (_isStartingOrRunning)
            {
                return;
            }

            _isStartingOrRunning = true;
            _runCts = new CancellationTokenSource();
            UpdateButtons(running: true);
            HideAlert();

            try
            {
                if (!File.Exists(_gitExe) || !File.Exists(_pythonExe))
                {
                    SetStatus("Status: Downloading missing portable runtimes...", Brushes.DarkGoldenrod);
                    if (!File.Exists(_pythonExe))
                    {
                        await Task.Run(() => InstallOrUpdatePortablePython());
                    }
                    if (!File.Exists(_gitExe))
                    {
                        await Task.Run(() => InstallOrUpdatePortableGit());
                    }

                    await RefreshEnvironmentStatusAsync();

                    if (!File.Exists(_gitExe) || !File.Exists(_pythonExe))
                    {
                        SetStatus("Status: Portable runtimes missing (offline?)", Brushes.Crimson);
                        ShowAlert(
                            "Portable Git / Python Not Installed",
                            "Required portable runtimes are missing and could not be downloaded (no internet connection?). Connect to the internet and click Download in the Runtime & Dependencies panel, then click Start.",
                            AlertActionKind.DownloadPortableTools,
                            "Retry Download");
                        UpdateButtons(running: false);
                        _isStartingOrRunning = false;
                        return;
                    }
                }

                string agyExe = FindAgyBinary();
                _detectedAgyPath = agyExe;
                if (string.IsNullOrEmpty(agyExe))
                {
                    await RefreshEnvironmentStatusAsync();
                    SetStatus("Status: Antigravity CLI (agy.exe) not installed", Brushes.Crimson);
                    AppendLog("[ERROR] agy.exe not found in PATH or %LOCALAPPDATA%\\agy\\bin\\agy.exe.");
                    ShowAlert(
                        "Antigravity CLI (agy.exe) Not Installed",
                        "This application requires the official Google Antigravity CLI. Click Install Antigravity CLI to install it via PowerShell, sign in, and then click Start.",
                        AlertActionKind.InstallAgy,
                        "Install Antigravity CLI");
                    UpdateButtons(running: false);
                    _isStartingOrRunning = false;
                    return;
                }

                if (!IsAgyLoggedIn())
                {
                    await RefreshEnvironmentStatusAsync();
                    SetStatus("Status: Antigravity CLI not signed in", Brushes.Crimson);
                    AppendLog("[ERROR] agy.exe login session not found in %USERPROFILE%\\.gemini\\antigravity-cli.");
                    ShowAlert(
                        "Antigravity CLI Not Signed In",
                        "agy.exe is installed, but no active login session was found. Click Login agy to sign in with your Google account, close the sign-in terminal, and click Start.",
                        AlertActionKind.LoginAgy,
                        "Login agy");
                    UpdateButtons(running: false);
                    _isStartingOrRunning = false;
                    return;
                }

                await RefreshEnvironmentStatusAsync();

                AppendLog("[OK] Portable Git   : " + _gitExe);
                AppendLog("[OK] Portable Python: " + _pythonExe);
                AppendLog("[OK] agy.exe        : " + agyExe);

                if (!File.Exists(Path.Combine(_bridgeDir, "bridge.py")))
                {
                    SetStatus("Status: Cloning agy-acp-bridge repository...", Brushes.DarkGoldenrod);
                    bool cloned = await Task.Run(() => UpdateOrCloneRepo(_gitExe));
                    if (!cloned)
                    {
                        SetStatus("Status: git clone failed (offline?)", Brushes.Crimson);
                        ShowAlert(
                            "Failed to Download Bridge Repository",
                            "The local app\\ folder was not found and cloning from GitHub failed. Connect to the internet and click Start to retry.",
                            AlertActionKind.None,
                            string.Empty);
                        UpdateButtons(running: false);
                        _isStartingOrRunning = false;
                        return;
                    }
                }
                else
                {
                    AppendLog("[OK] Using local repository folder: " + _bridgeDir);
                }

                SetStatus("Status: Applying patches & preparing hooks...", Brushes.DarkGoldenrod);
                PatchBridgeFiles(_pythonExe);

                SetStatus("Status: Loading available models...", Brushes.DarkGoldenrod);
                List<ModelItem> models = await Task.Run(() => FetchAgyModels(agyExe));
                ModelsList.ItemsSource = models;

                SetStatus("Status: Starting bridge.py...", Brushes.DarkGoldenrod);
                LaunchBridgeProcess(_pythonExe, agyExe);

                _ = PollHealthAndOpenBrowserAsync(_runCts.Token);
            }
            catch (Exception ex)
            {
                SetStatus("Status: Error", Brushes.Crimson);
                AppendLog("[ERROR] " + ex.Message);
                ShowAlert(
                    "Unexpected Error Starting Bridge",
                    ex.Message,
                    AlertActionKind.None,
                    string.Empty);
                UpdateButtons(running: false);
                _isStartingOrRunning = false;
            }
        }

        private (bool ok, string localHash, string remoteHash) CheckRepoHashes(string gitExe)
        {
            string local = RunGitOutput(gitExe, "-C \"" + _bridgeDir + "\" rev-parse --short HEAD");
            string remoteLine = RunGitOutput(gitExe, "-C \"" + _bridgeDir + "\" ls-remote origin HEAD");
            if (string.IsNullOrEmpty(local) || string.IsNullOrEmpty(remoteLine))
            {
                return (false, string.Empty, string.Empty);
            }

            string[] parts = remoteLine.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return (false, string.Empty, string.Empty);
            }

            string remoteFull = parts[0].Trim();
            string remoteShort;
            if (remoteFull.Length >= local.Length)
            {
                remoteShort = remoteFull.Substring(0, local.Length);
            }
            else
            {
                remoteShort = remoteFull;
            }

            return (true, local.Trim(), remoteShort);
        }

        private static string RunGitOutput(string gitExe, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = gitExe,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (Process proc = new Process { StartInfo = psi })
                {
                    proc.Start();
                    string output = proc.StandardOutput.ReadToEnd().Trim();
                    proc.WaitForExit(10000);
                    if (proc.ExitCode == 0)
                    {
                        return output;
                    }
                }
            }
            catch
            {
                return string.Empty;
            }

            return string.Empty;
        }

        private static bool IsAgyLoggedIn()
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string cliStateDir = Path.Combine(userProfile, ".gemini", "antigravity-cli");
            string jetskiState = Path.Combine(cliStateDir, "jetski_state.pbtxt");
            string legacyToken = Path.Combine(cliStateDir, "antigravity-oauth-token");

            if (File.Exists(jetskiState))
            {
                return true;
            }
            if (File.Exists(legacyToken))
            {
                return true;
            }
            return false;
        }

        private bool InstallOrUpdatePortablePython()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string portableDir = Path.Combine(_appDir, "portable");
            string pyDir = Path.Combine(portableDir, "python");
            string pyZip = Path.Combine(Path.GetTempPath(), "python-3.11.9-embed-amd64.zip");

            AppendLog("[INFO] Downloading Python 3.11.9 Embeddable...");
            try
            {
                DownloadFile(PythonEmbedUrl, pyZip);
                if (Directory.Exists(pyDir))
                {
                    ClearReadOnlyAttributes(pyDir);
                    Directory.Delete(pyDir, true);
                }
                Directory.CreateDirectory(pyDir);
                ZipFile.ExtractToDirectory(pyZip, pyDir);
                File.Delete(pyZip);
                AppendLog("[OK] Portable Python installed.");
                return File.Exists(_pythonExe);
            }
            catch (Exception ex)
            {
                AppendLog("[ERROR] Failed to download/extract Portable Python: " + ex.Message);
                return false;
            }
        }

        private bool InstallOrUpdatePortableGit()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string portableDir = Path.Combine(_appDir, "portable");
            string gitDir = Path.Combine(portableDir, "git");
            string gitZip = Path.Combine(Path.GetTempPath(), "mingit-64-bit.zip");

            AppendLog("[INFO] Fetching latest MinGit release...");
            try
            {
                string downloadUrl = FetchLatestMinGitUrl();
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    AppendLog("[ERROR] MinGit release URL not found.");
                    return false;
                }

                AppendLog("[INFO] Downloading " + downloadUrl + "...");
                DownloadFile(downloadUrl, gitZip);
                if (Directory.Exists(gitDir))
                {
                    ClearReadOnlyAttributes(gitDir);
                    Directory.Delete(gitDir, true);
                }
                Directory.CreateDirectory(gitDir);
                ZipFile.ExtractToDirectory(gitZip, gitDir);
                File.Delete(gitZip);
                AppendLog("[OK] Portable Git installed.");
                return File.Exists(_gitExe);
            }
            catch (Exception ex)
            {
                AppendLog("[ERROR] Failed to download/extract Portable Git: " + ex.Message);
                return false;
            }
        }

        private static void DownloadFile(string url, string destinationPath)
        {
            if (File.Exists(destinationPath))
            {
                File.Delete(destinationPath);
            }

            using (WebClient wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "AgyAcpBridge/" + AppVersion);
                wc.DownloadFile(url, destinationPath);
            }
        }

        private static string FetchLatestMinGitUrl()
        {
            using (WebClient wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "AgyAcpBridge/" + AppVersion);
                string json = wc.DownloadString(GitLatestReleaseApi);
                MatchCollection matches = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
                foreach (Match match in matches)
                {
                    string url = match.Groups[1].Value;
                    string fileName = Path.GetFileName(url);
                    if (fileName.StartsWith("MinGit-", StringComparison.OrdinalIgnoreCase)
                        && fileName.EndsWith("-64-bit.zip", StringComparison.OrdinalIgnoreCase)
                        && !fileName.Contains("busybox"))
                    {
                        return url;
                    }
                }
            }

            return string.Empty;
        }

        private string FindAgyBinary()
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(';');
            foreach (string rawDir in dirs)
            {
                string dir = rawDir.Trim();
                if (string.IsNullOrEmpty(dir))
                {
                    continue;
                }
                string candidate = Path.Combine(dir, "agy.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
            {
                string fallback = Path.Combine(localAppData, "agy", "bin", "agy.exe");
                if (File.Exists(fallback))
                {
                    return fallback;
                }
            }

            return string.Empty;
        }

        private bool UpdateOrCloneRepo(string gitExe)
        {
            string gitFolder = Path.Combine(_bridgeDir, ".git");
            if (Directory.Exists(gitFolder))
            {
                AppendLog("[INFO] Updating repository in " + _bridgeDir + "...");
                int fetchCode = RunGitCommand(gitExe, "-C \"" + _bridgeDir + "\" fetch origin");
                if (fetchCode != 0)
                {
                    AppendLog("[ERROR] git fetch failed with exit code " + fetchCode);
                    return false;
                }

                int resetCode = RunGitCommand(gitExe, "-C \"" + _bridgeDir + "\" reset --hard origin/main");
                if (resetCode != 0)
                {
                    AppendLog("[ERROR] git reset failed with exit code " + resetCode);
                    return false;
                }

                AppendLog("[OK] Repository in " + _bridgeDir + " updated successfully.");
                return true;
            }

            if (Directory.Exists(_bridgeDir))
            {
                AppendLog("[INFO] Removing old folder " + _bridgeDir + "...");
                try
                {
                    ClearReadOnlyAttributes(_bridgeDir);
                    Directory.Delete(_bridgeDir, true);
                }
                catch (Exception ex)
                {
                    AppendLog("[ERROR] Failed to delete " + _bridgeDir + ": " + ex.Message);
                    return false;
                }
            }

            AppendLog("[INFO] Running git clone from " + RepoUrl + "...");
            int cloneCode = RunGitCommand(gitExe, "clone \"" + RepoUrl + "\" \"" + _bridgeDir + "\"");
            if (cloneCode != 0)
            {
                AppendLog("[ERROR] git clone failed with exit code " + cloneCode);
                return false;
            }

            AppendLog("[OK] Repository cloned into " + _bridgeDir);
            return true;
        }

        private int RunGitCommand(string gitExe, string arguments)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = gitExe,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (Process proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += (s, args) =>
                {
                    if (!string.IsNullOrEmpty(args.Data))
                    {
                        AppendLog(args.Data);
                    }
                };
                proc.ErrorDataReceived += (s, args) =>
                {
                    if (!string.IsNullOrEmpty(args.Data))
                    {
                        AppendLog(args.Data);
                    }
                };

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        private static void ClearReadOnlyAttributes(string directoryPath)
        {
            foreach (string file in Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        private void PatchBridgeFiles(string pythonExe)
        {
            string bridgePy = Path.Combine(_bridgeDir, "bridge.py");
            string content = File.ReadAllText(bridgePy, Encoding.UTF8);

            if (!content.Contains("ADMIN_HTML = r\"\"\""))
            {
                content = content.Replace("ADMIN_HTML = \"\"\"", "ADMIN_HTML = r\"\"\"");
            }

            if (!content.Contains("location.search"))
            {
                content = content.Replace("fetch(u,", "fetch(u+(location.search||''),");
            }

            const string oldAuthed = "return os.path.isfile(os.path.join(profile_dir(name), TOKEN_FILE))";
            const string newAuthed = "return os.path.isfile(os.path.join(profile_dir(name), TOKEN_FILE)) or (name == \"default\" and os.path.isfile(os.path.join(profile_dir(name), \"jetski_state.pbtxt\")))";
            if (!content.Contains("jetski_state.pbtxt"))
            {
                content = content.Replace(oldAuthed, newAuthed);
            }

            if (!content.Contains("_no_win_popen"))
            {
                const string subprocessImport = "import subprocess";
                const string silentPopenPatch = "import subprocess\nif os.name == \"nt\":\n    _orig_popen = subprocess.Popen\n    def _no_win_popen(*a, **kw):\n        kw.setdefault(\"creationflags\", 0x08000000)\n        return _orig_popen(*a, **kw)\n    subprocess.Popen = _no_win_popen";
                int idx = content.IndexOf(subprocessImport, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    content = content.Remove(idx, subprocessImport.Length).Insert(idx, silentPopenPatch);
                }
            }

            File.WriteAllText(bridgePy, content, new UTF8Encoding(false));
            AppendLog("[OK] bridge.py patched successfully.");

            string workDir = Path.Combine(_bridgeDir, "work");
            string agentsDir = Path.Combine(workDir, ".agents");
            Directory.CreateDirectory(agentsDir);

            string srcDeny = Path.Combine(_bridgeDir, "hooks", "deny_builtin.py");
            string dstDeny = Path.Combine(agentsDir, "deny_builtin.py");
            if (File.Exists(srcDeny))
            {
                string denyText = File.ReadAllText(srcDeny, Encoding.UTF8);
                denyText = denyText.Replace("\"/root/agy-bridge/work/.bridge-mode\"", "r\"" + Path.Combine(workDir, ".bridge-mode") + "\"");
                File.WriteAllText(dstDeny, denyText, new UTF8Encoding(false));
            }

            string escapedPy = pythonExe.Replace("\\", "\\\\");
            string escapedDeny = dstDeny.Replace("\\", "\\\\");
            string hooksJson = "{\n" +
                               "  \"bridge-no-builtin-tools\": {\n" +
                               "    \"PreToolUse\": [\n" +
                               "      {\n" +
                               "        \"matcher\": \"run_command|read_file|write_file|edit_file|view_file|grep_search|list_dir|find_by_name|search_web|manage_task|browser_.*\",\n" +
                               "        \"hooks\": [\n" +
                               "          {\n" +
                               "            \"type\": \"command\",\n" +
                               "            \"command\": \"\\\"" + escapedPy + "\\\" \\\"" + escapedDeny + "\\\"\",\n" +
                               "            \"timeout\": 10\n" +
                               "          }\n" +
                               "        ]\n" +
                               "      }\n" +
                               "    ]\n" +
                               "  }\n" +
                               "}\n";
            File.WriteAllText(Path.Combine(agentsDir, "hooks.json"), hooksJson, new UTF8Encoding(false));
            AppendLog("[OK] Tool-calling hook configured with Portable Python.");
        }

        private sealed class ModelItem
        {
            public string Id { get; set; }
            public string DisplayName { get; set; }
        }

        private List<ModelItem> FetchAgyModels(string agyExe)
        {
            List<ModelItem> items = new List<ModelItem>();
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = agyExe,
                Arguments = "models",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (Process proc = new Process { StartInfo = psi })
            {
                proc.Start();
                string stdout = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(15000);

                foreach (string rawLine in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = rawLine.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("Fetching", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string[] parts = trimmed.Split(new[] { '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2)
                    {
                        items.Add(new ModelItem
                        {
                            Id = parts[0].Trim(),
                            DisplayName = parts[1].Trim()
                        });
                    }
                    else
                    {
                        int firstSpace = trimmed.IndexOf(' ');
                        if (firstSpace > 0)
                        {
                            items.Add(new ModelItem
                            {
                                Id = trimmed.Substring(0, firstSpace).Trim(),
                                DisplayName = trimmed.Substring(firstSpace + 1).Trim()
                            });
                        }
                        else
                        {
                            items.Add(new ModelItem
                            {
                                Id = trimmed,
                                DisplayName = trimmed
                            });
                        }
                    }
                }
            }

            if (items.Count == 0)
            {
                items.Add(new ModelItem
                {
                    Id = DefaultModel,
                    DisplayName = "Gemini 4 Hydrogen (Medium)"
                });
            }

            return items;
        }

        private void LaunchBridgeProcess(string pythonExe, string agyExe)
        {
            KillListenersOnPort(BridgePort);

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string profilesDir = Path.Combine(userProfile, ".agy-profiles");
            string workDir = Path.Combine(_bridgeDir, "work");
            Directory.CreateDirectory(profilesDir);

            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments = "-u bridge.py",
                WorkingDirectory = _bridgeDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            psi.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
            psi.EnvironmentVariables["AGY_BIN"] = agyExe;
            psi.EnvironmentVariables["AGY_APPDATA_ROOT"] = Path.Combine(userProfile, ".gemini");
            psi.EnvironmentVariables["AGY_PROFILES_DIR"] = profilesDir;
            psi.EnvironmentVariables["AGY_CWD"] = workDir;
            psi.EnvironmentVariables["HOME"] = userProfile;
            psi.EnvironmentVariables["AGY_BRIDGE_PORT"] = BridgePort.ToString();
            psi.EnvironmentVariables["AGY_ADMIN_TOKEN"] = AdminToken;
            psi.EnvironmentVariables["AGY_DEFAULT_MODEL"] = DefaultModel;
            psi.EnvironmentVariables["AGY_PRIMARY_PROFILE"] = "default";

            _bridgeProcess = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };

            _bridgeProcess.OutputDataReceived += (s, args) =>
            {
                if (!string.IsNullOrEmpty(args.Data))
                {
                    AppendLog(args.Data);
                }
            };
            _bridgeProcess.ErrorDataReceived += (s, args) =>
            {
                if (!string.IsNullOrEmpty(args.Data))
                {
                    AppendLog(args.Data);
                }
            };
            _bridgeProcess.Exited += (s, args) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isStartingOrRunning = false;
                    UpdateButtons(running: false);
                    SetStatus("Status: Stopped", Brushes.DarkOrange);
                }));
            };

            _bridgeProcess.Start();
            _bridgeProcess.BeginOutputReadLine();
            _bridgeProcess.BeginErrorReadLine();
        }

        private async Task PollHealthAndOpenBrowserAsync(CancellationToken token)
        {
            string healthUrl = "http://127.0.0.1:" + BridgePort + "/health";
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(1);
                for (int i = 0; i < 30; i++)
                {
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    try
                    {
                        HttpResponseMessage resp = await client.GetAsync(healthUrl, token);
                        if (resp.IsSuccessStatusCode)
                        {
                            SetStatus("Status: Running (Port " + BridgePort + ")", Brushes.ForestGreen);
                            Dispatcher.Invoke(() => OpenAdminButton.IsEnabled = true);
                            OpenAdminInBrowser();
                            return;
                        }
                    }
                    catch
                    {
                        // Server still starting
                    }

                    await Task.Delay(500, token);
                }
            }
        }

        private void OpenAdminInBrowser()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = AdminUrlBox.Text,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                AppendLog("[WARN] Failed to open browser: " + ex.Message);
            }
        }

        private void KillListenersOnPort(int port)
        {
            try
            {
                ProcessStartInfo netstatPsi = new ProcessStartInfo
                {
                    FileName = "netstat",
                    Arguments = "-ano -p tcp",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                HashSet<int> pids = new HashSet<int>();
                using (Process proc = Process.Start(netstatPsi))
                {
                    if (proc == null)
                    {
                        return;
                    }
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(5000);

                    string portToken = ":" + port;
                    foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string line = rawLine.Trim();
                        if (!line.Contains(portToken) || !line.Contains("LISTENING"))
                        {
                            continue;
                        }

                        string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 5 && parts[1].EndsWith(portToken, StringComparison.Ordinal))
                        {
                            int pid;
                            if (int.TryParse(parts[parts.Length - 1], out pid) && pid > 0)
                            {
                                pids.Add(pid);
                            }
                        }
                    }
                }

                int currentPid = Process.GetCurrentProcess().Id;
                foreach (int pid in pids)
                {
                    if (pid == currentPid)
                    {
                        continue;
                    }

                    AppendLog("[INFO] Cleaning up previous process on port " + port + " (PID " + pid + ")...");
                    ProcessStartInfo killPsi = new ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = "/F /T /PID " + pid,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process killer = Process.Start(killPsi))
                    {
                        if (killer != null)
                        {
                            killer.WaitForExit(3000);
                        }
                    }
                }
            }
            catch
            {
                // Best-effort port cleanup
            }
        }

        private void StopBridgeProcess()
        {
            if (_runCts != null)
            {
                _runCts.Cancel();
                _runCts.Dispose();
                _runCts = null;
            }

            if (_bridgeProcess != null)
            {
                try
                {
                    if (!_bridgeProcess.HasExited)
                    {
                        ProcessStartInfo killPsi = new ProcessStartInfo
                        {
                            FileName = "taskkill",
                            Arguments = "/F /T /PID " + _bridgeProcess.Id,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using (Process killer = Process.Start(killPsi))
                        {
                            if (killer != null)
                            {
                                killer.WaitForExit(3000);
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore shutdown race
                }
                finally
                {
                    _bridgeProcess.Dispose();
                    _bridgeProcess = null;
                }
            }

            _isStartingOrRunning = false;
            UpdateButtons(running: false);
        }

        private enum BadgeState
        {
            Pending,
            Success,
            Warning,
            Error
        }

        private void SetBadge(Border badge, TextBlock label, string text, BadgeState state)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                label.Text = text;
                if (state == BadgeState.Success)
                {
                    badge.Background = new SolidColorBrush(Color.FromRgb(240, 253, 244));
                    badge.BorderBrush = new SolidColorBrush(Color.FromRgb(187, 247, 208));
                    label.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
                }
                else if (state == BadgeState.Warning)
                {
                    badge.Background = new SolidColorBrush(Color.FromRgb(255, 251, 235));
                    badge.BorderBrush = new SolidColorBrush(Color.FromRgb(253, 230, 138));
                    label.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
                }
                else if (state == BadgeState.Error)
                {
                    badge.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
                    badge.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                    label.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
                }
                else
                {
                    badge.Background = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                    badge.BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
                    label.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
                }
            }));
        }

        private void ShowAlert(string title, string message, AlertActionKind actionKind, string actionButtonText)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _pendingAlertAction = actionKind;
                AlertTitleText.Text = title;
                AlertMessageText.Text = message;

                if (actionKind != AlertActionKind.None && !string.IsNullOrEmpty(actionButtonText))
                {
                    AlertActionButton.Content = actionButtonText;
                    AlertActionButton.Visibility = Visibility.Visible;
                }
                else
                {
                    AlertActionButton.Visibility = Visibility.Collapsed;
                }

                AlertBanner.Visibility = Visibility.Visible;
            }));
        }

        private void HideAlert()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _pendingAlertAction = AlertActionKind.None;
                AlertBanner.Visibility = Visibility.Collapsed;
                AlertActionButton.Visibility = Visibility.Collapsed;
            }));
        }

        private void UpdateButtons(bool running)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                StartButton.IsEnabled = !running;
                StopButton.IsEnabled = running;
                if (!running)
                {
                    OpenAdminButton.IsEnabled = false;
                }
            }));
        }

        private void SetStatus(string text, Brush color)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                StatusText.Text = text;
                StatusText.Foreground = color;
            }));
        }

        private void AppendLog(string line)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                LogBox.AppendText(line + Environment.NewLine);
                LogBox.ScrollToEnd();
            }));
        }
    }
}
