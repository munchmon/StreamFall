using System.Formats.Tar;
using System.Net;
using System.Net.Http.Headers;

namespace StreamFall.Core.Engines;

/// <summary>에이전트가 오류를 돌려줬다. 문구는 이미 사람이 읽을 말이다.</summary>
sealed class AgentReplyException(string message) : HttpRequestException(message);

/// <summary>
/// 3단계 엔진. 작은 파일을 tar 스트림으로 묶어 NAS 에이전트로 보낸다(파일당 SMB 왕복이 사라진다).
/// 큰 파일은 묶어도 이득이 없어 SMB로 직접 복사한다.
/// </summary>
public sealed class AgentEngine(AgentSettings agent) : ICopyEngine
{
    const int Streams = 4;
    // 한 요청이 실패했을 때 다시 보낼 양을 제한하기 위해 묶음 단위로 끊는다
    const int BatchFiles = 2000;
    const long BatchBytes = 256L * 1024 * 1024;

    /// <summary>PC 쪽 대상 경로를 에이전트 기준 상대 경로로 바꾼다. ShareRoot 밖이면 null.</summary>
    public static string? ToAgentPath(string shareRoot, string dst)
    {
        if (string.IsNullOrWhiteSpace(shareRoot)) return null;
        var rel = Path.GetRelativePath(shareRoot, dst);
        return Path.IsPathRooted(rel) || rel == ".." || rel.StartsWith("..\\") ? null : rel.Replace('\\', '/');
    }

    public static bool Covers(AgentSettings a, string dst) =>
        !string.IsNullOrWhiteSpace(a.Url) && ToAgentPath(a.ShareRoot, dst) != null;

    static HttpClient NewClient(AgentSettings a, TimeSpan timeout)
    {
        var http = new HttpClient { BaseAddress = new Uri(a.Url.TrimEnd('/') + "/"), Timeout = timeout };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", a.Token);
        return http;
    }

