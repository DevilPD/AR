using System.Diagnostics;
using System.Net.Sockets;

namespace AR.Server.Core;

public sealed class ServerRuntime : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Queue<string> _recentLines = new();
    private Process? _process;
    private ServerProfile? _profile;
    private ServerLifecycleState _state = ServerLifecycleState.NotInstalled;
    private DateTimeOffset _updatedAt = DateTimeOffset.UtcNow;
    private string? _error;

    public void SetProfile(ServerProfile profile)
    {
        if (_process is { HasExited: false })
        {
            throw new InvalidOperationException("실행 중에는 서버 설정을 바꿀 수 없습니다.");
        }

        _profile = profile;
        SetState(ServerLifecycleState.Stopped);
    }

    public ServerSnapshot Snapshot()
    {
        lock (_recentLines)
        {
            return new ServerSnapshot(_state, _profile, _process is { HasExited: false } ? _process.Id : null,
                _updatedAt, _error, _recentLines.ToArray());
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_profile is null)
            {
                throw new InvalidOperationException("설치된 서버가 없습니다.");
            }

            if (!_profile.EulaAccepted)
            {
                throw new InvalidOperationException("Minecraft EULA 동의가 필요합니다.");
            }

            if (_process is { HasExited: false })
            {
                throw new InvalidOperationException("서버가 이미 실행 중입니다.");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = _profile.Launch.FileName,
                WorkingDirectory = _profile.InstallDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true
            };
            foreach (var argument in _profile.Launch.Arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, args) => HandleLine(args.Data);
            process.ErrorDataReceived += (_, args) => HandleLine(args.Data);
            process.Exited += (_, _) => HandleExit(process);

            SetState(ServerLifecycleState.Starting);
            if (!process.Start())
            {
                throw new InvalidOperationException("서버 프로세스를 시작하지 못했습니다.");
            }

            _process = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch (Exception exception)
        {
            SetState(ServerLifecycleState.Failed, exception.Message);
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_process is not { HasExited: false } process)
            {
                SetState(_profile is null ? ServerLifecycleState.NotInstalled : ServerLifecycleState.Stopped);
                return;
            }

            SetState(ServerLifecycleState.Stopping);
            await process.StandardInput.WriteLineAsync("stop");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(cancellationToken);
            }

            SetState(ServerLifecycleState.Stopped);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void HandleLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (_recentLines)
        {
            _recentLines.Enqueue(line);
            while (_recentLines.Count > 200)
            {
                _recentLines.Dequeue();
            }
        }

        if (ServerReadinessDetector.IsReadyLine(line))
        {
            _ = ConfirmPortAndSetReadyAsync();
        }
    }

    private async Task ConfirmPortAndSetReadyAsync()
    {
        var port = _profile?.Port;
        if (port is null || _state != ServerLifecycleState.Starting)
        {
            return;
        }

        for (var attempt = 0; attempt < 10 && _state == ServerLifecycleState.Starting; attempt++)
        {
            try
            {
                using var client = new TcpClient();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                await client.ConnectAsync("127.0.0.1", port.Value, timeout.Token);
                SetState(ServerLifecycleState.Ready);
                return;
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        if (_state == ServerLifecycleState.Starting)
        {
            SetState(ServerLifecycleState.Failed, $"준비 로그는 확인했지만 로컬 포트 {port}에 연결할 수 없습니다.");
        }
    }

    private void HandleExit(Process process)
    {
        if (!ReferenceEquals(_process, process))
        {
            return;
        }

        var expected = _state == ServerLifecycleState.Stopping;
        SetState(expected || process.ExitCode == 0 ? ServerLifecycleState.Stopped : ServerLifecycleState.Failed,
            expected || process.ExitCode == 0 ? null : $"서버 프로세스가 코드 {process.ExitCode}(으)로 종료되었습니다.");
    }

    private void SetState(ServerLifecycleState state, string? error = null)
    {
        _state = state;
        _error = error;
        _updatedAt = DateTimeOffset.UtcNow;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _process?.Dispose();
        _gate.Dispose();
    }
}
