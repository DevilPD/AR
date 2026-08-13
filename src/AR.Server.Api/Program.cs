using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using AR.Server.Core;
using AR.Server.Api;

var builder = WebApplication.CreateBuilder(args);

var dataRootSetting = builder.Configuration["AR:DataRoot"] ?? "data";
var dataRoot = Path.IsPathRooted(dataRootSetting)
    ? dataRootSetting
    : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, dataRootSetting));
var configuredAdminToken = builder.Configuration["AR:AdminToken"];
var adminToken = !string.IsNullOrWhiteSpace(configuredAdminToken)
    ? configuredAdminToken
    : Environment.GetEnvironmentVariable("AR_ADMIN_TOKEN") ?? string.Empty;

if (adminToken.Length < 16)
{
    throw new InvalidOperationException(
        "AR:AdminToken 또는 AR_ADMIN_TOKEN에 16자 이상의 관리자 토큰을 설정하세요.");
}

builder.Services.AddSingleton(new ServerPackInstaller(dataRoot));
builder.Services.AddSingleton(new ServerProfileStore(dataRoot));
builder.Services.AddSingleton<ServerRuntime>();
builder.Services.AddHttpClient<CurseForgeDownloadService>(client =>
{
    client.BaseAddress = new Uri("https://api.curseforge.com/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
var runtime = app.Services.GetRequiredService<ServerRuntime>();
var storedProfile = await app.Services.GetRequiredService<ServerProfileStore>().LoadAsync();
if (storedProfile is not null)
{
    runtime.SetProfile(storedProfile);
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "ar-server", version = "0.1.0" }));

// 친구 런처가 인증 없이 읽는 공개 정보입니다. 관리자 토큰과 로컬 경로는 반환하지 않습니다.
app.MapGet("/api/server", (ServerRuntime server) =>
{
    var snapshot = server.Snapshot();
    return Results.Ok(new
    {
        state = snapshot.State.ToString(),
        updatedAt = snapshot.UpdatedAt,
        error = snapshot.Error,
        server = snapshot.Profile is null ? null : new
        {
            snapshot.Profile.Id,
            snapshot.Profile.DisplayName,
            snapshot.Profile.PublicAddress,
            snapshot.Profile.Port,
            curseForge = snapshot.Profile.ClientPack
        }
    });
});

app.MapGet("/api/client/modpack", async (
    ServerRuntime server,
    CurseForgeDownloadService curseForge,
    CancellationToken cancellationToken) =>
{
    var snapshot = server.Snapshot();
    if (snapshot.Profile is null)
    {
        return Results.NotFound(new { error = "설치된 서버가 없습니다." });
    }

    try
    {
        var pack = snapshot.Profile.ClientPack;
        var downloadUrl = await curseForge.GetDownloadUrlAsync(pack.ProjectId, pack.FileId, cancellationToken);
        return Results.Ok(new { pack.ProjectId, pack.FileId, downloadUrl });
    }
    catch (InvalidOperationException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (HttpRequestException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
    }
});

var admin = app.MapGroup("/api/admin").AddEndpointFilter(async (context, next) =>
{
    var supplied = context.HttpContext.Request.Headers["X-AR-Admin-Token"].ToString();
    var valid = supplied.Length == adminToken.Length
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(adminToken));
    return valid ? await next(context) : Results.Unauthorized();
});

admin.MapGet("/server", (ServerRuntime server) => Results.Ok(server.Snapshot()));

admin.MapPost("/server/install", async (
    InstallServerRequest request,
    ServerPackInstaller installer,
    ServerRuntime server,
    CancellationToken cancellationToken) =>
{
    try
    {
        var profile = await installer.InstallAsync(request, cancellationToken);
        server.SetProfile(profile);
        return Results.Created("/api/admin/server", server.Snapshot());
    }
    catch (Exception exception) when (exception is ArgumentException or IOException or InvalidDataException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

admin.MapPost("/server/start", async (ServerRuntime server, CancellationToken cancellationToken) =>
{
    try
    {
        await server.StartAsync(cancellationToken);
        return Results.Accepted("/api/admin/server", server.Snapshot());
    }
    catch (InvalidOperationException exception)
    {
        return Results.Conflict(new { error = exception.Message });
    }
});

admin.MapPost("/server/stop", async (ServerRuntime server, CancellationToken cancellationToken) =>
{
    await server.StopAsync(cancellationToken);
    return Results.Ok(server.Snapshot());
});

app.Lifetime.ApplicationStopping.Register(() => runtime.StopAsync().GetAwaiter().GetResult());
await app.RunAsync();
