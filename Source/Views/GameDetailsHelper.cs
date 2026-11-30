using Adw;
using Gtk;
using TreasureChest.Source.Dialogs;
using TreasureChest.Source.Helpers;
using TreasureChest.Source.Services.Downloads;
using TreasureChest.Source.Services.Install;
using TreasureChest.Source.Services.Launcher;
using TreasureChest.Source.Services.Library;
using TreasureChest.Source.Services.Runners;
using Spinner = Adw.Spinner;

namespace TreasureChest.Source.Views;

public static class GameDetailsHelper
{
    public static Widget CreatePlayButton(MainWindow parentWindow, GameEntry gameEntry, Stack mainButtonStack)
    {
        // The popover data:
        var installedGameOptionsPopover = Popover.New();
        var installedGameOptionsBox = Box.New(Orientation.Vertical, 12);
        installedGameOptionsPopover.Child = installedGameOptionsBox;
         
        var uninstallButton = Button.NewWithLabel("Uninstall");

        uninstallButton.OnClicked += (_, _) =>
        {
            installedGameOptionsPopover.Popdown();
            ConfirmUninstallDialog.Show(parentWindow, gameEntry);
        };
            
        var configureLaunchParametersButton = Button.NewWithLabel("Change Launch Parameters");

        configureLaunchParametersButton.OnClicked += (_, _) =>
        {
            installedGameOptionsPopover.Popdown();
            var modal = new LaunchParametersDialog(parentWindow, gameEntry);
            modal.Present();
        };
            
        var openLogButton = Button.NewWithLabel("Open Last Execution Log");
        openLogButton.Sensitive = LauncherService.Instance.TryGetLastLogPath(gameEntry.Id, out _);
        
        openLogButton.OnClicked += (_, _) =>
        {
            OpenLogFile(gameEntry.Id);
            installedGameOptionsPopover.Popdown();
        };
        
        installedGameOptionsBox.OnShow += (sender, args) =>
        {
            openLogButton.Sensitive = LauncherService.Instance.TryGetLastLogPath(gameEntry.Id, out _);
        };
            
        installedGameOptionsBox.Append(uninstallButton);
        installedGameOptionsBox.Append(configureLaunchParametersButton);
        installedGameOptionsBox.Append(openLogButton);
            
        // The button:
        var playSplitButton = SplitButton.New();
        playSplitButton.Label = "Play!";
        playSplitButton.AddCssClass("suggested-action");
        playSplitButton.AddCssClass("pill");
        playSplitButton.Popover = installedGameOptionsPopover;

        playSplitButton.OnClicked += async (sender, args) =>
        {
            // Launching the game, and checking the results:
            _ = await LaunchGameWithRunnerCheckAsync(parentWindow, gameEntry, isInstallingRunner =>
            {
                mainButtonStack.SetVisibleChildName(isInstallingRunner
                    ? "runner-setup"
                    : nameof(EGameState.Installed));
            });
            
            var hasLog = LauncherService.Instance.TryGetLastLogPath(gameEntry.Id, out _);
            openLogButton.Sensitive = hasLog;
        };

        return playSplitButton;
    }

    public static Widget CreateDownloadButton()
    {
        var downloadMenuButton = MenuButton.New();
        downloadMenuButton.Label = "Download";
        downloadMenuButton.AddCssClass("suggested-action");
        downloadMenuButton.AddCssClass("pill");
        downloadMenuButton.Sensitive = false;
        
        return downloadMenuButton;
    }
    
    public static Widget CreateRunningButton()
    {
        var runningMenuButton = MenuButton.New();
        runningMenuButton.Label = "Running...";
        runningMenuButton.AddCssClass("suggested-action");
        runningMenuButton.AddCssClass("pill");
        runningMenuButton.Sensitive = false;

        return runningMenuButton;
    }

    public static Widget CreateDownloadedButton(MainWindow parentWindow, GameEntry gameEntry)
    {
        // The button:
        var installSplitButton = SplitButton.New();
        installSplitButton.AddCssClass("suggested-action");
        installSplitButton.AddCssClass("pill");
        installSplitButton.Label = "Install Game";
            
        // The menu button, with the popover options:
        var downloadedGameOptionsPopover = Popover.New();
        var downloadedGameOptionsBox = Box.New(Orientation.Vertical, 6);
            
        // The buttons on the popover:
        var clearDownloadedDataButton = Button.NewWithLabel("Clear Downloaded Data");
        downloadedGameOptionsBox.Append(clearDownloadedDataButton);
            
        clearDownloadedDataButton.OnClicked += async (_, _) =>
        {
            downloadedGameOptionsPopover.Popdown();
            
            if (await ConfirmClearDownloadedFilesDialog.ShowAsync(parentWindow, gameEntry))
            {
                DownloadQueueService.Instance.ClearDownloadedFiles(gameEntry);    
            }
        };
            
        downloadedGameOptionsPopover.Child = downloadedGameOptionsBox;
            
        installSplitButton.Popover = downloadedGameOptionsPopover;
        installSplitButton.OnClicked += (_, _) =>
        {
            if (!DownloadQueueService.Instance.TryGetDownloadManifest(gameEntry.Slug, out var downloadManifest))
                return;
                
            _ = InstallerService.Instance.InstallAsync(gameEntry, downloadManifest);
        };
        
        return installSplitButton;
    }

