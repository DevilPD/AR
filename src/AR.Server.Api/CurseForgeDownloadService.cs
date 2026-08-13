using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace AR.Server.Api;

public sealed class CurseForgeDownloadService(HttpClient httpClient, IConfiguration configuration)
{
    public async Task<string> GetDownloadUrlAsync(int projectId, int fileId, CancellationToken cancellationToken)
    {
        var apiKey = configuration["AR:CurseForgeApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            apiKey = Environment.GetEnvironmentVariable("AR_CURSEFORGE_API_KEY");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "서버에 AR:CurseForgeApiKey 또는 AR_CURSEFORGE_API_KEY를 설정해야 합니다.");
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"v1/mods/{projectId}/files/{fileId}/download-url");
        request.Headers.Add("x-api-key", apiKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<DownloadUrlResponse>(cancellationToken);
        if (string.IsNullOrWhiteSpace(payload?.Data))
        {
            throw new InvalidOperationException(
                "이 모드팩 파일은 CurseForge에서 서드파티 다운로드를 허용하지 않습니다.");
        }

        return payload.Data;
    }

    private sealed record DownloadUrlResponse([property: JsonPropertyName("data")] string? Data);
}
