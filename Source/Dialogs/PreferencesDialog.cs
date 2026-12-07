using System.Diagnostics;
using Adw;
using Gtk;
using TreasureChest.Source.Helpers;
using TreasureChest.Source.Services;
using TreasureChest.Source.Services.Install;
using TreasureChest.Source.Services.Runners;
using Spinner = Gtk.Spinner;

namespace TreasureChest.Source.Dialogs;

public class PreferencesDialog
{
    // Private Members:
    private MainWindow _parentWindow;
    private readonly PreferencesWindow _window;

    public PreferencesDialog(MainWindow parentWindow)
    {
        _parentWindow = parentWindow;
        
        _window = PreferencesWindow.New();
        _window.TransientFor = parentWindow;
        _window.Title = "Preferences";
        _window.Modal = true;
        _window.DefaultWidth = 800;
        _window.DefaultHeight = 600;
        
        var generalPage = PrepareGeneralPage();
        var uiPage = PrepareUiPage();
        var runnersPage = PrepareRunnersPage();
        
        _window.Add(generalPage);
        _window.Add(uiPage);
        _window.Add(runnersPage);
    }

    public void Present()
    {
        _window.Present();
    }

    private PreferencesPage PrepareGeneralPage()
    {
        // The page itself:
        var page = PreferencesPage.New();
        page.IconName = "emblem-system-symbolic";
        page.Title = "General";

        // The storage group:
        var storageGroup = PreferencesGroup.New();
        storageGroup.Title = "Directories";
        storageGroup.Description = "The general directories used by the application for downloads and runtimes.";

        // Each setting row:
        var libraryRow = CreatePathRow(
            title: "Games Installation Folder",
            subtitle: SettingsService.Instance.LibraryFolder,
            onSelectPath: async path =>
            {
                SettingsService.Instance.LibraryFolder = path;

                if (!InstallerService.HasExistingInstallations(path) ||
                    !await ConfirmScanNewLibraryFolderDialog.ShowAsync(_window, path)) 
                    return;
                
                var importedCount = await InstallerService.Instance.UpdateLibraryFromPreviousFolderForInstalledGames(path);

                if (importedCount > 0)
                {
                    _parentWindow.ShowToastNotification($"Imported {importedCount} existing game(s) into your library.");
                }
            });
        
        var downloadsRow = CreatePathRow(
            title: "Installers Cache Folder",
            subtitle: SettingsService.Instance.DownloadsFolder,
            onSelectPath: path => SettingsService.Instance.DownloadsFolder = path
        );
        
        storageGroup.Add(libraryRow);
        storageGroup.Add(downloadsRow);
        
        // The downloads group:
        var downloadsGroup = PreferencesGroup.New();
        downloadsGroup.Title = "Downloads";

        var autoCleanRow = SwitchRow.New();
        autoCleanRow.Title = "Auto-Clean Downloads";
        autoCleanRow.Subtitle = "Automatically clean installer files after a game was installed successfully.";
        autoCleanRow.Active = SettingsService.Instance.AutoCleanDownloads;

        autoCleanRow.OnNotify += (_, _) =>
        {
            SettingsService.Instance.AutoCleanDownloads = autoCleanRow.Active;
        };
        
        downloadsGroup.Add(autoCleanRow);
        
        // Adding the groups to the page, and returning:
        page.Add(storageGroup);
        page.Add(downloadsGroup);
        return page;
    }
    
    private static PreferencesPage PrepareUiPage()
    {
        // The page itself:
        var page = PreferencesPage.New();
        page.IconName = "ui-symbolic";
        page.Title = "User Interface";

        // The general group:
        var generalGroup = PreferencesGroup.New();
        generalGroup.Title = "General";
        generalGroup.Description = "General configuration that affect the whole application.";

        // Each setting row:
        var defaultViewRow = ComboRow.New();
        defaultViewRow.Title = "Startup View";
        defaultViewRow.Subtitle = "The default tab opened when the app starts";

        var stringList = StringList.New(Enum.GetNames<EMainWindowTabs>());
        defaultViewRow.Model = stringList;

        defaultViewRow.Selected = (uint)SettingsService.Instance.StartupDefaultView;

        defaultViewRow.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() != "selected") 
                return;
            
