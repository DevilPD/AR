using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AR.Server.Core;

public sealed partial class ServerPackInstaller(string dataRoot)
{
    private readonly string _dataRoot = Path.GetFullPath(dataRoot);

    public async Task<ServerProfile> InstallAsync(
        InstallServerRequest request,
        CancellationToken cancellationToken = default)
    {
        Validate(request);

        var zipPath = Path.GetFullPath(request.ZipPath);
        if (!File.Exists(zipPath))
        {
            throw new FileNotFoundException("서버팩 ZIP 파일을 찾을 수 없습니다.", zipPath);
        }

        var serversRoot = Path.Combine(_dataRoot, "servers");
        Directory.CreateDirectory(serversRoot);
        var installDirectory = Path.Combine(serversRoot, request.Id);

        if (Directory.EnumerateFiles(serversRoot, "ar-server.json", SearchOption.AllDirectories).Any())
        {
            throw new InvalidOperationException("MVP에서는 서버 한 개만 관리할 수 있습니다.");
        }

        if (Directory.Exists(installDirectory) && Directory.EnumerateFileSystemEntries(installDirectory).Any())
        {
            throw new InvalidOperationException($"서버 '{request.Id}'가 이미 설치되어 있습니다.");
        }

        Directory.CreateDirectory(installDirectory);
        try
        {
            await ExtractSafelyAsync(zipPath, installDirectory, cancellationToken);
            var contentRoot = CollapseSingleTopLevelDirectory(installDirectory);
            var launch = DetectLaunchSpec(contentRoot, request.JavaPath, request.MinimumMemoryMb, request.MaximumMemoryMb);

            if (request.EulaAccepted)
            {
                await File.WriteAllTextAsync(
                    Path.Combine(contentRoot, "eula.txt"),
                    "# Accepted by the server administrator through AR.\neula=true\n",
                    new UTF8Encoding(false),
                    cancellationToken);
            }

            var profile = new ServerProfile(
                request.Id,
                request.DisplayName,
                contentRoot,
                request.PublicAddress,
                request.Port,
                new CurseForgePack(request.CurseForgeProjectId, request.CurseForgeFileId),
                launch,
                request.EulaAccepted,
                request.MinimumMemoryMb,
                request.MaximumMemoryMb);

            await File.WriteAllTextAsync(
                Path.Combine(installDirectory, "ar-server.json"),
                JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }),
                cancellationToken);

            return profile;
        }
        catch
        {
            if (Directory.Exists(installDirectory))
            {
                Directory.Delete(installDirectory, recursive: true);
            }

            throw;
        }
    }

    public static async Task ExtractSafelyAsync(
        string zipPath,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        var destinationRoot = Path.GetFullPath(destinationDirectory) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var targetPath = Path.GetFullPath(Path.Combine(destinationRoot, entry.FullName));
            if (!targetPath.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"서버팩에 허용되지 않은 경로가 있습니다: {entry.FullName}");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            await using var source = entry.Open();
            await using var target = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await source.CopyToAsync(target, cancellationToken);
        }
    }

    public static LaunchSpec DetectLaunchSpec(string directory, string javaPath, int minimumMemoryMb, int maximumMemoryMb)
    {
        var batchFile = Directory
            .EnumerateFiles(directory, "*.bat", SearchOption.TopDirectoryOnly)
            .OrderBy(BatchPriority)
            .FirstOrDefault();

        if (batchFile is not null)
        {
            return new LaunchSpec("cmd.exe", ["/d", "/s", "/c", Path.GetFileName(batchFile)]);
        }

        var jarFile = Directory
            .EnumerateFiles(directory, "*.jar", SearchOption.TopDirectoryOnly)
            .Where(IsLaunchableServerJar)
            .OrderBy(JarPriority)
            .FirstOrDefault();

        if (jarFile is null)
        {
            throw new InvalidDataException("실행할 .bat 또는 서버 .jar 파일을 찾지 못했습니다.");
        }

        return new LaunchSpec(javaPath,
        [
            $"-Xms{minimumMemoryMb}M",
            $"-Xmx{maximumMemoryMb}M",
            "-jar",
            Path.GetFileName(jarFile),
            "nogui"
        ]);
    }

    private static string CollapseSingleTopLevelDirectory(string installDirectory)
    {
        var files = Directory.EnumerateFiles(installDirectory).ToArray();
        var directories = Directory.EnumerateDirectories(installDirectory).ToArray();
        return files.Length == 0 && directories.Length == 1 ? directories[0] : installDirectory;
    }

    private static int BatchPriority(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("run.bat", StringComparison.OrdinalIgnoreCase) ? 0
            : name.Equals("start.bat", StringComparison.OrdinalIgnoreCase) ? 1
            : 2;
    }

    private static int JarPriority(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("server.jar", StringComparison.OrdinalIgnoreCase) ? 0
            : ServerJarPattern().IsMatch(name) ? 1
            : name.Contains("fabric", StringComparison.OrdinalIgnoreCase) ? 2
            : name.Contains("forge", StringComparison.OrdinalIgnoreCase) ? 3
            : 10;
    }

    private static bool IsLaunchableServerJar(string path)
    {
        var name = Path.GetFileName(path);
        return ServerJarPattern().IsMatch(name)
            || name.Contains("fabric-server", StringComparison.OrdinalIgnoreCase)
            || name.Contains("forge", StringComparison.OrdinalIgnoreCase)
            || name.Contains("neoforge", StringComparison.OrdinalIgnoreCase);
    }

    private static void Validate(InstallServerRequest request)
    {
        if (!ServerIdPattern().IsMatch(request.Id))
        {
            throw new ArgumentException("서버 ID는 영문 소문자, 숫자, 하이픈만 사용할 수 있습니다.");
        }

        if (string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrWhiteSpace(request.PublicAddress))
        {
            throw new ArgumentException("서버 이름과 공개 주소가 필요합니다.");
        }

        if (request.Port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "포트 범위가 올바르지 않습니다.");
        }

        if (request.CurseForgeProjectId <= 0 || request.CurseForgeFileId <= 0)
        {
            throw new ArgumentException("CurseForge projectId와 fileId가 필요합니다.");
        }

        if (request.MinimumMemoryMb < 512 || request.MaximumMemoryMb < request.MinimumMemoryMb)
        {
            throw new ArgumentException("메모리 설정이 올바르지 않습니다.");
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServerIdPattern();

    [GeneratedRegex("^(server|minecraft_server)([-_.].*)?\\.jar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ServerJarPattern();
}
