using System.Globalization;
using Adw;
using Gtk;
using TreasureChest.Source.Helpers;
using TreasureChest.Source.Services.Downloads;
using TreasureChest.Source.Services.GOG;
using TreasureChest.Source.Services.Library;
using TreasureChest.Source.Services.Library.Records;
using TreasureChest.Source.Views.Library;

namespace TreasureChest.Source.Views.GameDetails;

public class GameHeroBanner : IView
{
    // Private Members:
    private readonly MainWindow _parentWindow;
    private readonly GameEntry _gameEntry;
    private readonly Overlay _rootOverlay;
    private readonly Picture _backgroundPicture;
    private readonly Stack _mainButtonStack;
    
    // The PlayStats for the game:
    private readonly Label _timePlayedLabel;
    private readonly Label _lastPlayedLabel;
    private readonly Box _lastPlayedBox;
    
    // Download Fields:
    private ProgressBar? _downloadProgressBar;
    private Label? _downloadStatusLabel;
    private uint _installProgressPulseTimeoutId;
    
    public GameHeroBanner(MainWindow parentWindow, GameEntry gameEntry)
    {
        _parentWindow = parentWindow;
        _gameEntry = gameEntry;
        
        // Creating the main button stack (This button changes as the game state also changes):
        _mainButtonStack = Stack.New();
        _mainButtonStack.TransitionType = StackTransitionType.Crossfade;
        _mainButtonStack.Halign = Align.Start;
        PopulateMainButtonStack();
        
        // The background picture:
        _backgroundPicture = Picture.New();
        _backgroundPicture.ContentFit = ContentFit.Cover;

        var scrimBox = Box.New(Orientation.Vertical, 0);
        scrimBox.AddCssClass("scrim-overlay");
        scrimBox.CanTarget = false;
        
        // The stats for the game:
        var statsBox = Box.New(Orientation.Horizontal, 16);
        statsBox.Valign = Align.Center;
        statsBox.MarginStart = 8;
        
        // Time Played:
        var timePlayedBox = Box.New(Orientation.Horizontal, 6);
        var clockIcon = Image.NewFromIconName("preferences-system-time-symbolic");
        clockIcon.PixelSize = 16;
        clockIcon.AddCssClass("dim-label");
        
        _timePlayedLabel = Label.New(FormatPlayTime(_gameEntry.PlayStats.TimePlayed));
        _timePlayedLabel.AddCssClass("caption-heading");
        _timePlayedLabel.AddCssClass("dim-label");
        _timePlayedLabel.AddCssClass("numeric");
        
        timePlayedBox.Append(clockIcon);
        timePlayedBox.Append(_timePlayedLabel);
        
        // Last Played:
        _lastPlayedBox = Box.New(Orientation.Horizontal, 6);
        var calendarIcon = Image.NewFromIconName("x-office-calendar-symbolic");
        calendarIcon.PixelSize = 16;
        calendarIcon.AddCssClass("dim-label");
        
        _lastPlayedLabel = Label.New(FormatLastPlayedDate(_gameEntry.PlayStats.LastPlayedDate));
        _lastPlayedLabel.AddCssClass("caption-heading");
        _lastPlayedLabel.AddCssClass("dim-label");
        _lastPlayedLabel.AddCssClass("numeric");
        
        _lastPlayedBox.Append(calendarIcon);
        _lastPlayedBox.Append(_lastPlayedLabel);
        
        statsBox.Append(timePlayedBox);
        statsBox.Append(_lastPlayedBox);

        _lastPlayedBox.Visible = _gameEntry.PlayStats.LastPlayedDate is not null;
        
        // The label for the game title:
        var titleLabel = Label.New(_gameEntry.Title);
        titleLabel.AddCssClass("title-1");
        titleLabel.Halign = Align.Start;
        titleLabel.Wrap = true;
        
        var controlsBox = Box.New(Orientation.Vertical, 16);
        controlsBox.Valign = Align.End;
        controlsBox.Halign = Align.Start;
        controlsBox.MarginStart = 24;
        controlsBox.MarginEnd = 24;
        controlsBox.MarginBottom = 24;
        controlsBox.MarginBottom = 24;
        
        controlsBox.Append(titleLabel);
        controlsBox.Append(_mainButtonStack);
        controlsBox.Append(statsBox);
        
        // Finally, we create the root widget:
        _rootOverlay = Overlay.New();
        _rootOverlay.SetSizeRequest(-1, 340);
        _rootOverlay.AddOverlay(scrimBox);
        _rootOverlay.AddOverlay(controlsBox);
        _rootOverlay.Child = _backgroundPicture;

        _rootOverlay.OnUnrealize += (_, _) =>
        {
            if (_installProgressPulseTimeoutId == 0)
                return;

            GLib.Functions.SourceRemove(_installProgressPulseTimeoutId);
            _installProgressPulseTimeoutId = 0;
        };
        
        _ = FetchBackgroundImageAsync();
        _ = FetchGameContentAsync();
        
        UpdateGameState(LibraryService.Instance.GetGameState(_gameEntry.Id));
    }

