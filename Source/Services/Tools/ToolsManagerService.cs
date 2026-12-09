using System.Diagnostics;
using System.IO.Compression;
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
        var downloadedFilePath = await DownloadQueueService.Instance.DownloadFileAsync(downloadUrl, baseToolsDirPath);

        if (string.IsNullOrWhiteSpace(downloadedFilePath))
        {
            await Console.Out.WriteLineAsync($"[ERROR] - The requested tool '{toolType.ToString()}' is not available, and cannot be downloaded.");
            return string.Empty;
        }
        
        // Checking if the tool needs extraction:
        if (IsArchive(downloadedFilePath))
        {
            await Console.Out.WriteLineAsync($"[INFO] - Extracting tool archive: {downloadedFilePath}");
            var extracted = await ExtractArchiveAsync(downloadedFilePath, baseToolsDirPath);
            File.Delete(downloadedFilePath);

            if (!extracted)
            {
                await Console.Out.WriteLineAsync($"[ERROR] - Failed to extract tool archive: {downloadedFilePath}");
                return string.Empty;
            }
        }

        foundToolPath = FindBinaryInDownloadedFolderPath(binaryName, baseToolsDirPath);
        
        if (string.IsNullOrWhiteSpace(foundToolPath))
        {
            await Console.Out.WriteLineAsync($"[ERROR] - Executable '{binaryName}' was not found after extracting '{toolType}'.");
            return string.Empty;
        }
        
        EnsureExecutablePermissions(foundToolPath);
        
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
    
    public static string? FindBinaryInDownloadedFolderPath(string binaryName, string targetDir)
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

    private static bool IsArchive(string filePath)
    {
        return filePath.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase)
               || filePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
               || filePath.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)
               || filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
               || filePath.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase)
               || filePath.EndsWith(".tar.gz.bz", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> ExtractArchiveAsync(string archivePath, string destinationDir)
    {
        if (!File.Exists(archivePath))
            return false;
        
        Directory.CreateDirectory(destinationDir);
        
        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await ZipFile.ExtractToDirectoryAsync(archivePath, destinationDir, overwriteFiles: true);
            return true;
        }

        var startInfo = new ProcessStartInfo()
        {
            FileName = "tar",
            ArgumentList = { "-xf", archivePath, "-C", destinationDir },
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo);

        if (process is null)
            return false;

        var stdErr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode == 0) 
            return true;
        
        await Console.Out.WriteLineAsync($"[ERROR] - 'tar' executable exited with code {process.ExitCode}: {stdErr}");
        return false;
    }

    private static void EnsureExecutablePermissions(string filePath)
    {
        if (!File.Exists(filePath) || OperatingSystem.IsWindows())
            return;

        var mode = File.GetUnixFileMode(filePath);
        File.SetUnixFileMode(filePath, mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
    }
}