namespace AR.Server.Core;

public enum ServerLifecycleState
{
    NotInstalled,
    Stopped,
    Starting,
    Ready,
    Stopping,
    Failed
}

public sealed record CurseForgePack(int ProjectId, int FileId);

public sealed record LaunchSpec(string FileName, IReadOnlyList<string> Arguments);

public sealed record ServerProfile(
    string Id,
    string DisplayName,
    string InstallDirectory,
    string PublicAddress,
    int Port,
    CurseForgePack ClientPack,
    LaunchSpec Launch,
    bool EulaAccepted,
    int MinimumMemoryMb,
    int MaximumMemoryMb);

public sealed record ServerSnapshot(
    ServerLifecycleState State,
    ServerProfile? Profile,
    int? ProcessId,
    DateTimeOffset UpdatedAt,
    string? Error,
    IReadOnlyList<string> RecentLogLines);

public sealed record InstallServerRequest(
    string ZipPath,
    string Id,
    string DisplayName,
    string PublicAddress,
    int Port,
    int CurseForgeProjectId,
    int CurseForgeFileId,
    bool EulaAccepted,
    int MinimumMemoryMb = 2048,
    int MaximumMemoryMb = 6144,
    string JavaPath = "java");
