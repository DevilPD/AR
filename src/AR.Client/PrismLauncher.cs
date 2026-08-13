using System.Diagnostics;

namespace AR.Client;

public sealed class PrismLauncher(string executablePath, string dataRoot)
{
    public string ExecutablePath { get; } = executablePath;
    public string DataRoot { get; } = dataRoot;
    public string InstancesRoot => Path.Combine(DataRoot, "instances");

    public static PrismLauncher Resolve(ClientSettings settings)
    {
        var executable = settings.PrismLauncherPath;
        if (string.IsNullOrWhiteSpace(executable))
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PrismLauncher", "prismlauncher.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PrismLauncher", "prismlauncher.exe")
            };
            executable = candidates.FirstOrDefault(File.Exists);
        }

        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
        {
            throw new FileNotFoundException(
                "Prism Launcher를 찾지 못했습니다. client-settings.json의 prismLauncherPath를 설정하세요.");
        }

        var dataRoot = settings.PrismDataRoot;
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PrismLauncher");
        }

        return new PrismLauncher(Path.GetFullPath(executable), Path.GetFullPath(dataRoot));
    }

    public async Task<string> ImportAsync(string zipPath, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(InstancesRoot);
        var before = FindInstanceIds().ToHashSet(StringComparer.OrdinalIgnoreCase);
        Start(["--import", zipPath]);

        Console.WriteLine("Prism Launcher에서 모드팩 가져오기를 완료하세요. 완료를 기다리는 중입니다...");
        var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var created = FindInstanceIds().Where(id => !before.Contains(id)).ToArray();
            if (created.Length == 1 && File.Exists(Path.Combine(InstancesRoot, created[0], "instance.cfg")))
            {
                return created[0];
            }

            if (created.Length > 1)
            {
                throw new InvalidOperationException("새 인스턴스가 여러 개 생성되어 자동으로 선택할 수 없습니다.");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }

        throw new TimeoutException("10분 안에 Prism 모드팩 가져오기가 완료되지 않았습니다.");
    }

    public void Launch(string instanceId, string serverAddress)
    {
        if (!Directory.Exists(Path.Combine(InstancesRoot, instanceId)))
        {
            throw new DirectoryNotFoundException($"Prism 인스턴스를 찾지 못했습니다: {instanceId}");
        }

        Start(["--launch", instanceId, "--server", serverAddress]);
    }

    private IEnumerable<string> FindInstanceIds() => Directory.Exists(InstancesRoot)
        ? Directory.EnumerateDirectories(InstancesRoot).Select(path => Path.GetFileName(path)!)
        : [];

    private void Start(IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo
        {
            FileName = ExecutablePath,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath)!
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        Process.Start(info)?.Dispose();
    }
}
