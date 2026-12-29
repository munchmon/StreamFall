using System.Diagnostics;
using System.IO;
using System.Net.Http;
using StreamFall.Core;

namespace StreamFall.App;

/// <summary>
/// 자동 업데이트. 확인과 검증은 Updater가 하고, 여기서는 언제 확인하고 어떻게 설치할지를 정한다.
/// 복사가 끝났을 때와 단축키 상주 프로세스가 6시간에 한 번 "StreamFall.exe --update"를 창 없이 띄운다.
/// </summary>
static class Updates
{
    public const string Arg = "--update";
    /// <summary>새 버전이 올라가는 GitHub 저장소. 올리기는 tools/release.ps1</summary>
    public const string Releases = "https://github.com/munchmon/StreamFall-releases/releases";
    // 짝이 되는 개인 키는 배포하는 PC의 %USERPROFILE%\.streamfall\update-key.pem. 바꾸면 이미 설치된 앱은 더 업데이트되지 않는다
    const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEuPEjaRisBJYMGqRiW2H9+BNe03Se6D8tqqX9l7rHB1hbm/7zK6PLw5dWCiAHeDx+zT5UBOMxm2GM0ixHoqJ1rQ==";
    static readonly TimeSpan Every = TimeSpan.FromHours(6);
    static readonly string Stamp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamFall", "update-checked");
    const string TempName = "StreamFall-update-";

    static Updater Updater => new(Web.Client, Releases, PublicKey);

    /// <summary>설치 파일로 설치한 StreamFall인지. exe만 두고 쓰면 덮어 설치할 수 없어 받는 곳만 안내한다.</summary>
    public static bool Installed { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public static Task<UpdateInfo?> CheckAsync() => Updater.CheckAsync(typeof(Updates).Assembly.GetName().Version!);

    /// <summary>설치 파일을 받아 실행한다. 설치 파일이 exe를 바꿀 수 있게 부른 쪽은 바로 프로그램을 끝내야 한다.</summary>
    /// <param name="quiet">true면 화면에 아무것도 띄우지 않고, false면 진행 막대를 보이고 끝나면 설정 창을 다시 연다</param>
    public static async Task InstallAsync(UpdateInfo info, bool quiet, IProgress<double>? progress = null, Func<Task>? ready = null)
    {
        foreach (var old in Directory.GetDirectories(Path.GetTempPath(), TempName + "*")) // 지난번에 쓴 설치 파일
            try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        using var setup = await Updater.DownloadAsync(info, Directory.CreateTempSubdirectory(TempName).FullName, progress);
        if (ready != null) await ready();
        Process.Start(setup.Name, quiet
            ? ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1"]
            : ["/SILENT", "/NORESTART", "/UPDATE=1", "/REOPEN=1"]);
    }

    /// <summary>자동 업데이트가 켜져 있고 확인한 지 6시간이 지났으면 창 없는 프로세스에 맡긴다.</summary>
    public static void StartIfDue()
    {
        if (!Installed || DateTime.UtcNow - File.GetLastWriteTimeUtc(Stamp) < Every || !MainViewModel.LoadData().AutoUpdate) return;
        Start();
    }

    public static void Start()
    {
        try { Process.Start(Environment.ProcessPath!, Arg); }
        catch (System.ComponentModel.Win32Exception) { } // 하필 exe가 바뀌는 중. 다음에 다시 한다
    }

    /// <summary>--update: 확인하고, 창이나 복사가 없을 때 조용히 설치한다. 실패하면 아무 말 없이 다음 차례를 기다린다.</summary>
    public static async Task RunAsync()
    {
        using var one = new Mutex(false, @"Local\StreamFall.Update", out var first);
        if (!first || !Installed) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Stamp)!);
            File.WriteAllText(Stamp, "");
            if (await CheckAsync() is { } info) await InstallAsync(info, quiet: true, ready: WaitForIdleAsync);
        }
        catch (Exception e) when (e is UpdateException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or TimeoutException) { }
    }

    static async Task WaitForIdleAsync()
    {
        for (var i = 0; Mutex.TryOpenExisting(Setup.WindowMutex, out var busy); i++)
        {
            busy.Dispose();
            if (i >= 360) throw new TimeoutException(); // 30분 넘게 쓰는 중이면 다음에 한다
            await Task.Delay(5000);
        }
    }
}

/// <summary>앱이 인터넷에 접속할 때 함께 쓰는 연결.</summary>
static class Web
{
    // 받는 시간은 Updater와 Feedback이 각자 제한한다. GitHub는 User-Agent가 없는 요청을 거절한다
    public static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "StreamFall" } } };
}
