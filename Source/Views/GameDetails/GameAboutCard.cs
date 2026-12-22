using Gtk;
using TreasureChest.Source.Dialogs;
using TreasureChest.Source.Helpers;
using TreasureChest.Source.Services.Library;

namespace TreasureChest.Source.Views.GameDetails;

public class GameAboutCard : IView
{
    // Private Members:
    private readonly GameEntry _gameEntry;
    private readonly Box _textCardBox;
    private readonly Label _descriptionLabel;
    private readonly Button _toggleExpandButton;

    private string _fullMarkup = string.Empty;
    private string _collapsedMarkup = string.Empty;
    private bool _isExpanded;

    public GameAboutCard(MainWindow parentWindow, GameEntry gameEntry)
    {
        _gameEntry = gameEntry;

        _descriptionLabel = Label.New(null);
        _descriptionLabel.Wrap = true;
        _descriptionLabel.Xalign = 0;
        _descriptionLabel.Valign = Align.Start;
        _descriptionLabel.UseMarkup = true;
        _descriptionLabel.Selectable = false;

        _descriptionLabel.OnActivateLink += (_, args) =>
        {
            var confirmDialog = new ExternalLinkConfirmationDialog(parentWindow, args.Uri);
            confirmDialog.Present();
            return true;
        };

        _toggleExpandButton = Button.NewWithLabel("Show More");
        _toggleExpandButton.Halign = Align.Center;
        _toggleExpandButton.MarginTop = 8;
        _toggleExpandButton.AddCssClass("flat");
        _toggleExpandButton.AddCssClass("pill");
        _toggleExpandButton.AddCssClass("accent");
        _toggleExpandButton.Visible = false;
        _toggleExpandButton.OnClicked += (_, _) => ToggleExpandedState();

        _textCardBox = Box.New(Orientation.Vertical, 0);
        _textCardBox.AddCssClass("card");
        _textCardBox.Visible = false;

        var cardContentBox = Box.New(Orientation.Vertical, 12);
        cardContentBox.MarginTop = 20;
        cardContentBox.MarginBottom = 20;
        cardContentBox.MarginStart = 24;
        cardContentBox.MarginEnd = 24;

        var aboutHeader = Label.New("<b>About the Game</b>");
        aboutHeader.UseMarkup = true;
        aboutHeader.Xalign = 0;

        cardContentBox.Append(aboutHeader);
        cardContentBox.Append(_descriptionLabel);
        cardContentBox.Append(_toggleExpandButton);

        _textCardBox.Append(cardContentBox);
        
        PopulateGameDescription();
    }

    private void ToggleExpandedState()
    {
        _isExpanded = !_isExpanded;
        ApplyMarkupOrPlainText(_isExpanded ? _fullMarkup : _collapsedMarkup);
        _toggleExpandButton.Label = _isExpanded ? "Show Less" : "Show More";
    }

    private void PopulateGameDescription()
    {
        try
        {
            if (!LibraryService.Instance.TryGetRawGameResponseData(_gameEntry.Id, out var rawGameResponse)) 
                return;

            var description = !string.IsNullOrWhiteSpace(rawGameResponse.Description?.Full)
                ? rawGameResponse.Description.Full
                : !string.IsNullOrWhiteSpace(rawGameResponse.Description?.Lead)
                ? rawGameResponse.Description.Lead
                : "No description provided by GOG.";

            _fullMarkup = GogHtmlMarkupConverter.ConvertGogHtmlToPango(description);
            _collapsedMarkup = GogHtmlMarkupConverter.ClampPangoMarkup(_fullMarkup, maxLines: 5, maxVisibleChars: 420, out var wasTruncated);

            ApplyMarkupOrPlainText(_collapsedMarkup);
            _toggleExpandButton.Visible = wasTruncated;
            _textCardBox.Visible = true;
        }
        catch (Exception)
        {
            // ignored
        }
    }

    private void ApplyMarkupOrPlainText(string pangoMarkup)
    {
        try
        {
            if (Pango.Functions.ParseMarkup(pangoMarkup, -1, 0, out _, out _, out _))
            {
                _descriptionLabel.SetMarkup(pangoMarkup);
                return;
            }
        }
        catch (Exception)
        {
            // ignored
        }

        var plainText = GogHtmlMarkupConverter.AllTags().Replace(pangoMarkup, string.Empty);
        _descriptionLabel.SetText(System.Net.WebUtility.HtmlDecode(plainText));
    }

    public string Identifier => nameof(GameAboutCard);
    public Widget RootWidget => _textCardBox;
}