    /// <summary>연결 확인. 정상이면 null, 아니면 사유.</summary>
    public static async Task<string?> CheckAsync(AgentSettings a)
    {
        try
        {
            using var http = NewClient(a, TimeSpan.FromSeconds(4));
            using var res = await http.GetAsync("health");
            return res.StatusCode switch
            {
                HttpStatusCode.OK => null,
                HttpStatusCode.Unauthorized => T("토큰이 맞지 않습니다."),
                _ => F($"에이전트 응답 오류({(int)res.StatusCode})"),
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or UriFormatException or InvalidOperationException)
        {
            return e is InvalidOperationException
                ? T("에이전트 주소 형식이 올바르지 않습니다(예: http://100.64.0.10:8722)")
                : F($"에이전트 확인 실패: {Text.Reason(e)}");
        }
    }

    public async Task<CopyResult> RunAsync(CopyJob job, JobContext ctx)
    {
        if (!Covers(agent, job.Destination))
            return new(false, T("대상 폴더가 NAS 가속 설정의 공유 경로 안에 있지 않습니다."));

        var scan = await Task.Run(() => Plan.Scan(job, ctx), ctx.Ct);
        NativeEngine.CreateDirs(scan.EmptyDirs, ctx);

        var small = scan.Files.Where(f => f.Size < NativeEngine.SmallLimit).ToList();
        var large = scan.Files.Where(f => f.Size >= NativeEngine.SmallLimit).ToList();
        ctx.Log(F($"작은 파일 {small.Count}개는 NAS 가속으로, 큰 파일 {large.Count}개는 일반 복사로 보냅니다."));

        using var http = NewClient(agent, Timeout.InfiniteTimeSpan);
        await Task.WhenAll(
            Parallel.ForEachAsync(Batches(small),
                new ParallelOptions { MaxDegreeOfParallelism = Streams, CancellationToken = ctx.Ct },
                (batch, _) => SendBatchAsync(http, batch, job, ctx)),
            NativeEngine.CopyAllAsync(large, job, ctx));
        return NativeEngine.Summarize(ctx, scan.Skipped);
    }

    static IEnumerable<List<FileItem>> Batches(List<FileItem> files)
    {
        var batch = new List<FileItem>();
        long bytes = 0;
        foreach (var f in files)
        {
            batch.Add(f);
            bytes += f.Size;
            if (batch.Count < BatchFiles && bytes < BatchBytes) continue;
            yield return batch;
            (batch, bytes) = ([], 0);
        }
        if (batch.Count > 0) yield return batch;
    }

    async ValueTask SendBatchAsync(HttpClient http, List<FileItem> batch, CopyJob job, JobContext ctx)
    {
        var p = ctx.Progress;
        for (var attempt = 0; ; attempt++)
        {
            var content = new TarContent(batch, agent.ShareRoot, ctx);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, "upload") { Content = content };
                using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.Ct);
                if (!res.IsSuccessStatusCode)
                    throw new AgentReplyException(F($"에이전트 오류 {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(ctx.Ct)}"));

                foreach (var (f, reason) in content.Unreadable)
                {
                    Interlocked.Add(ref p.BytesDone, f.Size);
                    p.Fail(f.Src, reason);
                }
                if (job.Verify)
                    foreach (var f in batch.Except(content.Unreadable.Select(u => u.File)))
                        if (!await NativeEngine.SameHashAsync(f.Src, f.Dst, ctx.Ct)) p.Fail(f.Src, T("복사 후 해시가 다릅니다."));
                Interlocked.Add(ref p.FilesDone, batch.Count);
                ctx.Log(F($"NAS 가속으로 {batch.Count}개 보냄"));
                return;
            }
            catch (Exception e) when (e is HttpRequestException or IOException)
            {
                Interlocked.Add(ref p.BytesDone, -content.Bytes);
                if (attempt < job.Retries)
                {
                    ctx.Log(F($"NAS 가속 전송이 끊겨 {job.WaitSeconds}초 뒤 다시 시도합니다({attempt + 1}/{job.Retries}): {Text.Reason(e)}"));
                    await Task.Delay(TimeSpan.FromSeconds(job.WaitSeconds), ctx.Ct);
                    continue;
                }
                // 묶음 안에서 어디까지 저장됐는지 알 수 없으므로 전부 실패로 표시한다. 재실행하면 저장된 파일은 건너뛴다.
                foreach (var f in batch)
                {
                    Interlocked.Add(ref p.BytesDone, f.Size);
                    p.Fail(f.Src, F($"NAS 가속 전송 실패: {Text.Reason(e)}"));
                }
                Interlocked.Add(ref p.FilesDone, batch.Count);
                return;
            }
        }
    }

    /// <summary>요청 본문으로 tar를 바로 흘려보낸다. 디스크나 메모리에 묶음 파일을 만들지 않는다.</summary>
    sealed class TarContent(List<FileItem> files, string shareRoot, JobContext ctx) : HttpContent
    {
        public long Bytes;
        public List<(FileItem File, string Reason)> Unreadable { get; } = [];

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
        {
            // PAX 형식: 긴 경로와 한글(UTF-8) 이름을 그대로 담는다
            await using var tar = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true);
            foreach (var f in files)
            {
                await ctx.Pause.WaitAsync(ct);
                ctx.Progress.Current = f.Src;
                FileStream src;
                try { src = new FileStream(f.Src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Unreadable.Add((f, Text.Reason(e)));
                    continue;
                }
                await using (src)
                {
                    var entry = new PaxTarEntry(TarEntryType.RegularFile, ToAgentPath(shareRoot, f.Dst)!)
                    {
                        ModificationTime = f.MtimeUtc,
                        DataStream = src,
                    };
                    await tar.WriteEntryAsync(entry, ct);
                }
                Bytes += f.Size;
                Interlocked.Add(ref ctx.Progress.BytesDone, f.Size);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
