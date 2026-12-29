using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace StreamFall.Core.Engines;

/// <summary>2단계 엔진. robocopy 없이 직접 병렬 복사한다.</summary>
public sealed class NativeEngine : ICopyEngine
{
    /// <summary>이 크기 미만을 "작은 파일"로 본다.</summary>
    public const long SmallLimit = 16 * 1024 * 1024;

    public async Task<CopyResult> RunAsync(CopyJob job, JobContext ctx)
    {
        var scan = await Task.Run(() => Plan.Scan(job, ctx), ctx.Ct);
        CreateDirs(scan.EmptyDirs, ctx);
        await CopyAllAsync(scan.Files, job, ctx);
        return Summarize(ctx, scan.Skipped);
    }

    internal static CopyResult Summarize(JobContext ctx, int skipped)
    {
        var p = ctx.Progress;
        var failed = p.FailureCount;
        return new(failed == 0, F($"복사한 파일 {p.FilesDone - failed}개, 이미 있어서 건너뛴 파일 {skipped}개, 실패 {failed}개"));
    }

    internal static void CreateDirs(IEnumerable<string> dirs, JobContext ctx)
    {
        foreach (var d in dirs)
            try { Directory.CreateDirectory(d); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ctx.Progress.Fail(d, Text.Reason(e)); }
    }

