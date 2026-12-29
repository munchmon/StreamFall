using System.Runtime.CompilerServices;
using StreamFall.Agent;
using StreamFall.Core;
using StreamFall.Core.Engines;
using Xunit;
using LineKind = StreamFall.Core.Engines.RobocopyEngine.LineKind;

namespace StreamFall.Tests;

public sealed class EngineTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("streamfall-").FullName;
    string Src => Path.Combine(_tmp, "원본");
    string Dst => Path.Combine(_tmp, "대상");

    public void Dispose() => Directory.Delete(_tmp, true);

    /// <summary>작은 파일 3개(한글 이름, 하위 폴더 포함)와 빈 폴더 하나.</summary>
    void MakeSource()
    {
        Directory.CreateDirectory(Path.Combine(Src, "하위", "깊은 폴더"));
        Directory.CreateDirectory(Path.Combine(Src, "빈폴더"));
        File.WriteAllText(Path.Combine(Src, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(Src, "한글 파일.txt"), "안녕하세요");
        File.WriteAllBytes(Path.Combine(Src, "하위", "깊은 폴더", "b.bin"), new byte[100_000]);
        File.SetLastWriteTimeUtc(Path.Combine(Src, "a.txt"), new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc));
    }

    void AssertCopied()
    {
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Dst, "a.txt")));
        Assert.Equal("안녕하세요", File.ReadAllText(Path.Combine(Dst, "한글 파일.txt")));
        Assert.Equal(100_000, new FileInfo(Path.Combine(Dst, "하위", "깊은 폴더", "b.bin")).Length);
        Assert.True(Directory.Exists(Path.Combine(Dst, "빈폴더")));
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(Dst, "a.txt")));
    }

    /// <summary>원본 폴더 바로 아래의 모든 항목을 대상으로 보내는 작업. MakeSource 뒤에 불러야 한다.</summary>
    CopyJob Job(EngineKind engine) => new()
    {
        Sources = [.. Directory.GetFileSystemEntries(Src)], Destination = Dst, Engine = engine,
        Threads = 4, Retries = 0, WaitSeconds = 0, Verify = true,
    };

    List<string> In(params string[] names) => [.. names.Select(n => Path.Combine(Src, n))];

    // ---- robocopy 출력 해석 ----

    [Theory]
    [InlineData("\t    New File  \t\t   12345\tC:\\a\\b.txt", LineKind.File, 12345, "C:\\a\\b.txt")]
    [InlineData("\t    새 파일  \t\t       7\tD:\\사진\\한글 이름.jpg", LineKind.File, 7, "D:\\사진\\한글 이름.jpg")]
    [InlineData("\t  *EXTRA File \t\t     99\tZ:\\old.txt", LineKind.Extra, 99, "Z:\\old.txt")]
    [InlineData("  45.5%", LineKind.Percent, 0, "")]
    [InlineData("100%", LineKind.Percent, 0, "")]
    [InlineData("", LineKind.Other, 0, "")]
    [InlineData("Waiting 5 seconds... Retrying...", LineKind.Other, 0, "")]
    public void 출력_줄을_해석한다(string line, LineKind kind, long size, string path)
    {
        var l = RobocopyEngine.Parse(line);
        Assert.Equal((kind, size, path), (l.Kind, l.Size, l.Path));
    }

    [Theory]
    [InlineData("2026/12/07 10:00:00 ERROR 5 (0x00000005) Copying File C:\\a\\b.txt", "C:\\a\\b.txt")]
    [InlineData("2026/12/07 10:00:00 오류 32 (0x00000020) 파일 복사 중 \\\\100.1.2.3\\공유\\사용 중.psd", "\\\\100.1.2.3\\공유\\사용 중.psd")]
    public void 오류_줄에서_경로를_찾는다(string line, string path)
    {
        var l = RobocopyEngine.Parse(line);
        Assert.Equal((LineKind.Error, path), (l.Kind, l.Path));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(9, false)]
    [InlineData(16, false)]
    [InlineData(-1, false)]
    public void 종료_코드는_8_미만이_성공이다(int code, bool ok) => Assert.Equal(ok, RobocopyEngine.Interpret(code).Ok);

    [Fact]
    public void robocopy_인자에_삭제_옵션이_없다()
    {
        var args = RobocopyEngine.BuildArgs(new CopyJob { Threads = 8 }, new("s", "d", []), true);
        Assert.Contains("/E", args);
        Assert.Contains("/MT:8", args);
        Assert.Contains("/L", args);
        Assert.DoesNotContain(args, a => a is "/MIR" or "/PURGE" or "/MOV" or "/MOVE");
        Assert.DoesNotContain("/E", RobocopyEngine.BuildArgs(new CopyJob(), new("s", "d", ["a.txt"]), false));
    }

    // ---- 실행 전 검사 ----

    [Fact]
    public void 위험한_조합은_실행_전에_막는다()
    {
        MakeSource();
        Assert.Null(Plan.Validate(Job(EngineKind.Auto)));
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Destination = Path.Combine(Src, "하위") }));
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Sources = In("없는파일.txt") }));
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Sources = In("하위"), Destination = Path.Combine(Src, "하위", "깊은 폴더") }));
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Sources = [] }));
        // 원본이 이미 대상 폴더 안에 있는 경우(자기 자신 위로 복사)
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Sources = In("a.txt"), Destination = Src }));
        // 서로 다른 폴더의 같은 이름은 대상에서 합쳐지므로 막는다
        File.WriteAllText(Path.Combine(Src, "하위", "A.TXT"), "다른 파일");
        Assert.NotNull(Plan.Validate(Job(EngineKind.Auto) with { Sources = In("a.txt", @"하위\A.TXT") }));
    }

    [Fact]
    public void 고른_항목은_폴더와_파일_구간으로_나뉜다()
    {
        MakeSource();
        var legs = Plan.Legs(Job(EngineKind.Auto) with { Sources = In("a.txt", "하위") });
        Assert.Equal(2, legs.Count);
        Assert.Equal(["a.txt"], legs[0].Files);
        Assert.Equal(Path.Combine(Dst, "하위"), legs[1].DstDir);
    }

    // ---- 엔진 실제 실행 ----

    [Fact]
    public async Task robocopy_엔진이_복사하고_다시_실행하면_변경이_없다()
    {
        MakeSource();
        var ctx = new JobContext();
        var result = await JobRunner.RunAsync(Job(EngineKind.Robocopy), new("", "", ""), ctx);
        Assert.True(result.Ok, result.Summary);
        AssertCopied();
        Assert.Equal(3, ctx.Progress.FilesTotal);
        Assert.Equal(3, ctx.Progress.FilesDone);
        Assert.Equal(ctx.Progress.BytesTotal, ctx.Progress.BytesDone);

        var again = new JobContext();
        Assert.True((await JobRunner.RunAsync(Job(EngineKind.Robocopy), new("", "", ""), again)).Ok);
        Assert.Equal(0, again.Progress.FilesTotal);
    }

    [Fact]
    public async Task robocopy_한글_경로가_출력에서_깨지지_않는다()
    {
        MakeSource();
        var lines = new List<string>();
        var ctx = new JobContext { Log = lines.Add };
        await JobRunner.RunAsync(Job(EngineKind.Robocopy) with { Threads = 1 }, new("", "", ""), ctx);
        Assert.Contains(lines, l => l.Contains("한글 파일.txt"));
    }

    [Fact]
    public async Task 자체_엔진이_복사하고_다시_실행하면_건너뛴다()
    {
        MakeSource();
        var ctx = new JobContext();
        var result = await JobRunner.RunAsync(Job(EngineKind.Native), new("", "", ""), ctx);
        Assert.True(result.Ok, result.Summary);
        AssertCopied();
        Assert.Equal(ctx.Progress.BytesTotal, ctx.Progress.BytesDone);

        var again = new JobContext();
        Assert.True((await JobRunner.RunAsync(Job(EngineKind.Native), new("", "", ""), again)).Ok);
        Assert.Equal(0, again.Progress.FilesTotal);
    }

    [Fact]
    public async Task 자체_엔진은_읽을_수_없는_파일을_실패로_기록하고_계속한다()
    {
        MakeSource();
        using var locked = new FileStream(Path.Combine(Src, "a.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var ctx = new JobContext();
        var result = await JobRunner.RunAsync(Job(EngineKind.Native), new("", "", ""), ctx);
        Assert.False(result.Ok);
        Assert.Equal(1, ctx.Progress.FailureCount);
        Assert.True(ctx.Progress.Failures.TryPeek(out var failure));
        Assert.Equal("다른 프로그램이 이 파일을 사용 중입니다", failure!.Reason); // 영어 예외 문구가 아니라 한글 사유
        Assert.True(File.Exists(Path.Combine(Dst, "한글 파일.txt")));
        Assert.Equal(ctx.Progress.BytesTotal, ctx.Progress.BytesDone);
    }

    [Theory]
    [InlineData(EngineKind.Native)]
    [InlineData(EngineKind.Robocopy)]
    public async Task 같은_폴더의_파일_여러_개를_재시도_없이_동시에_복사한다(EngineKind engine)
    {
        Directory.CreateDirectory(Path.Combine(Src, "하위"));
        for (var i = 0; i < 300; i++) File.WriteAllText(Path.Combine(Src, "하위", $"파일{i}.txt"), "x");
        var ctx = new JobContext();
        var result = await JobRunner.RunAsync(Job(engine) with { Threads = 16 }, new("", "", ""), ctx);
        Assert.True(result.Ok, result.Summary);
        Assert.Equal(0, ctx.Progress.FailureCount);
        Assert.Equal(300, Directory.GetFiles(Path.Combine(Dst, "하위")).Length);
        Assert.Equal(300, ctx.Progress.FilesDone);
    }

    [Fact]
    public async Task robocopy는_고른_파일과_같은_이름의_하위_폴더_파일을_복사하지_않는다()
    {
        MakeSource();
        File.WriteAllText(Path.Combine(Src, "하위", "a.txt"), "다른 파일");
        var result = await JobRunner.RunAsync(Job(EngineKind.Robocopy) with { Sources = In("a.txt") }, new("", "", ""), new JobContext());
        Assert.True(result.Ok, result.Summary);
        Assert.True(File.Exists(Path.Combine(Dst, "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(Dst, "하위")));
    }

    [Theory]
    [InlineData(EngineKind.Native)]
    [InlineData(EngineKind.Robocopy)]
    public async Task 서로_다른_폴더의_항목을_한_번에_보낸다(EngineKind engine)
    {
        MakeSource();
        var job = Job(engine) with { Sources = In("a.txt", @"하위\깊은 폴더\b.bin", "빈폴더", "하위") };
        var result = await JobRunner.RunAsync(job, new("", "", ""), new JobContext());
        Assert.True(result.Ok, result.Summary);
        Assert.True(File.Exists(Path.Combine(Dst, "a.txt")));
        Assert.True(File.Exists(Path.Combine(Dst, "b.bin")));
        Assert.True(Directory.Exists(Path.Combine(Dst, "빈폴더")));
        Assert.True(File.Exists(Path.Combine(Dst, "하위", "깊은 폴더", "b.bin")));
        Assert.False(File.Exists(Path.Combine(Dst, "한글 파일.txt")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task 큰_파일은_조각으로_나눠_보내도_내용이_같다(int pieces)
    {
        Directory.CreateDirectory(Src);
        // 조각 경계가 1MB 단위로 딱 떨어지지 않는 크기, 위치마다 다른 내용(조각이 엉뚱한 자리에 쓰이면 해시가 달라진다)
        var data = new byte[NativeEngine.PieceMin + 123_457];
        new Random(7).NextBytes(data);
        var f = new FileItem(Path.Combine(Src, "큰파일.bin"), Path.Combine(_tmp, "사본.bin"), data.Length, default);
        File.WriteAllBytes(f.Src, data);

        var written = new StrongBox<long>();
        await NativeEngine.CopyBytesAsync(f, pieces, written, new JobContext());
        Assert.Equal(data.Length, written.Value);
        Assert.Equal(data.Length, new FileInfo(f.Dst).Length);
        Assert.True(await NativeEngine.SameHashAsync(f.Src, f.Dst, default));
    }

    [Fact]
    public void 큰_파일은_이_PC의_하드디스크가_아니면_조각으로_나눈다()
    {
        var local = Path.Combine(_tmp, "a.bin");
        const string nas = @"\\nas\공유\a.bin";
        static int Pieces(string src, string dst, long size) => NativeEngine.PiecesFor(new(src, dst, size, default));
        Assert.Equal(Disk.IsHardDisk(local) ? 1 : 4, Pieces(local, local, NativeEngine.PieceMin));
        Assert.Equal(4, Pieces(local, nas, NativeEngine.PieceMin));
        Assert.Equal(4, Pieces(nas, local, NativeEngine.PieceMin));
        Assert.Equal(1, Pieces(local, nas, NativeEngine.PieceMin - 1));
        Assert.False(Disk.IsHardDisk(nas)); // 물어볼 수 없는 경로에서도 오류를 내지 않는다
    }

    [Fact]
    public async Task 고른_항목만_복사한다()
    {
        MakeSource();
        var result = await JobRunner.RunAsync(Job(EngineKind.Native) with { Sources = In("a.txt", "하위") }, new("", "", ""), new JobContext());
        Assert.True(result.Ok, result.Summary);
        Assert.True(File.Exists(Path.Combine(Dst, "a.txt")));
        Assert.True(File.Exists(Path.Combine(Dst, "하위", "깊은 폴더", "b.bin")));
        Assert.False(File.Exists(Path.Combine(Dst, "한글 파일.txt")));
    }

    [Fact]
    public async Task 가속_엔진이_에이전트로_보내고_자동_선택도_에이전트를_고른다()
    {
        MakeSource();
        Directory.CreateDirectory(Dst);
        await using var app = AgentApp.Build(Dst, "secret", "http://127.0.0.1:0");
        await app.StartAsync();
        var agent = new AgentSettings(app.Urls.First(), "secret", Dst);

        Assert.Null(await AgentEngine.CheckAsync(agent));
        Assert.Equal("토큰이 맞지 않습니다.", await AgentEngine.CheckAsync(agent with { Token = "wrong" }));
        Assert.IsType<AgentEngine>((await JobRunner.ResolveAsync(Job(EngineKind.Auto), agent)).Engine);
        Assert.IsType<NativeEngine>((await JobRunner.ResolveAsync(Job(EngineKind.Auto), agent with { Token = "wrong" })).Engine);

        var ctx = new JobContext();
        var result = await JobRunner.RunAsync(Job(EngineKind.Agent), agent, ctx);
        Assert.True(result.Ok, result.Summary);
        AssertCopied();
        Assert.Equal(3, ctx.Progress.FilesDone);
        Assert.Equal(ctx.Progress.BytesTotal, ctx.Progress.BytesDone);

        var again = new JobContext();
        await JobRunner.RunAsync(Job(EngineKind.Agent), agent, again);
        Assert.Equal(0, again.Progress.FilesTotal);
    }

    [Theory]
    [InlineData("../밖.txt")]
    [InlineData("a/../../밖.txt")]
    [InlineData("C:\\Windows\\x.txt")]
    public void 에이전트는_루트_밖_경로를_거부한다(string name) => Assert.Null(AgentApp.Resolve(Path.GetFullPath(_tmp), name));

    [Fact]
    public void 공유_경로_밖의_대상은_가속_대상이_아니다()
    {
        Assert.Equal("backup/사진", AgentEngine.ToAgentPath("Z:\\", "Z:\\backup\\사진"));
        Assert.Null(AgentEngine.ToAgentPath("Z:\\", "D:\\backup"));
        Assert.Null(AgentEngine.ToAgentPath("Z:\\share", "Z:\\other"));
        Assert.Null(AgentEngine.ToAgentPath("", "Z:\\backup"));
    }

    [Theory]
    [InlineData(5, "접근 권한이 없습니다(읽기 전용이거나 권한이 부족함)")]
    [InlineData(112, "대상 디스크의 남은 공간이 부족합니다")]
    [InlineData(53, "네트워크 경로를 찾을 수 없습니다(NAS 연결을 확인하세요)")]
    public void 오류_사유를_한글로_바꾼다(int win32, string expected) =>
        Assert.Equal(expected, Text.Reason(new IOException("English message", unchecked((int)0x80070000) | win32)));

    [Fact]
    public void 직접_만든_한글_사유는_그대로_둔다() =>
        Assert.Equal("복사 후 해시가 다릅니다.", Text.Reason(new IOException("복사 후 해시가 다릅니다.")));

    [Fact]
    public async Task 꺼진_에이전트는_한글로_알려_준다()
    {
        var reason = await AgentEngine.CheckAsync(new("http://127.0.0.1:1", "t", "Z:\\"));
        Assert.StartsWith("에이전트 확인 실패: NAS 에이전트에 연결하지 못했습니다", reason);
        Assert.Contains("주소 형식이 올바르지 않습니다", await AgentEngine.CheckAsync(new("주소아님", "t", "Z:\\")));
    }

    [Fact]
    public async Task 포트는_열렸는데_바로_끊기면_컨테이너_로그를_보라고_알려_준다()
    {
        // 컨테이너 안에서 에이전트가 안 떠 있을 때 Docker가 하는 동작(연결을 받고 바로 끊음)을 흉내 낸다
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(async () => { while (true) (await listener.AcceptTcpClientAsync()).Close(); });
        try
        {
            var reason = await AgentEngine.CheckAsync(new($"http://127.0.0.1:{port}", "t", "Z:\\"));
            Assert.Contains("컨테이너 로그", reason);
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task https로_적으면_http로_고치라고_알려_준다()
    {
        Directory.CreateDirectory(Dst);
        await using var app = AgentApp.Build(Dst, "secret", "http://127.0.0.1:0");
        await app.StartAsync();
        var url = app.Urls.First().Replace("http://", "https://");
        Assert.Contains("http:// 로만", await AgentEngine.CheckAsync(new(url, "secret", Dst)));
    }

    [Theory]
    [InlineData(0, "약 1초 남음")]
    [InlineData(14.2, "약 15초 남음")]
    [InlineData(60, "약 1분 남음")]
    [InlineData(61, "약 2분 남음")]
    [InlineData(3599, "약 1시간 남음")]
    [InlineData(5400, "약 1시간 30분 남음")]
    public void 남은_시간을_말로_바꾼다(double seconds, string expected) => Assert.Equal(expected, Text.Eta(seconds));

    [Theory]
    [InlineData(0.7, 90, true)]
    [InlineData(0.7, 10, false)] // 아직 6초쯤 남았다
    [InlineData(0.7, 0, false)] // 파일 확인 중이라 속도를 모른다
    [InlineData(2, 100, false)] // 다 보냈는데 끝나지 않는다(해시 확인 등)
    public void 곧_끝날_복사인지_어림한다(double seconds, long done, bool soon) =>
        Assert.Equal(soon, new JobProgress { BytesDone = done, BytesTotal = 100 }.EndsSoon(seconds));

    [Fact]
    public void 설정_파일을_저장하고_다시_읽는다()
    {
        var path = Path.Combine(_tmp, "cfg", "streamfall.json");
        var data = new AppData { Agent = new("http://x", "t", "Z:\\") };
        data.Options = new CopyJob { Engine = EngineKind.Robocopy, Threads = 32, Retries = 7, WaitSeconds = 2, Verify = true };
        data.Save(path);
        var loaded = AppData.Load(path);
        Assert.Equal(data.Agent, loaded.Agent);
        Assert.Equal((EngineKind.Robocopy, 32, 7, 2, true),
            (loaded.Options.Engine, loaded.Options.Threads, loaded.Options.Retries, loaded.Options.WaitSeconds, loaded.Options.Verify));
    }

    [Theory]
    [InlineData("      STREAMFALL_TOKEN: 비밀값123 # 메모\r\n    volumes: x", true)]
    [InlineData("      - \"STREAMFALL_TOKEN=비밀값123\"\n    volumes: x", true)]
    [InlineData("TOKEN: 비밀값123", false)]
    [InlineData(null, false)]
    public void AI_프롬프트에_토큰이_들어가지_않는다(string? compose, bool included)
    {
        var prompt = NasPrompt.Build(@"C:\앱\nas-agent", compose);
        Assert.DoesNotContain("비밀값123", prompt);
        Assert.Equal(included, prompt.Contains("volumes: x"));
    }
}
