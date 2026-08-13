using System.Text.Json.Serialization;

namespace AR.Client;

public sealed record ClientSettings(
    string ServerBaseUrl,
    string? PrismLauncherPath = null,
    string? PrismDataRoot = null,
    string? InstanceId = null,
    int? InstalledCurseForgeFileId = null);

public sealed record PublicServerResponse(
    string State,
    DateTimeOffset UpdatedAt,
    string? Error,
    PublicServer? Server);

public sealed record PublicServer(
    string Id,
    string DisplayName,
    string PublicAddress,
    int Port,
    CurseForgePack CurseForge);

public sealed record CurseForgePack(int ProjectId, int FileId);

public sealed record ModpackDownload(
    int ProjectId,
    int FileId,
    [property: JsonPropertyName("downloadUrl")] string DownloadUrl);
