using System.Text.Json;
using System.Text.Json.Serialization;
using StreamFall.Core.Engines;

namespace StreamFall.Core;

/// <summary>작업 실행 진입점. 검사 → 엔진 선택 → 실행.</summary>
public static class JobRunner
{
    public static async Task<(ICopyEngine Engine, string Name)> ResolveAsync(CopyJob job, AgentSettings agent)
    {
        async Task<bool> AgentReady() => AgentEngine.Covers(agent, job.Destination) && await AgentEngine.CheckAsync(agent) is null;
        switch (job.Engine)
        {
            case EngineKind.Robocopy: return (new RobocopyEngine(), "robocopy");
            case EngineKind.Native: return (new NativeEngine(), T("자체 병렬 복사"));
            case EngineKind.Agent:
                if (!AgentEngine.Covers(agent, job.Destination))
                    throw new InvalidOperationException(T("대상 폴더가 NAS 가속 설정의 공유 경로 안에 있지 않습니다."));
                if (await AgentEngine.CheckAsync(agent) is { } reason) throw new InvalidOperationException(reason);
                return (new AgentEngine(agent), T("NAS 가속"));
            default:
                return await AgentReady() ? (new AgentEngine(agent), T("NAS 가속")) : (new NativeEngine(), T("자체 병렬 복사"));
        }
    }

    public static async Task<CopyResult> RunAsync(CopyJob job, AgentSettings agent, JobContext ctx)
    {
        if (Plan.Validate(job) is { } problem) return new(false, problem);
        try
        {
            var (engine, name) = await ResolveAsync(job, agent);
            ctx.Log(F($"복사를 시작합니다. 방식: {name}"));
            foreach (var s in job.Sources) ctx.Log(F($"원본: {s}"));
            ctx.Log(F($"대상: {job.Destination}"));
            return await engine.RunAsync(job, ctx);
        }
        catch (OperationCanceledException) { return new(false, T("중지했습니다."), Stopped: true); }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            var reason = Text.Reason(e);
            ctx.Log(F($"오류: {reason}"));
            return new(false, reason);
        }
    }
}

/// <summary>NAS 가속 설정과 마지막 복사 옵션을 담는 JSON 파일.</summary>
public sealed class AppData
{
    // shortcut: 토큰을 평문으로 저장한다(사용자 프로필 안, Tailscale 전용 가정). 공용 PC에서 쓰게 되면 DPAPI로 바꾼다.
    public AgentSettings Agent { get; set; } = new("", "", "");
    /// <summary>마지막에 쓴 복사 옵션(엔진, 동시 수, 재시도, 대기, 검증). 원본과 대상은 저장하지 않는다.</summary>
    public CopyJob Options { get; set; } = new();
    public bool AutoUpdate { get; set; } = true;
    /// <summary>고른 언어(Lang.All의 Culture). 고른 적이 없으면 비어 있고 Windows 언어를 따른다.</summary>
    public string Language { get; set; } = "";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static AppData Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<AppData>(File.ReadAllText(path), Json) ?? new() : new(); }
        catch (JsonException) { return new(); } // 깨진 파일은 무시하고 새로 시작
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }
}
