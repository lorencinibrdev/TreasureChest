using System.Diagnostics;
using TreasureChest.Source.Services.Downloads;
using TreasureChest.Source.Services.Tools;
using File = System.IO.File;

namespace TreasureChest.Source.Services.Runners;

public class RunnerManagerService
{
    private RunnerManagerService() { }

    public static RunnerInfo GetRunnerInformation(ERunnerType runnerType)
    {
        Console.Out.WriteLine($"[INFO] - Checking runner {runnerType.ToString()}...");
        
        var binaryName = GetBinaryName(runnerType);
        
        if (SettingsService.Instance.PreferSystemRunners)
        {
            Console.Out.WriteLine($"[INFO] - Trying to find system-installed '{binaryName}' first...");
            
            var systemPath = ToolsManagerService.FindBinaryInSystemPath(binaryName);
        
            if (!string.IsNullOrWhiteSpace(systemPath))
            {
                Console.Out.WriteLine($"[INFO] - Runner {runnerType.ToString()} found in system path (native): {systemPath}");
            
                return new RunnerInfo
                {
                    Type = runnerType,
                    Name = runnerType.ToString(),
                    ExecutablePath = systemPath,
                    IsSystemInstalled = true
                };
            }

            Console.Out.WriteLine("[WARN] - Could not find the requested runner in system PATH. Falling back to downloaded version...");
        }

        var baseRuntimeDir = Path.Combine(SettingsService.Instance.RuntimesFolder, runnerType.ToString().ToLowerInvariant());
        var binaryPath = ToolsManagerService.FindBinaryInDownloadedFolderPath(binaryName, baseRuntimeDir);

        Console.Out.WriteLine(!string.IsNullOrWhiteSpace(binaryPath)
            ? $"[INFO] - Runner {runnerType.ToString()} found in local path (local): {binaryPath}"
            : $"[INFO] - Runner {runnerType.ToString()} not present in system or local paths. Download may be necessary.");

        return new RunnerInfo
        {
            Type = runnerType,
            Name = runnerType.ToString(),
            ExecutablePath = binaryPath,
            IsSystemInstalled = false,
            LibraryPathOverride = PopulateLibraryOverrideVariable(binaryPath)
        };
    }

    public static async Task<bool> InstallRunnerAsync(ERunnerType runnerType, string downloadUrl)
    {
        await Console.Out.WriteLineAsync($"[INFO] - Installing runner {runnerType.ToString()}...");
        
        var temporaryPath = Path.Join(Path.GetTempPath(), SettingsService.ApplicationId);
        
        // First, we download the runner archive:
        var downloadedFile = await DownloadQueueService.Instance.DownloadFileAsync(downloadUrl, temporaryPath);

        if (string.IsNullOrWhiteSpace(downloadedFile) || !File.Exists(downloadedFile))
            return false;
        
        // Now, we extract and install it on the target folder:
        var targetDir = Path.Combine(SettingsService.Instance.RuntimesFolder, runnerType.ToString().ToLowerInvariant());

        try
        {
            return await ExtractDownloadedRunnerAsync(downloadedFile, targetDir);
        }
        finally
        {
            if (File.Exists(downloadedFile))
            {
                File.Delete(downloadedFile);
            }   
        }
    }

    private static async Task<bool> ExtractDownloadedRunnerAsync(string filePath, string targetDir)
    {
        await Console.Out.WriteLineAsync($"[INFO] - Extracting and installing runner from file: {filePath}");
        await Console.Out.WriteLineAsync($"[INFO] - Install path: {targetDir}");

        if (Directory.Exists(targetDir))
        {
            Directory.Delete(targetDir, true);
        }
        
        Directory.CreateDirectory(targetDir);
        
        if (!File.Exists(filePath))
            return false;
        
        try
        {
            var fileDirectory = Path.GetDirectoryName(filePath);
            var fileName = Path.GetFileName(filePath);
            
            if (string.IsNullOrWhiteSpace(fileDirectory) || string.IsNullOrWhiteSpace(fileName))
                return false;
            
            string programName;
            string arguments;
            
            // If we downloaded a .deb file, we need to extract the binary from it. Otherwise, we can simply
            if (Path.GetExtension(filePath) == ".deb")
            {
                programName = "bash";
                arguments = $"-c \"cd '{targetDir}' && ar x {filePath} && tar -xf data.tar.* --strip-components=2 && rm -f debian-binary control.tar.* data.tar.*\"";
            }
            else
            {
                programName = "tar";
                arguments = $"-xf \"{filePath}\" -C \"{targetDir}\" --strip-components=1";
            }

            if (string.IsNullOrWhiteSpace(programName) || string.IsNullOrWhiteSpace(arguments))
                return false;
            
            var psi = new ProcessStartInfo
            {
                FileName = programName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            
            using var process = Process.Start(psi);

            if (process is null)
                return false;

            await process.WaitForExitAsync();

            if (process.ExitCode == 0)
            {
                await Console.Out.WriteLineAsync("[INFO] - Runner installed successfully!");
            }
            
            return process.ExitCode == 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] - Failed to extract the downloaded runner: {e.Message}]");
            return false;
        }
    }

    private static string GetBinaryName(ERunnerType runnerType)
    {
        return runnerType switch
        {
            ERunnerType.DosBox => "dosbox",
            ERunnerType.ScummVm => "scummvm",
            ERunnerType.Wine => "wine",
            ERunnerType.Proton => "proton",
            _ => string.Empty
        };
    }
    
    public static string GetDownloadUrlForRunner(ERunnerType runnerType)
    {
        const string baseUrl = "https://github.com/lorencinibrdev/TreasureChest/releases/download/runtimes-v1";
        
        return runnerType switch
        {
            ERunnerType.DosBox => $"{baseUrl}/dosbox-staging-linux-x86_64-v0.83.0.tar.xz",
            ERunnerType.ScummVm => $"{baseUrl}/scummvm-2026.4.0-x86_64-linux.tar.xz",
            ERunnerType.Wine => "https://github.com/Kron4ek/Wine-Builds/releases/download/11.21/wine-11.21-staging-amd64-wow64.tar.xz",
            _ => string.Empty
        };
    }

    private static string PopulateLibraryOverrideVariable(string runnerExecutablePath)
    {
        if (string.IsNullOrWhiteSpace(runnerExecutablePath))
            return string.Empty;
        
        var binaryDir = Path.GetDirectoryName(runnerExecutablePath);

        if (string.IsNullOrWhiteSpace(binaryDir))
            return string.Empty;

        var rootDir = Path.GetFileName(binaryDir).Equals("bin", StringComparison.OrdinalIgnoreCase)
            ? Directory.GetParent(binaryDir)?.FullName ?? binaryDir
            : binaryDir;
        
        var libDirs = new[]
        {
            Path.Combine(rootDir, "lib"),
            Path.Combine(rootDir, "lib64")
        }.Where(Directory.Exists).ToList();

        if (libDirs.Count == 0)
            return string.Empty;
        
        var existingPath = Environment.GetEnvironmentVariable("LD_LIBRARY_PATH");

        if (!string.IsNullOrWhiteSpace(existingPath))
        {
            libDirs.Add(existingPath);
        }
        
        return string.Join(":", libDirs);
    }
    
    // Properties:
    public static RunnerManagerService Instance { get; } = new();
}