using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using StreamFall.Core;

namespace StreamFall.App;

public partial class App : Application
{
    /// <summary>
    /// 강조색을 맑은 파랑으로 바꾼다. 내장 Fluent 테마는 Windows 강조색 7단계로 만든 브러시를 컨트롤들이 직접 물고 있어서
    /// 리소스 덮어쓰기로는 바뀌지 않는다. 그래서 테마 사전 안의 브러시 색 자체를 같은 단계의 파랑으로 바꾼다.
    /// shortcut: 실행 중에 Windows 밝게/어둡게를 바꾸면 테마가 새로 로드되어 강조색이 Windows 색으로 돌아간다. 앱을 다시 켜면 된다.
    /// </summary>
    static void Recolor(ResourceDictionary dict)
    {
        static Color Rgb(Color c) => Color.FromRgb(c.R, c.G, c.B);
        var swap = new Dictionary<Color, Color>
        {
            [Rgb(SystemColors.AccentColorLight3)] = Color.FromRgb(0xB5, 0xD4, 0xF4),
            [Rgb(SystemColors.AccentColorLight2)] = Color.FromRgb(0x85, 0xB7, 0xEB),
            [Rgb(SystemColors.AccentColorLight1)] = Color.FromRgb(0x5B, 0x9F, 0xE3),
            [Rgb(SystemColors.AccentColor)] = Color.FromRgb(0x00, 0x5F, 0xB8),
            [Rgb(SystemColors.AccentColorDark1)] = Color.FromRgb(0x00, 0x5F, 0xB8),
            [Rgb(SystemColors.AccentColorDark2)] = Color.FromRgb(0x00, 0x52, 0x9F),
            [Rgb(SystemColors.AccentColorDark3)] = Color.FromRgb(0x00, 0x3F, 0x7A),
        };
        void Walk(ResourceDictionary d)
        {
            foreach (var m in d.MergedDictionaries) Walk(m);
            foreach (var key in d.Keys.Cast<object>().ToList())
            {
                if (d[key] is not SolidColorBrush b || !swap.TryGetValue(Rgb(b.Color), out var n)) continue;
                var color = Color.FromArgb(b.Color.A, n.R, n.G, n.B);
                if (b.IsFrozen) d[key] = new SolidColorBrush(color) { Opacity = b.Opacity };
                else b.Color = color;
            }
        }
        Walk(dict);
    }

    /// <summary>Windows가 어두운 테마면 설정 창의 색도 어둡게 바꾼다.</summary>
    void UseDarkColors()
    {
        if (TryFindResource("TextFillColorPrimaryBrush") is not SolidColorBrush { Color.R: > 128 }) return; // 글자가 밝으면 어두운 테마
        foreach (var (key, rgb) in new[]
        {
            ("PageBrush", "#1B1B1F"), ("CardBrush", "#28282E"), ("KeyBrush", "#35353D"), ("LineBrush", "#9A9AA8"),
            ("SoftLineBrush", "#45454F"), ("InkBrush", "#F1F1F5"), ("SubBrush", "#B0B0BC"), ("BlueBrush", "#2F86D8"),
        }) Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(rgb));
    }

    /// <summary>설정 창에서 누른 업데이트가 끝나고 설치 파일이 붙여 주는 인자.</summary>
    const string Reopened = "--updated";
    Mutex? _window; // 프로그램이 끝날 때까지 잡아 둔다

    /// <summary>업데이트를 실행하기 직전에 놓는다. 설치 파일이 이 프로그램을 보고 "먼저 닫으라"고 묻지 않게 한다.</summary>
    public void ReleaseWindowMutex() => _window?.Dispose();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Hotkey.Arg, ..]) // 창 없이 떠 있으면서 탐색기 단축키를 기다린다
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!Hotkey.RunResident(() => Dispatcher.BeginInvoke(() => Shutdown()))) { Shutdown(); return; }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) }; // 확인 간격은 StartIfDue가 지킨다
            timer.Tick += (_, _) => Updates.StartIfDue();
            timer.Start();
            return;
        }
        if (e.Args is [Updates.Arg])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await Updates.RunAsync(); }
            finally { Shutdown(); }
            return;
        }
        Lang.Use(MainViewModel.LoadData().Language);
        if (Setup.IsCommand(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try { await Setup.RunAsync(e.Args[0]); }
            finally { Shutdown(); }
            return;
        }
        _window = new Mutex(false, Setup.WindowMutex);
        // 설명이 긴 툴팁을 다 읽을 수 있게 표시 시간을 기본 5초에서 30초로 늘린다
        ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(30000));

        void Theme() { Recolor(Resources); UseDarkColors(); }

        var vm = new MainViewModel();
        if (e.Args is [] or [Reopened]) // 그냥 실행하면 설정 창이 전부다
        {
            Theme();
            if (e.Args.Length > 0) vm.Notice = F($"{vm.Version}(으)로 업데이트했습니다.");
            var settings = new SettingsWindow { DataContext = vm };
            if (e.Args.Length > 0) ShowInFront(settings); else settings.Show();
            _ = vm.CheckUpdateAsync();
            return;
        }

        // 단축키, 우클릭 메뉴(--paste-to), '보내기'(--dst와 파일 경로)는 바로 복사하고, 금방 끝나지 않을 때만 진행 팝업을 띄운다.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (!vm.ApplyArgs(e.Args)) { Shutdown(); return; }
        PasteWindow? popup = null;
        void Popup()
        {
            if (popup != null) return;
            Theme(); // 창을 띄울 때만 필요하다. 먼저 하면 그만큼 복사가 늦게 시작된다
            popup = new PasteWindow { DataContext = vm };
            ShowInFront(popup);
        }
        while (true)
        {
            var copy = vm.RunAsync();
            await Task.WhenAny(copy, Task.Delay(700));
            // 창을 만드는 0.5초 동안은 복사가 끝나도 프로그램을 닫지 못하므로, 곧 끝날 복사에는 띄우지 않는다
            while (!copy.IsCompleted && vm.EndsSoon) await Task.WhenAny(copy, Task.Delay(100));
            if (!copy.IsCompleted) Popup();
            await copy;
            if (vm.Done || vm.Stopped) { Updates.StartIfDue(); Shutdown(); return; }

            Popup();
            if (!await popup!.ShowFailureAsync()) { Shutdown(); return; }
        }
    }

    /// <summary>탐색기 쪽에서 실행된 프로그램의 창은 그냥 띄우면 다른 창 뒤에 숨을 수 있어 잠깐 맨 위로 올린다.</summary>
    static void ShowInFront(Window window)
    {
        window.Topmost = true;
        window.Show();
        window.Activate();
        window.Topmost = false;
    }
}
