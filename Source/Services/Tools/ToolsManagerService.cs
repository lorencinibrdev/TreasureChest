using TreasureChest.Source.Services.Downloads;

namespace TreasureChest.Source.Services.Tools;

public static class ToolsManagerService
{
    public static async Task<string> GetToolExecutablePathAsync(EToolType toolType)
    {
        var binaryName = GetBinaryName(toolType);
        
        await Console.Out.WriteLineAsync($"[INFO] - Checking for requested tool: '{binaryName}'...");

        // First, we try to find on the system path:
        var foundToolPath = FindBinaryInSystemPath(binaryName);
        
        if (!string.IsNullOrWhiteSpace(foundToolPath))
        {
            await Console.Out.WriteLineAsync($"[INFO] - Tool {toolType.ToString()} found in system path (native): {foundToolPath}");
            return foundToolPath;
        }
        
        // Next, we fall back to a local version:
        var baseToolsDirPath = Path.Combine(SettingsService.DataDirectory, "helpers", toolType.ToString().ToLowerInvariant());
        foundToolPath = FindBinaryInDownloadedFolderPath(binaryName, baseToolsDirPath);

        if (!string.IsNullOrWhiteSpace(foundToolPath))
        {
            await Console.Out.WriteLineAsync($"[INFO] - Tool {toolType.ToString()} found in local path (local): {foundToolPath}");
            return foundToolPath;
        }
        
        // Finally, we see if we have a download URL:
        var downloadUrl = GetToolDownloadUrl(toolType);

        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            await Console.Out.WriteLineAsync($"[ERROR] - The requested tool '{toolType.ToString()}' is not available, and cannot be downloaded.");
            return string.Empty;
        }
        
        // Got a URL, trying to download:
        foundToolPath = await DownloadQueueService.Instance.DownloadFileAsync(downloadUrl, baseToolsDirPath);

        if (string.IsNullOrWhiteSpace(foundToolPath))
        {
            await Console.Out.WriteLineAsync($"[ERROR] - The requested tool '{toolType.ToString()}' is not available, and cannot be downloaded.");
            return string.Empty;
        }
        
        // Found and downloaded:
        await Console.Out.WriteLineAsync($"[INFO] - Tool {toolType.ToString()} downloaded and saved in local path (local): {foundToolPath}");
        return foundToolPath;
    }
    
    public static string? FindBinaryInSystemPath(string binaryName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");

        if (string.IsNullOrWhiteSpace(pathEnv))
            return null;

        var searchDirectories = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        
        return searchDirectories.Select(directory => Path.Combine(directory, binaryName)).FirstOrDefault(File.Exists);
    }
    
    public static string FindBinaryInDownloadedFolderPath(string binaryName, string targetDir)
    {
        if (!Directory.Exists(targetDir) || string.IsNullOrWhiteSpace(binaryName))
            return null;
        
        var files = Directory.GetFiles(targetDir, $"{binaryName}", SearchOption.AllDirectories);
        return files.FirstOrDefault(File.Exists) ?? string.Empty;
    }

    private static string GetToolDownloadUrl(EToolType toolType)
    {
        switch (toolType)
        {
            case EToolType.Umu:
                return "https://github.com/Open-Wine-Components/umu-launcher/releases/download/1.4.4/umu-launcher-1.4.4-zipapp.tar";
            case EToolType.InnoExtract:
                return "https://github.com/dscharrer/innoextract/releases/download/1.9/innoextract-1.9-linux.tar.xz";
            case EToolType.Unzip:
            case EToolType.Python3:
            default:
                return string.Empty;
        }
    }
    
    private static string GetBinaryName(EToolType toolType)
    {
        return toolType switch
        {
            EToolType.Umu => "umu_run",
            EToolType.InnoExtract => "innoextract",
            EToolType.Unzip => "unzip",
            EToolType.Python3 => "python3",
            _ => throw new ArgumentOutOfRangeException(nameof(toolType), toolType, null)
        };
    }
}