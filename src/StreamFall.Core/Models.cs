using System.Collections.Concurrent;

namespace StreamFall.Core;

public enum EngineKind { Auto, Robocopy, Native, Agent }

/// <summary>복사 작업 하나의 설정. 프리셋과 기록에 그대로 저장된다.</summary>
public sealed record CopyJob
{
    /// <summary>
    /// 복사할 파일/폴더의 전체 경로. 서로 다른 폴더에 있어도 된다.
    /// 탐색기 복사처럼 각각 대상 폴더 안에 같은 이름으로 들어간다.
    /// </summary>
    public List<string> Sources { get; init; } = [];
    public string Destination { get; init; } = "";
    public EngineKind Engine { get; init; }
    public int Threads { get; init; } = 16;
    public int Retries { get; init; } = 3;
    public int WaitSeconds { get; init; } = 5;
    public bool Verify { get; init; }
}

/// <summary>NAS 수신 에이전트 접속 정보. ShareRoot는 에이전트의 /data에 해당하는 PC 쪽 경로(예: Z:\).</summary>
public sealed record AgentSettings(string Url, string Token, string ShareRoot);

public sealed record CopyFailure(string Path, string Reason);

public sealed record CopyResult(bool Ok, string Summary, bool Stopped = false);

/// <summary>엔진이 갱신하고 UI가 주기적으로 읽는 진행 상태.</summary>
public sealed class JobProgress
{
    public long FilesDone, FilesTotal, BytesDone, BytesTotal;
    public volatile string? Current;
    public ConcurrentQueue<CopyFailure> Failures { get; } = new();
    int _failureCount;
    public int FailureCount => _failureCount;

    /// <summary>지금까지의 속도로 1초 안에 끝날 것 같은가. 2초가 지나면 어림이 틀린 것으로 보고 false.</summary>
    public bool EndsSoon(double seconds)
    {
        long done = Interlocked.Read(ref BytesDone), total = Interlocked.Read(ref BytesTotal);
        return seconds < 2 && done > 0 && seconds * (total - done) / done < 1;
    }

    public void Fail(string path, string reason)
    {
        Interlocked.Increment(ref _failureCount);
        Failures.Enqueue(new(path, reason));
    }
}

/// <summary>일시정지 스위치. UI 스레드에서만 Pause/Resume을 호출한다.</summary>
public sealed class PauseGate
{
    volatile TaskCompletionSource? _tcs;
    public bool IsPaused => _tcs != null;
    /// <summary>robocopy처럼 외부 프로세스를 멈춰야 하는 엔진용.</summary>
    public event Action<bool>? Changed;

    public void Pause()
    {
        if (_tcs != null) return;
        _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Changed?.Invoke(true);
    }

    public void Resume()
    {
        var t = _tcs;
        if (t == null) return;
        _tcs = null;
        t.TrySetResult();
        Changed?.Invoke(false);
    }

    public Task WaitAsync(CancellationToken ct) => _tcs is { } t ? t.Task.WaitAsync(ct) : Task.CompletedTask;
}

public sealed class JobContext
{
    public JobProgress Progress { get; } = new();
    public PauseGate Pause { get; } = new();
    public Action<string> Log { get; init; } = _ => { };
    public CancellationToken Ct { get; init; }
}

public interface ICopyEngine
{
    Task<CopyResult> RunAsync(CopyJob job, JobContext ctx);
}