            var selectedIndex = defaultViewRow.Selected;
            SettingsService.Instance.StartupDefaultView = (EMainWindowTabs)selectedIndex;
        };
        
        // Adding the rows:
        generalGroup.Add(defaultViewRow);
        
        // Adding the groups to the page, and returning:
        page.Add(generalGroup);
        return page;
    }
    
    private PreferencesPage PrepareRunnersPage()
    {
        // The page itself:
        var page = PreferencesPage.New();
        page.IconName = "applications-system-symbolic";
        page.Title = "Runners";

        // The storage group:
        var storageGroup = PreferencesGroup.New();
        storageGroup.Title = "Directories";
        storageGroup.Description = "The directories used by the runtimes.";

        // Each setting row:
        var runtimesRow = CreatePathRow(
            title: "Runtimes and Runners Folder",
            subtitle: SettingsService.Instance.RuntimesFolder,
            onSelectPath: path => SettingsService.Instance.RuntimesFolder = path
        );
        
        storageGroup.Add(runtimesRow);
        
        // The runtimes group:
        var downloadsGroup = PreferencesGroup.New();
        downloadsGroup.Title = "Installed Runtimes";
        downloadsGroup.Description = "The engines used to run Windows, DOS and Arcade games in Linux";
        
        var preferSystemRuntimes = SwitchRow.New();
        preferSystemRuntimes.Title = "Prefer System Runtimes";
        preferSystemRuntimes.Subtitle = "Use the system-installed runtimes when launching a game. If not available, fallback to downloaded runtimes.";
        preferSystemRuntimes.Active = SettingsService.Instance.PreferSystemRunners;

        preferSystemRuntimes.OnNotify += (_, _) =>
        {
            SettingsService.Instance.PreferSystemRunners = preferSystemRuntimes.Active;
        };
        
        downloadsGroup.Add(preferSystemRuntimes);
        
        // Add runner rows dynamically
        downloadsGroup.Add(CreateRuntimeRow(
            runnerType: ERunnerType.DosBox, 
            displayName: "DOSBox Staging", 
            description: "DOS game emulator"
        ));

        downloadsGroup.Add(CreateRuntimeRow(
            runnerType: ERunnerType.ScummVm, 
            displayName: "ScummVM", 
            description: "Classic graphic adventure game engine"
        ));

        downloadsGroup.Add(CreateRuntimeRow(
            runnerType: ERunnerType.Wine, 
            displayName: "Wine / Proton", 
            description: "Windows compatibility layer"
        ));
        
        // Adding the groups to the page, and returning:
        page.Add(storageGroup);
        page.Add(downloadsGroup);
        return page;
    }

    private ActionRow CreatePathRow(string title, string subtitle, Action<string> onSelectPath)
    {
        var row = ActionRow.New();
        row.Title = title;
        row.Subtitle = string.IsNullOrWhiteSpace(subtitle) ? "Not Configured" : subtitle;

        var folderButton = Button.NewFromIconName("folder-open-symbolic");
        folderButton.Valign = Align.Center;
        folderButton.AddCssClass("flat");
        folderButton.TooltipText = "Select Folder";
        
        var openInFileManagerButton = Button.NewFromIconName("external-link-symbolic");
        openInFileManagerButton.Valign = Align.Center;
        openInFileManagerButton.AddCssClass("flat");
        openInFileManagerButton.TooltipText = "Open in File Manager";

        folderButton.OnClicked += async (_, _) =>
        {
            var dialog = FileDialog.New();
            dialog.Title = $"Select {title}";

            try
            {
                var folder = await dialog.SelectFolderAsync(_window);

                if (folder is null) 
                    return;
                
                var selectedPath = folder.GetPath();

                if (string.IsNullOrWhiteSpace(selectedPath)) 
                    return;
                    
                row.Subtitle = selectedPath;
                onSelectPath(selectedPath);
            }
            catch
            {
                // The dialog was canceled...
            }
        };
        
        openInFileManagerButton.OnClicked += (_, _) =>
        {
            var pathToOpen = row.Subtitle;

            if (string.IsNullOrWhiteSpace(pathToOpen))
                return;
            
            Directory.CreateDirectory(pathToOpen);
            Process.Start("xdg-open", pathToOpen);
        };
        
        row.AddSuffix(folderButton);
        row.AddSuffix(openInFileManagerButton);
        row.ActivatableWidget = folderButton;
        return row;
    }

    private static ActionRow CreateRuntimeRow(ERunnerType runnerType, string displayName, string description)
    {
        var row = ActionRow.New();
        row.Title = displayName;
        row.Subtitle = description;
        
        var info = RunnerManagerService.GetRunnerInformation(runnerType);

        var statusIcon = Image.New();
        statusIcon.Valign = Align.Center;
        statusIcon.MarginEnd = 8;

        if (info.IsAvailable)
        {
            statusIcon.SetFromIconName("circle-check-cross-symbolic");
            statusIcon.TooltipText = "Installed and Ready";
            row.AddSuffix(statusIcon);
        }
        else
        {
            var downloadButton = Button.NewFromIconName("folder-download-symbolic");
            downloadButton.Valign = Align.Center;
            downloadButton.AddCssClass("flat");
            downloadButton.TooltipText = $"Download portable {displayName}";

            var spinner = Spinner.New();
            spinner.Valign = Align.Center;
            spinner.Visible = false;

            downloadButton.OnClicked += async (_, _) =>
            {
                downloadButton.Sensitive = false;
                downloadButton.Visible = false;
                spinner.Visible = true;
                spinner.Spinning = true;
                spinner.MarginEnd = 8;

                var downloadUrl = RunnerManagerService.GetDownloadUrlForRunner(runnerType);
                var success = await RunnerManagerService.InstallRunnerAsync(runnerType, downloadUrl);
                
                spinner.Spinning = false;
                spinner.Visible = false;

                if (success)
                {
                    var checkIcon = Image.NewFromIconName("circle-check-cross-symbolic");
                    checkIcon.Valign = Align.Center;
                    checkIcon.MarginEnd = 8;

                    row.Remove(downloadButton);
                    row.Remove(spinner);
                    row.AddSuffix(checkIcon);
                }
                else
                {
                    downloadButton.Sensitive = true;
                    downloadButton.Visible = true;
                }
            };

            row.AddSuffix(spinner);
            row.AddSuffix(downloadButton);
            row.ActivatableWidget = downloadButton;
        }
        
        return row;
    }
}