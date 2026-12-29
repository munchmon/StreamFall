using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using StreamFall.Core;
using StreamFall.Core.Engines;

namespace StreamFall.App;

public partial class MainViewModel : ObservableObject
{
    static readonly string DataPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StreamFall", "streamfall.json");
    static readonly string LogDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamFall", "logs");

    public static AppData LoadData() => AppData.Load(DataPath);
    readonly AppData _data = LoadData();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly Stopwatch _clock = new();
    JobContext? _ctx;
    CancellationTokenSource? _cts;
    double _speed, _lastTime;
    long _lastBytes;

    // ---- 이번 작업. 실행 인자로 받는다 ----
    readonly List<string> _sources = [];
    string _destination = "";
    string? _logPath;

    // ---- 복사 옵션 ----
    [ObservableProperty] private int _engineIndex;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ThreadsText))] private double _threads = 16;
    [ObservableProperty] private int _retries = 3;
    [ObservableProperty] private int _waitSeconds = 5;
    [ObservableProperty] private bool _verify;
    [ObservableProperty] private bool _autoUpdate;
    public string ThreadsText => F($"{Threads:0}개");

    // ---- NAS 가속 설정 ----
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AgentStatus))] private string _agentUrl = "";
    [ObservableProperty] private string _agentToken = "";
    [ObservableProperty] private string _agentShareRoot = "";

    // ---- 실행 상태 ----
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TaskbarState))]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand), nameof(StopCommand))]
    private bool _isRunning;
    /// <summary>방금 작업이 문제없이 끝났다.</summary>
    public bool Done { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PauseText), nameof(TaskbarState))] private bool _isPaused;
    [ObservableProperty] private bool _isScanning;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TaskbarValue), nameof(PopupTitle))] private double _percent;
    [ObservableProperty] private string _filesText = "";
    [ObservableProperty] private string _bytesText = "";
    [ObservableProperty] private string _speedText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PopupTitle))] private string _etaText = "";
    /// <summary>설정 창 아래쪽의 알림(단축키 등록 결과, 실패한 이유).</summary>
    [ObservableProperty] private string _notice = "";

    public string Version { get; } = "StreamFall " + typeof(MainViewModel).Assembly.GetName().Version?.ToString(3);
    public int FailCount { get; private set; }

    public string[] EngineNames { get; } = [T("자동 (권장)"), "robocopy", T("자체 병렬 복사"), T("NAS 가속")];
    /// <summary>사용자가 중지를 눌러 끝났다.</summary>
    public bool Stopped => _cts?.IsCancellationRequested == true;
    public bool EndsSoon => _ctx?.Progress.EndsSoon(_clock.Elapsed.TotalSeconds) == true;

    // ---- 붙여넣기 진행 팝업 ----
    double _peak;
    /// <summary>물줄기 굵기(0~1). 이번 복사의 최고 속도에 대한 지금 속도의 비율이고, 아직 속도를 모르면 중간이다.</summary>
    public double Flow => _peak > 0 ? _speed / _peak : 0.5;
    public string PopupTitle => FailTitle.Length > 0 ? $"{FailTitle} - StreamFall" : EtaText.Length > 0 ? $"{Math.Floor(Percent):0}% · {EtaText} - StreamFall" : $"{Math.Floor(Percent):0}% - StreamFall";
    /// <summary>실패 화면의 제목과 이유.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PopupTitle))] private string _failTitle = "";
    [ObservableProperty] private string _failDetail = "";
    CopyFailure? _firstFailure;
    /// <summary>무엇을 어디로 보내는지. 팝업에 마우스를 올리면 보인다.</summary>
    public string JobText
    {
        get
        {
            if (_sources.Count == 0) return "";
            var name = Path.GetFileName(_sources[0]) is { Length: > 0 } n ? n : _sources[0];
            return $"{Others(name, _sources.Count - 1)} → {_destination}";
        }
    }

    static string Others(string name, int more) => more > 0 ? F($"{name} 외 {more:N0}개") : name;

    /// <summary>작업 표시줄 아이콘의 진행률(0~1)</summary>
    public double TaskbarValue => Percent / 100;
    public TaskbarItemProgressState TaskbarState =>
        !IsRunning ? TaskbarItemProgressState.None : IsPaused ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.Normal;
    public string PauseText => IsPaused ? T("계속") : T("일시정지하기");

    public MainViewModel()
    {
        (AgentUrl, AgentToken, AgentShareRoot) = (_data.Agent.Url, _data.Agent.Token, _data.Agent.ShareRoot);
        var o = _data.Options; // 마지막에 쓴 복사 옵션
        (EngineIndex, Threads, Retries, WaitSeconds, Verify) = ((int)o.Engine, Math.Clamp(o.Threads, 1, 64), o.Retries, o.WaitSeconds, o.Verify);
        AutoUpdate = _data.AutoUpdate;
        _timer.Tick += (_, _) => Render();
    }

    // ---- 언어 ----

    public string[] Languages { get; } = [.. Lang.All.Select(l => l.Name)];
    /// <summary>언어를 바꿨다. 이미 만든 글자는 바뀌지 않으므로 설정 창이 자신을 새로 연다.</summary>
    public event Action? LanguageChanged;
    public int LanguageIndex
    {
        get => Lang.Index;
        set
        {
            if (value < 0 || value == Lang.Index) return;
            _data.Language = Lang.All[value].Culture;
            Lang.Use(_data.Language);
            ExplorerMenu.UpdateTitle();
            LanguageChanged?.Invoke();
        }
    }

    // ---- 원본/대상 지정 ----

    void AddSources(IEnumerable<string> paths)
    {
        foreach (var raw in paths)
        {
            // "D:\" 같은 드라이브 루트는 끝의 \를 지우면 뜻이 달라지므로 그대로 둔다
            var p = raw.Length > 3 ? raw.TrimEnd('\\') : raw;
            if (p.Length > 0 && !_sources.Contains(p, StringComparer.OrdinalIgnoreCase)) _sources.Add(p);
        }
    }

    /// <summary>실행 인자를 반영한다. 대상을 고르다 취소했으면 false.</summary>
    public bool ApplyArgs(string[] args)
    {
        // 탐색기가 "Z:\" 를 넘기면 끝 따옴표가 값에 섞여 들어온다
        static string Clean(string p)
        {
            p = p.TrimEnd('"');
            return p.EndsWith(':') ? p + "\\" : p;
        }
        var paths = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is "--dst" or "--paste-to") _destination = i + 1 < args.Length ? Clean(args[++i]) : "";
            else paths.Add(Clean(args[i]));
        }
        AddSources(paths);
        if (_destination.Length == 0) _destination = PickFolder() ?? ""; // 파일을 exe 아이콘에 끌어다 놓은 경우
        return _destination.Length > 0;
    }

    static string? PickFolder()
    {
        var dlg = new OpenFolderDialog { Title = T("파일을 보낼 폴더를 고르세요") };
        return dlg.ShowDialog() == true ? dlg.FolderName : null;
    }

    // ---- 실행 ----

    CopyJob BuildJob() => new()
    {
        Sources = [.. _sources], Destination = _destination.Trim(), Engine = (EngineKind)EngineIndex,
        Threads = (int)Threads, Retries = Math.Max(0, Retries), WaitSeconds = Math.Max(0, WaitSeconds), Verify = Verify,
    };

    AgentSettings Agent => new(AgentUrl.Trim(), AgentToken.Trim(), AgentShareRoot.Trim());

    /// <summary>NAS 설정과 복사 옵션을 저장한다. 연결 확인할 때와 설정 창을 닫을 때 불린다.</summary>
    public void SaveData()
    {
        _data.Agent = Agent;
        _data.AutoUpdate = AutoUpdate;
        _data.Options = BuildJob() with { Sources = [], Destination = "" };
        try { _data.Save(DataPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(F($"설정을 저장하지 못했습니다.\n{e.Message}"), "StreamFall", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>복사하고 결과를 Done, Stopped, FailTitle에 남긴다.</summary>
    public async Task RunAsync()
    {
        (Done, _logPath) = (false, null);
        OnPropertyChanged(nameof(HasLog));
        // 단축키와 우클릭 메뉴는 탐색기에서 복사(Ctrl+C)해 둔 파일을 보낸다. '다시 시도' 때도 여기서 다시 본다
        if (_sources.Count == 0 && Clipboard.ContainsFileDropList()) AddSources(Clipboard.GetFileDropList().Cast<string>());
        if (_sources.Count == 0)
        {
            (FailTitle, FailDetail) = (T("복사할 파일 없음"), T("탐색기에서 파일을 복사(Ctrl+C)한 뒤 다시 시도하세요."));
            return;
        }
        var job = BuildJob();
        if (Plan.Validate(job) is { } problem)
        {
            (FailTitle, FailDetail) = (T("복사 실패"), problem);
            return;
        }

        Directory.CreateDirectory(LogDir);
        _logPath = Path.Combine(LogDir, $"{DateTime.Now:yyyyMMdd-HHmmss}.log");
        OnPropertyChanged(nameof(HasLog));
        using var log = new StreamWriter(_logPath, false, Encoding.UTF8);
        _cts = new();
        var ctx = _ctx = new JobContext
        {
            Ct = _cts.Token,
            Log = line => { lock (log) log.WriteLine($"{DateTime.Now:HH:mm:ss} {line}"); },
        };

        FailCount = 0;
        (_speed, _lastTime, _lastBytes) = (0, 0, 0);
        (_peak, _firstFailure, Percent, FailTitle) = (0, null, 0, "");
        (IsRunning, IsPaused) = (true, false);
        _clock.Restart();
        _timer.Start();
        var agent = Agent;
        var result = await Task.Run(() => JobRunner.RunAsync(job, agent, ctx));
        _timer.Stop();
        Render();

        (IsRunning, IsPaused, IsScanning) = (false, false, false);
        Done = result.Ok;
        (SpeedText, EtaText) = ("", "");
        FailTitle = result.Ok ? "" : FailCount > 0 ? F($"{FailCount:N0}개 복사 실패") : T("복사 실패");
        FailDetail = _firstFailure is { } first
            ? $"{Others(Path.GetFileName(first.Path), FailCount - 1)}\n{first.Reason.Split('(')[0].TrimEnd()}" // 괄호 속 설명은 '자세히'의 로그에 있다
            : result.Summary;
        // 마지막 줄은 로그 파일에도 남도록 ctx.Log로 적는다
        var took = _clock.Elapsed.ToString(@"h\:mm\:ss");
        ctx.Log(result.Ok ? F($"모두 끝났습니다. {result.Summary} (걸린 시간 {took})")
            : result.Stopped ? F($"중지했습니다. 다시 붙여넣으면 이미 복사한 파일은 건너뛰고 이어서 보냅니다. (걸린 시간 {took})")
            : F($"끝났지만 문제가 있습니다. {result.Summary} (걸린 시간 {took}) — 위의 '실패' 줄을 확인하세요. '다시 시도'를 누르면 못 보낸 파일만 다시 보냅니다."));
    }

    public bool HasLog => _logPath != null;
    public void OpenLog() => Process.Start("notepad.exe", [_logPath!]);

    [RelayCommand(CanExecute = nameof(IsRunning))]
    void Pause()
    {
        if (_ctx is null) return;
        if (IsPaused) _ctx.Pause.Resume(); else _ctx.Pause.Pause();
        IsPaused = !IsPaused;
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    void Stop()
    {
        _cts?.Cancel();
        _ctx?.Pause.Resume();
    }

    void Render()
    {
        if (_ctx is null) return;
        var p = _ctx.Progress;
        long total = Interlocked.Read(ref p.BytesTotal), filesTotal = Interlocked.Read(ref p.FilesTotal);
        var done = Math.Min(Interlocked.Read(ref p.BytesDone), total);
        var filesDone = Math.Min(Interlocked.Read(ref p.FilesDone), filesTotal);

        IsScanning = IsRunning && filesTotal == 0;
        Percent = total > 0 ? 100.0 * done / total : filesTotal > 0 ? 100.0 * filesDone / filesTotal : 0;
        FilesText = F($"{filesDone:N0} / {filesTotal:N0}개");
        BytesText = $"{Size(done)} / {Size(total)}";

        var now = _clock.Elapsed.TotalSeconds;
        if (now - _lastTime >= 0.3)
        {
            var inst = Math.Max(0, done - _lastBytes) / (now - _lastTime);
            _speed = _speed == 0 ? inst : _speed * 0.7 + inst * 0.3; // 숫자가 튀지 않게 완만하게 반영
            (_lastTime, _lastBytes) = (now, done);
            _peak = Math.Max(_peak, _speed);
        }
        SpeedText = IsPaused ? T("일시정지") : $"{Size((long)_speed)}/s";
        EtaText = !IsPaused && _speed > 1024 ? Core.Text.Eta((total - done) / _speed) : "";

        // 실패는 엔진마다 기록 방식이 달라서 여기서 한 형식으로 로그에 남긴다
        while (p.Failures.TryDequeue(out var f))
        {
            FailCount++;
            _firstFailure ??= f;
            _ctx.Log(F($"실패: {f.Path} — {f.Reason}"));
        }
    }

    static string Size(long bytes) => Core.Text.Size(bytes);

    // ---- NAS 가속 ----

    public string AgentStatus => string.IsNullOrWhiteSpace(AgentUrl) ? T("NAS 가속 · 사용 안 함") : T("NAS 가속 · 사용");
    [ObservableProperty] private string _agentResult = T("세 칸을 채운 뒤 확인하세요");

    [RelayCommand]
    async Task TestAgentAsync()
    {
        SaveData();
        if (Agent.Url.Length == 0) { AgentResult = T("NAS 주소를 먼저 입력하세요"); return; }
        AgentResult = T("확인하는 중…");
        AgentResult = await AgentEngine.CheckAsync(Agent)
            ?? (Agent.ShareRoot.Length > 0 ? T("연결됐습니다") : T("연결됐습니다. 공유 경로도 입력해야 NAS 가속을 씁니다"));
    }

    /// <summary>안전한 토큰을 만들어 칸에 채우고 클립보드에 복사한다.</summary>
    [RelayCommand]
    void NewToken()
    {
        if (AgentToken.Length > 0 && MessageBox.Show(T("지금 토큰을 새 토큰으로 바꿀까요?\nNAS의 compose.yml도 같은 값으로 바꿔야 다시 연결됩니다."),
                "StreamFall", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        AgentToken = RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789", 24);
        AgentResult = Copy(AgentToken) ? T("토큰을 만들어 복사했습니다. NAS의 compose.yml에 붙여넣으세요") : T("토큰을 만들었지만 복사하지 못했습니다");
    }

    public string Prompt { get; } = BuildPrompt();
    [ObservableProperty] private string _promptStatus = T("AI에게 붙여넣으세요");

    static string BuildPrompt()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "nas-agent");
        string? compose = null;
        try { compose = File.ReadAllText(Path.Combine(folder, "compose.yml")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // exe만 따로 둔 경우
        // AI에게 보낼 글이라 Windows 계정 이름이 든 경로를 줄여 쓴다
        return NasPrompt.Build(folder.Replace(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "%LocalAppData%", StringComparison.OrdinalIgnoreCase), compose);
    }

    [RelayCommand]
    void CopyPrompt() => PromptStatus = Copy(Prompt) ? T("복사했습니다") : T("복사하지 못했습니다");

    static bool Copy(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch (System.Runtime.InteropServices.COMException) { return false; } // 다른 프로그램이 클립보드를 쓰는 중
    }

    // ---- 업데이트 ----

    UpdateInfo? _update;
    bool _installing;
    [ObservableProperty] private string _updateStatus = "";
    [ObservableProperty] private string _updateButton = T("업데이트 확인");
    public bool CanAutoUpdate => Updates.Installed;
    public string AutoUpdateText => Updates.Installed ? T("새 버전이 나오면 알아서 설치") : T("설치 파일로 설치했을 때만 됩니다");

    [RelayCommand]
    Task UpdateAsync() => _update is { } info ? InstallAsync(info) : CheckUpdateAsync();

    /// <summary>새 버전을 확인한다. 설정 창을 열 때와 "업데이트 확인"을 누를 때 불린다.</summary>
    public async Task CheckUpdateAsync()
    {
        UpdateStatus = T("확인하는 중…");
        try
        {
            _update = await Updates.CheckAsync();
            UpdateStatus = _update is null ? T("최신 버전입니다") : F($"새 버전 {_update.Version}이 나왔습니다");
            if (_update != null) UpdateButton = Updates.Installed ? T("설치") : T("받으러 가기");
        }
        catch (UpdateException e) { UpdateStatus = e.Message; }
    }

    async Task InstallAsync(UpdateInfo info)
    {
        if (!Updates.Installed) { Open(Updates.Releases + "/latest"); return; }
        try
        {
            await Updates.InstallAsync(info, quiet: false, new Progress<double>(p => UpdateStatus = F($"받는 중 {p:P0}")), () =>
            {
                ((App)Application.Current).ReleaseWindowMutex();
                return Task.CompletedTask;
            });
            _installing = true;
            Application.Current.MainWindow.Close();
        }
        catch (Exception e) when (e is UpdateException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { UpdateStatus = e.Message; }
    }

    /// <summary>설정 창을 닫을 때, 찾아 둔 새 버전을 자동 업데이트에 맡긴다.</summary>
    public void UpdateOnClose()
    {
        if (_update != null && AutoUpdate && Updates.Installed && !_installing && !UpdateCommand.IsRunning) Updates.Start();
    }

    // ---- 의견 보내기, 연락처 ----

    public const string Email = "munchmon90@gmail.com";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SendFeedbackCommand)), NotifyPropertyChangedFor(nameof(FeedbackCount))] private string _feedbackText = "";
    [ObservableProperty] private string _feedbackStatus = T("익명으로 글만 보내집니다");
    public string FeedbackCount => $"{FeedbackText.Length} / {Feedback.MaxLength}";
    bool CanSendFeedback => !string.IsNullOrWhiteSpace(FeedbackText);

    [RelayCommand(CanExecute = nameof(CanSendFeedback))]
    async Task SendFeedbackAsync()
    {
        FeedbackStatus = T("보내는 중…");
        var sent = FeedbackText;
        var error = await Feedback.SendAsync(Web.Client, sent);
        FeedbackStatus = error ?? T("보냈습니다. 고맙습니다");
        if (error is null && FeedbackText == sent) FeedbackText = ""; // 보내는 동안 더 쓴 글은 남긴다
    }

    [RelayCommand]
    void Contact() => Open("mailto:" + Email);

    [RelayCommand]
    void Licenses()
    {
        var path = Path.Combine(Path.GetTempPath(), "StreamFall-licenses.txt");
        using (var from = typeof(App).Assembly.GetManifestResourceStream("licenses.txt")!)
        using (var to = File.Create(path)) from.CopyTo(to);
        Process.Start("notepad.exe", [path]);
    }

    void Open(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) 
        {
            var target = address.Replace("mailto:", "");
            Notice = F($"열 수 있는 프로그램이 없습니다: {target}");
        }
    }

    // ---- 탐색기 연동 ----

    [ObservableProperty] private bool _menuOn;
    [ObservableProperty] private string _menuStatus = "";
    [ObservableProperty] private string _sendToTitle = "";
    [ObservableProperty] private string _sendToNames = "";

    static string SendToDir => Environment.GetFolderPath(Environment.SpecialFolder.SendTo);

    /// <summary>우클릭 메뉴와 보내기 메뉴의 실제 등록 상태를 다시 읽는다. 설정 창이 앞에 올 때마다 불린다.</summary>
    public void Refresh()
    {
        if (!ToggleMenuCommand.IsRunning)
        {
            var exe = ExplorerMenu.RegisteredExe;
            MenuOn = exe != null;
            MenuStatus = exe is null ? T("등록되지 않음") : exe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ? T("등록됨") : T("등록됨 (다른 폴더의 StreamFall)");
        }
        var names = Directory.GetFiles(SendToDir, "StreamFall - *.lnk").Select(Path.GetFileNameWithoutExtension).ToList();
        SendToTitle = F($"보내기 항목 {names.Count}개");
        SendToNames = names.Count > 0 ? string.Join(", ", names) : T("자주 보내는 폴더를 추가하세요");
    }

    [RelayCommand]
    async Task ToggleMenuAsync()
    {
        Notice = "";
        MenuStatus = MenuOn ? T("해제하는 중…") : T("등록하는 중… 관리자 권한을 물으면 '예'를 누르세요");
        var error = MenuOn ? await ExplorerMenu.UnregisterAsync() : await ExplorerMenu.RegisterAsync();
        if (error != null) Notice = F($"우클릭 메뉴를 바꾸지 못했습니다: {error}");
    }

    /// <summary>단축키 칸의 글자. 키를 누르는 동안에는 지금 눌린 키를, 평소에는 등록된 단축키를 보여 준다.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HotkeyKeys), nameof(HotkeyName))] private string _hotkeyText = "";
    public string[] HotkeyKeys => HotkeyText.Split('+');
    public string HotkeyName => F($"단축키 {HotkeyText}");
    [ObservableProperty] private string _hotkeyHint = "";

    public void ShowHotkey()
    {
        (HotkeyText, HotkeyHint) = (Hotkey.Current is { } g ? Hotkey.Text(g) : T("없음"), T("눌러서 새 조합 입력"));
    }

    /// <summary>단축키 칸에서 누른 키를 바로 등록한다. 쓸 수 없는 키면 이유를 알리고 false.</summary>
    public bool SetHotkey(Key key, ModifierKeys modifiers)
    {
        // 글자 키나 Delete 같은 키 하나만 잡으면 탐색기에서 그 키를 못 쓰게 된다
        if ((modifiers & ~ModifierKeys.Shift) == 0 && key is < Key.F1 or > Key.F24)
        {
            HotkeyText = modifiers == 0 ? $"{key}" : $"Shift+{key}";
            Notice = F($"{HotkeyText}: Ctrl, Alt, Win 중 하나와 함께 누르세요.");
            return false;
        }
        var gesture = new KeyGesture(key, modifiers);
        HotkeyText = Hotkey.Text(gesture);
        if (!Hotkey.IsFree(gesture)) { Notice = F($"{HotkeyText}: 다른 프로그램이나 Windows가 이미 쓰는 키입니다. 다른 키를 누르세요."); return false; }
        Hotkey.Set(gesture);
        ShowHotkey();
        Notice = F($"단축키 {HotkeyText}을(를) 등록했습니다.");
        return true;
    }

    public void ClearHotkey()
    {
        var had = Hotkey.Current != null;
        Hotkey.Set(null);
        ShowHotkey();
        Notice = had ? T("단축키를 삭제했습니다.") : "";
    }

    [RelayCommand]
    void AddSendTo()
    {
        if (PickFolder() is not { } dst) return;
        var name = Path.GetFileName(dst.TrimEnd('\\'));
        if (name.Length == 0) name = dst.Replace(":", "").Replace("\\", "");
        // .lnk를 만드는 가장 짧은 방법이 Windows 기본 COM 개체(WScript.Shell)다
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(Path.Combine(SendToDir, $"StreamFall - {name}.lnk"));
        shortcut.TargetPath = Environment.ProcessPath!;
        // 경로가 \로 끝나면 닫는 따옴표가 이스케이프되므로 \를 하나 더 붙인다
        shortcut.Arguments = $"--dst \"{dst}{(dst.EndsWith('\\') ? "\\" : "")}\"";
        shortcut.Save();
        Refresh();
    }

    [RelayCommand]
    void OpenSendTo() => Process.Start(new ProcessStartInfo(SendToDir) { UseShellExecute = true });
}
