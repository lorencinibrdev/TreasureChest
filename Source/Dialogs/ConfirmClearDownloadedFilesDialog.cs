using Adw;
using Gtk;
using TreasureChest.Source.Services.Library;
using AlertDialog = Adw.AlertDialog;

namespace TreasureChest.Source.Dialogs;

public static class ConfirmClearDownloadedFilesDialog
{
    public static Task<bool> ShowAsync(Widget parent, GameEntry gameEntry)
    {
        var extraBox = Box.New(Orientation.Vertical, 12);
        extraBox.MarginTop = 12;
        extraBox.MarginBottom = 12;
        
        var titleLabel = Label.New(gameEntry.Title);
        titleLabel.AddCssClass("title-4");

        var warningLabel = Label.New(I18n._($"This will delete all downloaded files for this game!"));
        warningLabel.Wrap = true;
        warningLabel.Justify = Justification.Center;
        warningLabel.AddCssClass("warning");
        
        extraBox.Append(titleLabel);
        extraBox.Append(warningLabel);
        
        var dialog = AlertDialog.New(
            heading: I18n._("Clear Downloaded Installer Data?"),
            body: I18n._("Are you sure you want to completely delete the downloaded installers for the game?"));

        dialog.ExtraChild = extraBox;
        
        dialog.AddResponse("cancel", I18n._("Cancel"));
        dialog.AddResponse("clear", I18n._("Clear"));
        
        dialog.SetResponseAppearance("clear", ResponseAppearance.Destructive);
        dialog.SetDefaultResponse("cancel");
        dialog.SetCloseResponse("cancel");

        var tcs = new TaskCompletionSource<bool>();

        dialog.OnResponse += (_, args) => tcs.TrySetResult(args.Response == "clear");
        
        dialog.Present(parent);

        return tcs.Task;
    }
}