using Adw;
using Gtk;
using TreasureChest.Source.Services.Downloads;
using TreasureChest.Source.Services.GOG;
using TreasureChest.Source.Services.Library;

namespace TreasureChest.Source.Views.GameDetails;

public class GameDownloadableContentSection : IView
{
    // Private Members:
    private readonly GameEntry _gameEntry;
    private readonly Box _downloadableBox;
    private readonly PreferencesGroup _dlcGroup;
    private readonly PreferencesGroup _extrasGroup;

    public GameDownloadableContentSection(GameEntry gameEntry)
    {
        _gameEntry = gameEntry;
        
        _dlcGroup = PreferencesGroup.New();
        _dlcGroup.Title = "DLC's";
        _dlcGroup.Description = "Downloadable content for this game.";
        _dlcGroup.Visible = false;
        
        _extrasGroup = PreferencesGroup.New();
        _extrasGroup.Title = "Extras";
        _extrasGroup.Description = "Arts, Music and other extras.";
        _extrasGroup.Visible = false;
        
        _downloadableBox = Box.New(Orientation.Vertical, 24);
        _downloadableBox.Append(_dlcGroup);
        _downloadableBox.Append(_extrasGroup);
        _downloadableBox.Visible = false;

        _ = FetchGameContentAsync();
    }
    
    private async Task FetchGameContentAsync()
    {
        var responseGameContent = await GogService.Instance.FetchGameContentDetails(_gameEntry);
        var gameContentEntry = GameContentEntry.TryCreate(responseGameContent);

        if (gameContentEntry is null)
            return;
        
        PopulateContentGroups(gameContentEntry);
    }
    
    private void PopulateContentGroups(GameContentEntry contentEntry)
    {
        // Handling the DLCs:
        _dlcGroup.Visible = contentEntry.Dlcs.Count > 0;

        foreach (var dlcContent in contentEntry.Dlcs)
        {
            var languagesAvailable = string.Join(", ", dlcContent.Downloads.Keys);
                
            var row = CreateDownloadRow(dlcContent.Title, "DLC Content", languagesAvailable, string.Empty, false);
            _dlcGroup.Add(row);
        }

        // Handling the extras:
        _extrasGroup.Visible = contentEntry.Extras.Count > 0;
            
        foreach (var extraContent in contentEntry.Extras)
        {
            var row = CreateDownloadRow(extraContent.Name, extraContent.Type, extraContent.Size, extraContent.ManualUrl, false);
            _extrasGroup.Add(row);
        }

        _downloadableBox.Visible = _dlcGroup.Visible || _extrasGroup.Visible;
    }
    
    private ActionRow CreateDownloadRow(string title, string typeLabel, string? size, string manualUrl, bool enableDownload)
    {
        var row = ActionRow.New();

        row.Title = System.Security.SecurityElement.Escape(title);
        
        if (!string.IsNullOrWhiteSpace(size))
        {
            row.Subtitle = System.Security.SecurityElement.Escape(size);
        }

        var pillBox = Box.New(Orientation.Horizontal, 0);
        pillBox.AddCssClass("card");
        pillBox.Valign = Align.Center;
        pillBox.MarginEnd = 12;

        var pillLabel = Label.New(typeLabel);
        pillLabel.AddCssClass("caption-heading");
        pillLabel.AddCssClass("dim-label");
        pillLabel.MarginStart = 10;
        pillLabel.MarginEnd = 10;
        pillLabel.MarginTop = 4;
        pillLabel.MarginBottom = 4;
        pillBox.Append(pillLabel);

        var downloadButton = Button.NewFromIconName("folder-download-symbolic");
        downloadButton.Valign = Align.Center;
        downloadButton.AddCssClass("flat");
        downloadButton.AddCssClass("circular");

        if (!enableDownload)
        {
            downloadButton.TooltipText = "Base game not downloaded. Download it first.";
        }
        
        downloadButton.Sensitive = enableDownload;

        downloadButton.OnClicked += async (_, _) =>
        {
            try
            {
                if (!DownloadQueueService.Instance.TryGetDownloadManifest(_gameEntry.Slug, out var downloadManifest))
                {
                    await Console.Out.WriteLineAsync($"[ERROR] - Base game is not downloaded. Cannot download extra content: {manualUrl}");
                    return;
                }
                
                var finalUrl = await GogService.Instance.ResolveFinalDownloadUrlAsync(manualUrl);
                var uri = new Uri(finalUrl);
                var fileName = Path.GetFileName(uri.AbsolutePath);
            
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    await Console.Out.WriteLineAsync($"[ERROR] - Failed to determine the downloadable content target filename: {manualUrl}");
                    return;
                }
            
                await Console.Out.WriteLineAsync($"[INFO] - Manual URL: {manualUrl}");
                await Console.Out.WriteLineAsync($"[INFO] - Download URL: {finalUrl}");
            
                _ = await DownloadQueueService.Instance.EnqueueDownload(
                    gameId: _gameEntry.Id,
                    title: $"{title} ({row.Subtitle})",
                    _gameEntry.Slug,
                    downloadManifest.Platform,
                    downloadManifest.Language,
                    url: finalUrl,
                    targetFileName: fileName
                );
            }
            catch
            {
                // ignored
            }
        };

        row.AddSuffix(pillBox);
        row.AddSuffix(downloadButton);
        return row;
    }

    // Properties:
    public string Identifier => nameof(GameDownloadableContentSection);
    public Widget RootWidget => _downloadableBox;
}