    public void UpdateGameState(EGameState gameState)
    {
        switch (gameState)
        {
            case EGameState.Downloaded:
                if (_mainButtonStack.GetChildByName(nameof(EGameState.Downloaded)) is SplitButton splitButton)
                {
                    splitButton.Label = "Install Downloaded Game";   
                }
                break;
            case EGameState.Installing:
                if (_installProgressPulseTimeoutId == 0)
                {
                    _installProgressPulseTimeoutId = GLib.Functions.TimeoutAdd(0, 100, () => 
                        {
                            if (_mainButtonStack.GetChildByName(nameof(EGameState.Installing)) is not ProgressBar progressBar) 
                                return false;
                        
                            progressBar.Pulse();
                            return true;
                        }
                    );
                }
                break;
        }

        // Removing the installing status just in case:
        if (gameState != EGameState.Installing && _installProgressPulseTimeoutId != 0)
        {
            GLib.Functions.SourceRemove(_installProgressPulseTimeoutId);
            _installProgressPulseTimeoutId = 0;
        }
        
        // Finally, deciding which button is visible:
        _mainButtonStack.SetVisibleChildName(gameState.ToString());
    }

    public void UpdateGamePlayStats(GamePlayStats playStats)
    {
        _timePlayedLabel.SetText(FormatPlayTime(playStats.TimePlayed));
        _lastPlayedLabel.SetText(FormatLastPlayedDate(playStats.LastPlayedDate));
        _lastPlayedBox.Visible = playStats.LastPlayedDate is not null;
    }
    
    public void UpdateDownloadProgress()
    {
        if (_downloadProgressBar is null || _downloadStatusLabel is null)
            return;
            
        var gameTasks = DownloadQueueService.Instance.GetTasksForGame(_gameEntry.Id);

        if (gameTasks.Count == 0)
            return;

        var totalBytesSum = gameTasks.Sum(t => t.TotalBytes);
        var totalDownloadedBytesSum = gameTasks.Sum(t => t.TotalBytesDownloaded);
        var progress = totalBytesSum > 0 ? (double)totalDownloadedBytesSum / totalBytesSum : 0;

        _downloadProgressBar.Fraction = progress;
        _downloadStatusLabel.SetText($"Downloading... {progress:P1}");
    }
    