    public static Widget CreateDownloadingProgressBar(GameEntry gameEntry, out ProgressBar downloadProgressBar, out Label downloadStatusLabel)
    {
        var downloadingBox = Box.New(Orientation.Horizontal, 12);
        downloadingBox.Valign = Align.Center;

        var progressInfoBox = Box.New(Orientation.Vertical, 6);
        progressInfoBox.Valign = Align.Center;
            
        downloadProgressBar = ProgressBar.New();
        downloadProgressBar.ShowText = false;
        downloadProgressBar.SetSizeRequest(220, -1);

        downloadStatusLabel = Label.New("Downloading... 0.0%");
        downloadStatusLabel.Xalign = 0;
        downloadStatusLabel.AddCssClass("caption-heading");
        downloadStatusLabel.AddCssClass("numeric");
            
        progressInfoBox.Append(downloadStatusLabel);
        progressInfoBox.Append(downloadProgressBar);
            
        var cancelButton = Button.NewFromIconName("process-stop-symbolic");
        cancelButton.TooltipText = "Cancel Download";
        cancelButton.Valign = Align.Center;
        cancelButton.AddCssClass("circular");
        cancelButton.AddCssClass("osd");
            
        cancelButton.OnClicked += (_, _) =>
        {
            DownloadQueueService.CancelDownload(gameEntry.Id, gameEntry.Slug);
        };
            
        downloadingBox.Append(progressInfoBox);
        downloadingBox.Append(cancelButton);

        return downloadingBox;
    }

    public static Widget CreateInstallingProgressBar()
    {
        var installProgressBar = ProgressBar.New();
        installProgressBar.SetSizeRequest(220, -1);
        installProgressBar.Text = "Installing...";
        installProgressBar.ShowText = true;
        installProgressBar.Vexpand = false;
        
        return installProgressBar;
    }
    
    public static Widget CreateUninstallingProgressBar()
    {
        var uninstallProgressBar = ProgressBar.New();
        uninstallProgressBar.SetSizeRequest(220, -1);
        uninstallProgressBar.Text = "Uninstalling...";
        uninstallProgressBar.ShowText = true;
        uninstallProgressBar.Vexpand = false;
        
        return uninstallProgressBar;
    }

    public static Widget CreateRunnerSetupButton()
    {
        var spinner = Spinner.New();
        var statusLabel = Label.New("Preparing Runner...");
        statusLabel.AddCssClass("numeric");
            
        var statusBox = Box.New(Orientation.Horizontal, 8);
        statusBox.Halign = Align.Center;
        statusBox.Append(spinner);
        statusBox.Append(statusLabel);

        var busyButton = Button.New();
        busyButton.Child = statusBox;
        busyButton.Sensitive = false;
        busyButton.AddCssClass("pill");

        return busyButton;
    }

    public static void OpenLogFile(long gameId)
    {
        if (!LauncherService.Instance.TryGetLastLogPath(gameId, out var logPath))
            return;

        var fileUri = new Uri(logPath).AbsoluteUri;
        Gio.Functions.AppInfoLaunchDefaultForUri(fileUri, null);
    }

    public static async Task<int> LaunchGameWithRunnerCheckAsync(MainWindow parentWindow, GameEntry gameEntry, Action<bool>? onRunnerSetupStateChanged)
    {
        try
        {
            var exitCode = await LauncherService.Instance.LaunchGameAsync(
                gameEntry: gameEntry, 
                CancellationToken.None, 
                onMissingRunner: async runnerType =>
                {
                    var shouldDownload = await MissingRunnerDialog.ShowAsync(parentWindow, gameEntry, runnerType);

                    if (!shouldDownload) 
                        return false;

                    onRunnerSetupStateChanged?.Invoke(true);

                    try
                    {
                        var downloadUrl = RunnerManagerService.GetDownloadUrlForRunner(runnerType);
                        var installed = await RunnerManagerService.Instance.InstallRunnerAsync(runnerType, downloadUrl);

                        if (!installed)
                        {
                            parentWindow.ShowToastNotification($"Failed to install {runnerType} runner.");
                        }

                        return installed;
                    }
                    finally
                    {
                        onRunnerSetupStateChanged?.Invoke(false);
                    }
                });

            var hasLog = LauncherService.Instance.TryGetLastLogPath(gameEntry.Id, out _);

            if (exitCode == 0 || !hasLog) 
                return 0;

            var toast = Toast.New($"{gameEntry.Title.EscapeMarkup()} exited with code {exitCode}");
            toast.ButtonLabel = "Open Log File";
            toast.Timeout = 6;
            toast.OnButtonClicked += (_, _) => OpenLogFile(gameEntry.Id);
            parentWindow.ShowToastNotification(toast);

            return exitCode;
        }
        catch (Exception e)
        {
            await Console.Out.WriteLineAsync($"[ERROR] - Failed to launch {gameEntry.Slug}: {e.Message}");
        }

        return -1;
    }
}