using Adw;
using Gtk;
using TreasureChest.Source.Helpers;
using TreasureChest.Source.Services.Downloads;
using TreasureChest.Source.Services.Library;
using TreasureChest.Source.Services.Library.Records;

namespace TreasureChest.Source.Views.GameDetails;

public class GameDetailsView : IView
{
    // Private Members:
    private readonly MainWindow _parentWindow;
    private readonly ToolbarView _toolbarView;
    private readonly GameHeroBanner _heroBanner;
    private readonly GameAboutCard _aboutCard;
    private readonly GameDownloadableContentSection _downloadableContentSection;
    private readonly GameEntry _game;

    public GameDetailsView(MainWindow parentWindow, GameEntry game)
    {
        _parentWindow = parentWindow;
        _game = game;

        // The header bar:
        var headerBar = Adw.HeaderBar.New();
        var backButton = Button.NewFromIconName("go-previous-symbolic");
        backButton.TooltipText = "Back to Library";
        backButton.OnClicked += (_, _) => _parentWindow.NavigateBackToLibrary();
        headerBar.PackStart(backButton);
        
        // The components of the page:
        _heroBanner = new GameHeroBanner(_parentWindow, _game);
        _aboutCard = new GameAboutCard(_parentWindow, _game);
        _downloadableContentSection = new GameDownloadableContentSection(_game);
        
        // Adding the separated class to the main layout:
        var bodyBox = Box.New(Orientation.Vertical, 24);
        bodyBox.Append(_aboutCard.RootWidget);
        bodyBox.Append(_downloadableContentSection.RootWidget);
        
        var contentClamp = Clamp.New();
        contentClamp.MaximumSize = 1200;
        contentClamp.MarginTop = 24;
        contentClamp.MarginBottom = 48;
        contentClamp.MarginStart = 24;
        contentClamp.MarginEnd = 24;
        contentClamp.Child = bodyBox;
        
        // The vertical box for the entire layout:
        var scrollableBox = Box.New(Orientation.Vertical, 0);
        scrollableBox.Append(_heroBanner.RootWidget);
        scrollableBox.Append(contentClamp);
        
        // The view is scrollable:
        var scrolledWindow = ScrolledWindow.New();
        scrolledWindow.HscrollbarPolicy = PolicyType.Never;
        scrolledWindow.Vexpand = true;
        scrolledWindow.SetChild(scrollableBox);
        
        // Finally, the root widget:
        _toolbarView = ToolbarView.New();
        _toolbarView.TopBarStyle = ToolbarStyle.Flat;
        _toolbarView.ExtendContentToTopEdge = true;
        _toolbarView.AddTopBar(headerBar);
        _toolbarView.Content = scrolledWindow;
        
        LibraryService.Instance.GameStateChanged += HandleGameStateChanged;
        LibraryService.Instance.GamePlayStatsChanged += HandleGamePlayStatsChanged;
        DownloadQueueService.Instance.TaskUpdated += HandleDownloadProgressUpdate;
        
        RootWidget.OnUnrealize += (_, _) =>
        {
            LibraryService.Instance.GameStateChanged -= HandleGameStateChanged;
            LibraryService.Instance.GamePlayStatsChanged -= HandleGamePlayStatsChanged;
            DownloadQueueService.Instance.TaskUpdated -= HandleDownloadProgressUpdate;
        };
    }

    private void HandleGamePlayStatsChanged(long gameId, GamePlayStats gamePlayStats)
    {
        if (_game.Id != gameId)
            return;
        
        GLib.Functions.IdleAdd(0, () =>
        {
            _heroBanner.UpdateGamePlayStats(gamePlayStats);
            return false;
        });
    }
    
    private void HandleDownloadProgressUpdate(DownloadTask downloadTask)
    {
        if (downloadTask.GameId != _game.Id)
            return;
        
        GLib.Functions.IdleAdd(0, () =>
        {
            _heroBanner.UpdateDownloadProgress();
            return false;
        });
    }

    private void HandleGameStateChanged(long gameId, EGameState newState)
    {
        if (_game.Id != gameId)
            return;
        
        GLib.Functions.IdleAdd(0, () =>
        {
            _heroBanner.UpdateGameState(newState);
            return false;
        });
    }

    // Properties:
    public string Identifier => nameof(GameDetailsView);
    public Widget RootWidget => _toolbarView;
}