    private void PopulateMainButtonStack()
    {
        // Adding the buttons to the stack:
        _mainButtonStack.AddNamed(GameDetailsHelper.CreatePlayButton(_parentWindow, _gameEntry, _mainButtonStack), nameof(EGameState.Installed));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateDownloadButton(), nameof(EGameState.Available));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateRunningButton(), nameof(EGameState.Running));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateDownloadedButton(_parentWindow, _gameEntry), nameof(EGameState.Downloaded));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateDownloadingProgressBar(_gameEntry, out _downloadProgressBar, out _downloadStatusLabel), nameof(EGameState.Downloading));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateInstallingProgressBar(), nameof(EGameState.Installing));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateUninstallingProgressBar(), nameof(EGameState.Uninstalling));
        _mainButtonStack.AddNamed(GameDetailsHelper.CreateRunnerSetupButton(), "runner-setup");
    }
    
    private void PopulateDownloadPopover(MenuButton downloadButton, GameContentEntry gameContent)
    {
        var downloadPopover = Popover.New();
            
        var downloadPopoverBox = Box.New(Orientation.Vertical, 4);
        downloadPopoverBox.AddCssClass("popover");
        downloadPopoverBox.SetSizeRequest(300, -1);
        downloadPopoverBox.MarginTop = 8;
        downloadPopoverBox.MarginBottom = 8;
        downloadPopoverBox.MarginStart = 8;
        downloadPopoverBox.MarginEnd = 8;

        var listBox = ListBox.New();
        listBox.SelectionMode = SelectionMode.None;
        listBox.AddCssClass("boxed-list");

        foreach (var (languageString, availablePlatforms) in gameContent.Downloads)
        {
            var expanderRow = ExpanderRow.New();
            expanderRow.Title = languageString;

            var (windowsIcon, linuxIcon) = LibraryView.LoadPlatformIcons();
            windowsIcon.Visible = false;
            linuxIcon.Visible = false;
            
            foreach (var platform in availablePlatforms.Reverse())
            {
                switch (platform.Platform)
                {
                    case ESystemPlatform.Windows:
                        windowsIcon.Visible = true;
                        break;
                    case ESystemPlatform.Linux:
                        linuxIcon.Visible = true;
                        break;
                }

                var platformRow = ActionRow.New();
                platformRow.Title = $"Download for {platform.Platform.ToString()}";
                platformRow.Subtitle = $"{platform.Items.Count} file(s)";
                platformRow.Activatable = true;
                platformRow.Halign = Align.Fill;

                platformRow.OnActivated += (_, _) =>
                {
                    downloadPopover.Popdown();
                    HandleStartDownloads(languageString, platform);
                };
                
                expanderRow.AddRow(platformRow);
            }

            var iconsBox = Box.New(Orientation.Horizontal, 6);
            iconsBox.Valign = Align.Center;
            iconsBox.MarginEnd = 8;
            
            iconsBox.Append(windowsIcon);
            iconsBox.Append(linuxIcon);

            expanderRow.AddSuffix(iconsBox);
            listBox.Append(expanderRow);
        }

        downloadPopoverBox.Append(listBox);
        downloadPopover.Child = downloadPopoverBox;
        downloadButton.Popover = downloadPopover;
        downloadButton.Sensitive = true;
    }

    private async Task FetchBackgroundImageAsync()
    {
        var localBgImagePath = await ImagePrefetchService.Instance.FetchImageWithPriorityAsync(_gameEntry.Id, EImageType.Background, _gameEntry.ImageLinks.Background);

        if (!File.Exists(localBgImagePath))
            return;
        
        _backgroundPicture.SetFilename(localBgImagePath);
    }
    
    private async Task FetchGameContentAsync()
    {
        var responseGameContent = await GogService.Instance.FetchGameContentDetails(_gameEntry);
        var gameContentEntry = GameContentEntry.TryCreate(responseGameContent);

        if (gameContentEntry is null)
            return;

        // Updating the download button:
        if (_mainButtonStack.GetChildByName(nameof(EGameState.Available)) is not MenuButton downloadButton)
            return;
        
        PopulateDownloadPopover(downloadButton, gameContentEntry);
    }
    
    private async void HandleStartDownloads(string language, PlatformContent platformContent)
    {
        try
        {
            // Fetching the list of files:
            if (platformContent.Items.Count == 0)
                return;

            var fileCountStr = $"{platformContent.Items.Count} file";

            if (platformContent.Items.Count > 1)
            {
                fileCountStr += "s";
            }
        
            // Queueing the download of all files:
            foreach (var downloadItem in platformContent.Items)
            {
                try
                {
                    var finalUrl = await GogService.Instance.ResolveFinalDownloadUrlAsync(downloadItem.ManualUrl);
                    var uri = new Uri(finalUrl);
                    var fileName = Path.GetFileName(uri.AbsolutePath);
                
                    if (string.IsNullOrWhiteSpace(fileName))
                    {
                        fileName = $"{_gameEntry.Title.Replace(" ", "_")}_{platformContent.Platform.ToString()}.bin";
                    }
            
                    await Console.Out.WriteLineAsync($"[INFO] - Manual URL: {downloadItem.ManualUrl}");
                    await Console.Out.WriteLineAsync($"[INFO] - Download URL: {finalUrl}");

                    _ = await DownloadQueueService.Instance.EnqueueDownload(
                        gameId: _gameEntry.Id,
                        title: $"{downloadItem.Name} ({downloadItem.Size})",
                        _gameEntry.Slug,
                        platformContent.Platform,
                        language,
                        url: finalUrl,
                        targetFileName: fileName
                    );
                }
                catch (Exception e)
                {
                    await Console.Out.WriteLineAsync($"[ERROR] - Failed to queue the requested download: {e.Message}");
                }
            }
        
            _parentWindow.ShowToastNotification($"Queued '{_gameEntry.Title.EscapeMarkup()}', in {language}, for {platformContent.Platform.ToString()} [{fileCountStr}]");
        }
        catch (Exception)
        {
            // ignored
        }
    }
    
    private static string FormatPlayTime(TimeSpan playTime)
    {
        if (playTime.TotalMinutes < 1)
            return "Never Played";

        if (Math.Abs(playTime.TotalMinutes - 1f) <= 1)
            return $"{(int)playTime.TotalMinutes} minute";
        
        return playTime.TotalHours < 1
            ? $"{(int)playTime.TotalMinutes} minutes"
            : $"{(int)playTime.TotalHours:F1} hours";
    }
    
    private static string FormatLastPlayedDate(DateTimeOffset? lastPlayedDate)
    {
        if (lastPlayedDate is null)
            return "Never";

        var localDate = lastPlayedDate.Value.ToLocalTime().Date;
        var today = DateTimeOffset.Now.Date;

        if (localDate == today)
            return "Today";

        return localDate == today.AddDays(-1)
            ? "Yesterday"
            : localDate.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    // Properties:
    public string Identifier => "GameHeroBanner";
    public Widget RootWidget => _rootOverlay;
}