    internal static Task CopyAllAsync(IReadOnlyCollection<FileItem> files, CopyJob job, JobContext ctx)
    {
        var local = OperatingSystem.IsWindows() && !Disk.IsRemote(job.Destination) && files.All(f => !Disk.IsRemote(f.Src));
        if (local) // 복사하는 동안 스레드가 기다리므로, 풀이 천천히 늘어나기를 기다리지 않게 미리 늘려 둔다
        {
            ThreadPool.GetMinThreads(out var workers, out var io);
            ThreadPool.SetMinThreads(Math.Max(workers, job.Threads + 4), io);
        }
        var made = new ConcurrentDictionary<string, Lazy<bool>>(StringComparer.OrdinalIgnoreCase);
        Task Run(IEnumerable<FileItem> part, int parallel) => Parallel.ForEachAsync(part,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallel), CancellationToken = ctx.Ct },
            (f, _) => CopyOneAsync(f, job, ctx, made, local));
        // 작은 파일은 왕복 대기가 대부분이라 동시 전송 수를 높이고,
        // 큰 파일은 파일 안에서 조각으로 나눠 보낼 수 있으므로(PiecesFor) 파일은 2개까지만 동시에 보낸다
        return Task.WhenAll(
            Run(files.Where(f => f.Size < SmallLimit), job.Threads),
            Run(files.Where(f => f.Size >= SmallLimit), Math.Min(2, job.Threads)));
    }

    static async ValueTask CopyOneAsync(FileItem f, CopyJob job, JobContext ctx, ConcurrentDictionary<string, Lazy<bool>> made, bool local)
    {
        var p = ctx.Progress;
        for (var attempt = 0; ; attempt++)
        {
            var written = new StrongBox<long>();
            try
            {
                await ctx.Pause.WaitAsync(ctx.Ct);
                p.Current = f.Src;
                var dir = Path.GetDirectoryName(f.Dst)!;
                // 폴더당 한 번만 만들되, 다른 스레드는 생성이 끝날 때까지 기다려야 한다(먼저 쓰면 경로 없음 오류)
                _ = made.GetOrAdd(dir, d => new Lazy<bool>(() => Directory.CreateDirectory(d).Exists, LazyThreadSafetyMode.PublicationOnly)).Value;
                if (local && LocalCopy.Suits(f)) LocalCopy.Copy(f, written, ctx);
                else
                {
                    await CopyBytesAsync(f, PiecesFor(f), written, ctx);
                    // shortcut: 수정 시각만 보존한다. 읽기 전용/숨김 속성과 ACL이 필요해지면 robocopy 엔진을 쓴다.
                    File.SetLastWriteTimeUtc(f.Dst, f.MtimeUtc);
                }
                if (job.Verify && !await SameHashAsync(f.Src, f.Dst, ctx.Ct)) throw new IOException(T("복사 후 해시가 다릅니다."));
                Interlocked.Add(ref p.BytesDone, f.Size - written.Value); // 검색 뒤 크기가 바뀐 파일 보정
                Interlocked.Increment(ref p.FilesDone);
                ctx.Log(F($"복사함: {f.Src}"));
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Interlocked.Add(ref p.BytesDone, -written.Value);
                if (attempt < job.Retries)
                {
                    ctx.Log(F($"{job.WaitSeconds}초 뒤 다시 시도합니다({attempt + 1}/{job.Retries}): {f.Src} — {Text.Reason(e)}"));
                    await Task.Delay(TimeSpan.FromSeconds(job.WaitSeconds), ctx.Ct);
                    continue;
                }
                // 실패한 파일도 "처리됨"으로 세어 진행률이 끝까지 가게 한다
                Interlocked.Add(ref p.BytesDone, f.Size);
                Interlocked.Increment(ref p.FilesDone);
                p.Fail(f.Src, Text.Reason(e)); // 로그에는 화면 쪽에서 실패 목록을 꺼낼 때 한 번만 적는다
                return;
            }
        }
    }

    /// <summary>
    /// 이 크기 이상인 파일은 <see cref="Pieces"/>조각으로 나눠 동시에 보낸다.
    /// Tailscale처럼 지연이 있는 구간에서는 파일 하나를 한 줄기로 보내면 왕복 대기 때문에 회선을 다 못 쓴다.
    /// </summary>
    public const long PieceMin = 64L << 20;
    const int Pieces = 4;

    /// <summary>
    /// 이 PC의 드라이브끼리 복사할 때 하드디스크가 끼어 있으면 나누지 않는다. 헤드가 조각 사이를 오가느라 두 배 가까이 느려진다.
    /// SSD는 나누는 쪽이 빠르다(다른 드라이브로 2GB 파일을 보내 잰 결과).
    /// </summary>
    internal static int PiecesFor(FileItem f)
    {
        if (f.Size < PieceMin) return 1;
        if (Disk.IsRemote(f.Src) || Disk.IsRemote(f.Dst)) return Pieces;
        return Disk.IsHardDisk(f.Src) || Disk.IsHardDisk(f.Dst) ? 1 : Pieces;
    }

    internal static async Task CopyBytesAsync(FileItem f, int pieces, StrongBox<long> written, JobContext ctx)
    {
        // 원본을 먼저 열어 둔다. 못 열면(사용 중 등) 대상 파일을 만들기 전에 실패해서 빈 파일이 남지 않는다
        await using var probe = new FileStream(f.Src, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
        var size = probe.Length;
        await using (var dst = new FileStream(f.Dst, FileMode.Create, FileAccess.Write, FileShare.Write, 1))
            if (pieces > 1) dst.SetLength(size); // 조각들이 각자 제 위치에 쓸 수 있게 크기를 먼저 잡는다
        var step = (size + pieces - 1) / pieces;
        // 조각이 하나면 길이 제한 없이 끝까지 읽는다(검색 뒤 파일이 커졌어도 다 보낸다)
        await Task.WhenAll(Enumerable.Range(0, pieces).Select(i =>
            CopyRangeAsync(f, i * step, pieces == 1 ? long.MaxValue : Math.Min(step, size - i * step), written, ctx)));
    }

    // 조각마다 원본과 대상을 따로 연다. 한 핸들은 읽기/쓰기 위치를 공유해서 동시에 쓸 수 없다
    static async Task CopyRangeAsync(FileItem f, long start, long length, StrongBox<long> written, JobContext ctx)
    {
        // 작은 파일을 64개까지 동시에 보내므로 버퍼를 파일 크기보다 크게 잡지 않는다
        var buf = ArrayPool<byte>.Shared.Rent((int)Math.Clamp(f.Size, 4096, 1 << 20));
        try
        {
            await using var src = new FileStream(f.Src, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var dst = new FileStream(f.Dst, FileMode.Open, FileAccess.Write, FileShare.Write, 1, FileOptions.Asynchronous);
            src.Position = dst.Position = start;
            while (length > 0)
            {
                var n = await src.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, length)), ctx.Ct);
                if (n == 0) break;
                await dst.WriteAsync(buf.AsMemory(0, n), ctx.Ct);
                length -= n;
                Interlocked.Add(ref written.Value, n);
                Interlocked.Add(ref ctx.Progress.BytesDone, n);
                await ctx.Pause.WaitAsync(ctx.Ct);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }

    internal static async Task<bool> SameHashAsync(string a, string b, CancellationToken ct)
    {
        static async Task<byte[]> Hash(string path, CancellationToken ct)
        {
            await using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return await SHA256.HashDataAsync(s, ct);
        }
        var hashes = await Task.WhenAll(Hash(a, ct), Hash(b, ct));
        return hashes[0].AsSpan().SequenceEqual(hashes[1]);
    }
}
