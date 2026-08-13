using System.Net.Http.Json;
using AR.Client;

try
{
    var configPath = Path.Combine(AppContext.BaseDirectory, "client-settings.json");
    var store = new ClientSettingsStore(configPath);
    var settings = await store.LoadAsync();
    var baseUri = new Uri(settings.ServerBaseUrl.TrimEnd('/') + "/");
    using var http = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromMinutes(5) };

    Console.WriteLine("서버 상태를 확인하고 있습니다...");
    var status = await http.GetFromJsonAsync<PublicServerResponse>("api/server")
        ?? throw new InvalidDataException("서버 상태 응답이 비어 있습니다.");
    if (!string.Equals(status.State, "Ready", StringComparison.OrdinalIgnoreCase) || status.Server is null)
    {
        throw new InvalidOperationException($"서버에 아직 접속할 수 없습니다. 현재 상태: {status.State}");
    }

    var pack = await http.GetFromJsonAsync<ModpackDownload>("api/client/modpack")
        ?? throw new InvalidDataException("모드팩 다운로드 응답이 비어 있습니다.");
    var prism = PrismLauncher.Resolve(settings);
    var instanceId = settings.InstanceId;

    if (settings.InstalledCurseForgeFileId != pack.FileId
        || string.IsNullOrWhiteSpace(instanceId)
        || !Directory.Exists(Path.Combine(prism.InstancesRoot, instanceId)))
    {
        var cacheRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AR", "cache");
        Directory.CreateDirectory(cacheRoot);
        var zipPath = Path.Combine(cacheRoot, $"curseforge-{pack.ProjectId}-{pack.FileId}.zip");
        if (!File.Exists(zipPath))
        {
            Console.WriteLine("지정된 CurseForge 모드팩을 다운로드하고 있습니다...");
            await using var source = await http.GetStreamAsync(pack.DownloadUrl);
            await using var target = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await source.CopyToAsync(target);
        }

        instanceId = await prism.ImportAsync(zipPath, CancellationToken.None);
        settings = settings with { InstanceId = instanceId, InstalledCurseForgeFileId = pack.FileId };
        await store.SaveAsync(settings);
    }

    var address = $"{status.Server.PublicAddress}:{status.Server.Port}";
    Console.WriteLine($"{status.Server.DisplayName}에 접속합니다: {address}");
    prism.Launch(instanceId!, address);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"AR 실행 실패: {exception.Message}");
    return 1;
}
