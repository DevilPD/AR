using System.Text.Json;

namespace AR.Server.Core;

public sealed class ServerProfileStore(string dataRoot)
{
    private readonly string _dataRoot = Path.GetFullPath(dataRoot);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<ServerProfile?> LoadAsync(CancellationToken cancellationToken = default)
    {
        var serversRoot = Path.Combine(_dataRoot, "servers");
        if (!Directory.Exists(serversRoot))
        {
            return null;
        }

        var profilePath = Directory.EnumerateFiles(serversRoot, "ar-server.json", SearchOption.AllDirectories).SingleOrDefault();
        if (profilePath is null)
        {
            return null;
        }

        await using var stream = File.OpenRead(profilePath);
        return await JsonSerializer.DeserializeAsync<ServerProfile>(stream, Options, cancellationToken);
    }
}
