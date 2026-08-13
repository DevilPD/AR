using System.IO.Compression;
using AR.Client;
using AR.Server.Core;

var tests = new (string Name, Func<Task> Run)[]
{
    ("준비 완료 로그를 감지한다", ReadyLogIsDetected),
    ("일반 ZIP을 안전하게 푼다", SafeZipIsExtracted),
    ("ZIP 경로 탈출을 차단한다", ZipTraversalIsRejected),
    ("run.bat을 우선 실행 파일로 선택한다", RunBatchIsPreferred),
    ("server.jar 실행 인자에 메모리를 반영한다", ServerJarGetsMemoryArguments),
    ("서버팩을 설치하고 프로필과 EULA를 저장한다", ServerPackIsInstalled),
    ("클라이언트 설정을 저장하고 다시 읽는다", ClientSettingsRoundTrip)
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} tests passed");
return failures == 0 ? 0 : 1;

static Task ReadyLogIsDetected()
{
    Assert(ServerReadinessDetector.IsReadyLine("[Server thread/INFO]: Done (12.345s)! For help, type help"));
    Assert(!ServerReadinessDetector.IsReadyLine("Preparing spawn area: 99%"));
    return Task.CompletedTask;
}

static async Task SafeZipIsExtracted()
{
    using var temp = new TempDirectory();
    var zip = Path.Combine(temp.Path, "pack.zip");
    CreateZip(zip, ("server/server.jar", "jar"), ("server/config/test.txt", "ok"));
    var output = Path.Combine(temp.Path, "output");
    Directory.CreateDirectory(output);

    await ServerPackInstaller.ExtractSafelyAsync(zip, output);
    Assert(File.ReadAllText(Path.Combine(output, "server", "config", "test.txt")) == "ok");
}

static async Task ZipTraversalIsRejected()
{
    using var temp = new TempDirectory();
    var zip = Path.Combine(temp.Path, "bad.zip");
    CreateZip(zip, ("../escaped.txt", "bad"));
    var output = Path.Combine(temp.Path, "output");
    Directory.CreateDirectory(output);

    await AssertThrows<InvalidDataException>(() => ServerPackInstaller.ExtractSafelyAsync(zip, output));
    Assert(!File.Exists(Path.Combine(temp.Path, "escaped.txt")));
}

static Task RunBatchIsPreferred()
{
    using var temp = new TempDirectory();
    File.WriteAllText(Path.Combine(temp.Path, "start.bat"), "echo start");
    File.WriteAllText(Path.Combine(temp.Path, "run.bat"), "echo run");
    File.WriteAllText(Path.Combine(temp.Path, "server.jar"), "jar");

    var launch = ServerPackInstaller.DetectLaunchSpec(temp.Path, "java", 1024, 4096);
    Assert(launch.FileName == "cmd.exe");
    Assert(launch.Arguments.Last() == "run.bat");
    return Task.CompletedTask;
}

static Task ServerJarGetsMemoryArguments()
{
    using var temp = new TempDirectory();
    File.WriteAllText(Path.Combine(temp.Path, "server.jar"), "jar");

    var launch = ServerPackInstaller.DetectLaunchSpec(temp.Path, "C:\\Java\\java.exe", 2048, 8192);
    Assert(launch.FileName == "C:\\Java\\java.exe");
    Assert(launch.Arguments.SequenceEqual(["-Xms2048M", "-Xmx8192M", "-jar", "server.jar", "nogui"]));
    return Task.CompletedTask;
}

static async Task ServerPackIsInstalled()
{
    using var temp = new TempDirectory();
    var zip = Path.Combine(temp.Path, "pack.zip");
    CreateZip(zip, ("pack/server.jar", "jar"), ("pack/server.properties", "motd=AR"));
    var installer = new ServerPackInstaller(Path.Combine(temp.Path, "data"));

    var profile = await installer.InstallAsync(new InstallServerRequest(
        zip, "friends-server", "친구 서버", "example.com", 25565, 123, 456, true));

    Assert(profile.Id == "friends-server");
    Assert(profile.ClientPack == new AR.Server.Core.CurseForgePack(123, 456));
    Assert(File.ReadAllText(Path.Combine(profile.InstallDirectory, "eula.txt")).Contains("eula=true"));
    Assert(File.Exists(Path.Combine(temp.Path, "data", "servers", "friends-server", "ar-server.json")));
}

static async Task ClientSettingsRoundTrip()
{
    using var temp = new TempDirectory();
    var path = Path.Combine(temp.Path, "client-settings.json");
    var store = new ClientSettingsStore(path);
    var expected = new ClientSettings("https://ar.example", "C:\\Prism\\prismlauncher.exe",
        "C:\\PrismData", "friends-pack", 987654);

    await store.SaveAsync(expected);
    var actual = await store.LoadAsync();
    Assert(actual == expected);
}

static void CreateZip(string path, params (string Name, string Content)[] files)
{
    using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var file in files)
    {
        var entry = archive.CreateEntry(file.Name);
        using var writer = new StreamWriter(entry.Open());
        writer.Write(file.Content);
    }
}

static async Task AssertThrows<T>(Func<Task> action) where T : Exception
{
    try
    {
        await action();
    }
    catch (T)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static void Assert(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Assertion failed.");
    }
}

sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ar-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
