using System.Text.Json;

namespace AR.Client;

public sealed class ClientSettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public async Task<ClientSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(Path))
        {
            var initial = new ClientSettings("http://localhost:5080");
            await SaveAsync(initial, cancellationToken);
            throw new InvalidOperationException($"설정 파일을 생성했습니다. 서버 주소를 입력한 뒤 다시 실행하세요: {Path}");
        }

        await using var stream = File.OpenRead(Path);
        return await JsonSerializer.DeserializeAsync<ClientSettings>(stream, Options, cancellationToken)
            ?? throw new InvalidDataException("클라이언트 설정 파일을 읽을 수 없습니다.");
    }

    public async Task SaveAsync(ClientSettings settings, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        await File.WriteAllTextAsync(Path, JsonSerializer.Serialize(settings, Options), cancellationToken);
    }
}
