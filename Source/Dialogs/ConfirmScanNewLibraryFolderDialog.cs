using Adw;
using Gtk;

namespace TreasureChest.Source.Dialogs;

public static class ConfirmScanNewLibraryFolderDialog
{
    public static async Task<bool> ShowAsync(Widget parent, string targetFolder)
    {
        var dialog = Adw.AlertDialog.New(
            heading: "Existing Games Found",
            body: $"The selected folder '{targetFolder}' contains previously installed games. Would you like to scan and import them into your library?"
        );
        
        dialog.AddResponse("skip", "Not Now");
        dialog.AddResponse("scan", "Scan and Import");
        dialog.SetResponseAppearance("scan", ResponseAppearance.Suggested);
        dialog.DefaultResponse = "scan";
        dialog.CloseResponse = "skip";
        
        var tcs = new TaskCompletionSource<bool>();

        dialog.OnResponse += (_, args) => tcs.TrySetResult(args.Response == "scan");
        
        dialog.Present(parent);

        return await tcs.Task;
    }
}