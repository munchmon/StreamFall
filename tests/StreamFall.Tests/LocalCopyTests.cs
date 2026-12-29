using System.Diagnostics;
using StreamFall.Core;

namespace StreamFall.Tests;

public sealed class LocalCopyTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("sf-local-").FullName;
    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(_tmp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_tmp, true);
    }

    string Dir(params string[] parts) => Directory.CreateDirectory(Path.Combine([_tmp, .. parts])).FullName;
    static JobContext Context(CancellationToken ct = default) => new() { Ct = ct, Log = _ => { } };
    static Task<CopyResult> Run(string src, string dst, JobContext ctx) => JobRunner.RunAsync(
        new CopyJob { Sources = [src], Destination = dst, Engine = EngineKind.Native, Threads = 8, Retries = 0, WaitSeconds = 0 }, new("", "", ""), ctx);

    [Fact]
    public async Task 내용과_수정_시각과_속성을_그대로_옮기고_진행률이_맞는다()
    {
        var src = Dir("src", "하위 폴더");
        var big = new byte[70 << 20]; new Random(1).NextBytes(big);
        var (a, b, c) = (Path.Combine(src, "큰 파일.bin"), Path.Combine(src, "숨김.txt"), Path.Combine(src, "빈.txt"));
        File.WriteAllBytes(a, big); File.WriteAllText(b, "x"); File.WriteAllText(c, "");
        File.SetLastWriteTimeUtc(a, new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.SetAttributes(b, FileAttributes.Hidden | FileAttributes.ReadOnly);
        var ctx = Context();
        var result = await Run(Path.Combine(_tmp, "src"), Dir("dst"), ctx);
        Assert.True(result.Ok, result.Summary);
        var to = Path.Combine(_tmp, "dst", "src", "하위 폴더");
        Assert.True(big.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(to, "큰 파일.bin"))));
        Assert.Equal(File.GetLastWriteTimeUtc(a), File.GetLastWriteTimeUtc(Path.Combine(to, "큰 파일.bin")));
        Assert.True(File.GetAttributes(Path.Combine(to, "숨김.txt")).HasFlag(FileAttributes.Hidden | FileAttributes.ReadOnly));
        Assert.Equal(0, new FileInfo(Path.Combine(to, "빈.txt")).Length);
        Assert.Equal((ctx.Progress.BytesTotal, 3L), (ctx.Progress.BytesDone, ctx.Progress.FilesDone));
    }

    [Fact]
    public async Task 전에_복사한_읽기_전용_파일도_바뀌었으면_덮어쓴다()
    {
        var src = Path.Combine(Dir("src"), "a.txt");
        File.WriteAllText(src, "1"); File.SetAttributes(src, FileAttributes.ReadOnly | FileAttributes.Hidden);
        Assert.True((await Run(src, Dir("dst"), Context())).Ok);
        File.SetAttributes(src, FileAttributes.Normal); File.WriteAllText(src, "22"); File.SetAttributes(src, FileAttributes.ReadOnly);
        var result = await Run(src, Dir("dst"), Context());
        Assert.True(result.Ok, result.Summary);
        Assert.Equal("22", File.ReadAllText(Path.Combine(_tmp, "dst", "a.txt")));
    }

    [Fact]
    public async Task 경로가_260자를_넘어도_복사한다()
    {
        var src = Dir("src", new string('a', 120), new string('b', 120));
        File.WriteAllText(Path.Combine(src, "x.txt"), "ok");
        var result = await Run(Path.Combine(_tmp, "src"), Dir("dst"), Context());
        Assert.True(result.Ok, result.Summary);
    }

    [Fact]
    public async Task 일시정지하면_멈추고_중지하면_쓰다_만_파일을_남기지_않는다()
    {
        var src = Path.Combine(Dir("src"), "big.bin");
        using (var f = File.Create(src)) f.SetLength(2L << 30);
        using var cts = new CancellationTokenSource();
        var ctx = Context(cts.Token);
        var copy = Run(src, Dir("dst"), ctx);
        while (Interlocked.Read(ref ctx.Progress.BytesDone) == 0 && !copy.IsCompleted) await Task.Delay(1);
        ctx.Pause.Pause();
        await Task.Delay(200);
        var at = Interlocked.Read(ref ctx.Progress.BytesDone);
        await Task.Delay(300);
        Assert.False(copy.IsCompleted);
        Assert.Equal(at, Interlocked.Read(ref ctx.Progress.BytesDone));
        cts.Cancel();
        ctx.Pause.Resume();
        Assert.True((await copy).Stopped);
        Assert.False(File.Exists(Path.Combine(_tmp, "dst", "big.bin")));
    }

    [Fact]
    public async Task 대상에_대소문자만_다른_파일이_있어도_죽지_않는다()
    {
        var src = Dir("src"); File.WriteAllText(Path.Combine(src, "x.txt"), "new");
        var dst = Dir("dst", "src");
        using (var p = Process.Start(new ProcessStartInfo("fsutil", ["file", "setCaseSensitiveInfo", dst, "enable"]) { RedirectStandardOutput = true })!)
        {
            p.WaitForExit();
            if (p.ExitCode != 0) return; // 이 기능이 꺼진 Windows에서는 만들어 볼 수 없다
        }
        File.WriteAllText(Path.Combine(dst, "x.txt"), "old"); File.WriteAllText(Path.Combine(dst, "X.txt"), "other");
        var result = await Run(src, Path.Combine(_tmp, "dst"), Context());
        Assert.True(result.Ok, result.Summary);
    }

    [Theory]
    [InlineData(@"C:\a.bin", @"C:\b\a.bin", 1L << 30, true)]
    [InlineData(@"C:\a.bin", @"D:\a.bin", 1L << 30, false)] // 다른 드라이브로 가는 큰 파일은 조각내어 보낸다
    [InlineData(@"C:\a.bin", @"D:\a.bin", 1L << 20, true)]
    public void 드라이브와_크기에_맞는_방식을_고른다(string src, string dst, long size, bool expected) =>
        Assert.Equal(expected, StreamFall.Core.Engines.LocalCopy.Suits(new(src, dst, size, default)));
}
