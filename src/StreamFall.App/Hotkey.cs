using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.CSharp.RuntimeBinder;
using Microsoft.Win32;

namespace StreamFall.App;

/// <summary>
/// 탐색기 단축키. 로그인할 때 "StreamFall.exe --hotkey 키"가 창 없이 떠서, 탐색기나 바탕 화면이 앞에 있는 동안만 키를 잡는다.
/// 그래서 다른 프로그램의 같은 단축키(예: 브라우저의 Ctrl+Shift+V)는 건드리지 않는다.
/// 시작 프로그램 레지스트리 값이 곧 설정이므로 따로 저장하지 않는다.
/// </summary>
static class Hotkey
{
    public const string Arg = "--hotkey";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "StreamFall";
    const string StopEvent = @"Local\StreamFall.Hotkey.Stop", OneInstance = @"Local\StreamFall.Hotkey";
    const int Id = 1;
    static readonly KeyGestureConverter Converter = new();

    public static KeyGesture? Current
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(Name) is not string cmd || cmd.IndexOf(Arg, StringComparison.Ordinal) is var i && i < 0) return null;
            try { return Converter.ConvertFromInvariantString(cmd[(i + Arg.Length)..].Trim()) as KeyGesture; }
            catch (Exception e) when (e is NotSupportedException or ArgumentException) { return null; }
        }
    }

    public static string Text(KeyGesture g) => Converter.ConvertToInvariantString(g)!;

    /// <summary>단축키를 바꾼다. null이면 끈다. 떠 있던 상주 프로세스는 끝내고 새 키로 다시 띄운다.</summary>
    public static void Set(KeyGesture? g)
    {
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (g is null) run.DeleteValue(Name, false);
            else run.SetValue(Name, $"\"{Environment.ProcessPath}\" {Arg} {Text(g)}");
        }
        Stop();
        if (g != null) Process.Start(Environment.ProcessPath!, Arg);
    }

    /// <summary>떠 있는 상주 프로세스에 끝내라고 알린다. 설정은 그대로여서 다음 로그인 때 다시 뜬다.</summary>
    public static void Stop()
    {
        if (EventWaitHandle.TryOpenExisting(StopEvent, out var stop)) using (stop) stop.Set();
    }

    /// <summary>다른 프로그램이 이미 전역으로 잡아 둔 키인지 잠깐 잡아 봐서 확인한다.</summary>
    public static bool IsFree(KeyGesture g) => Grab(g) && UnregisterHotKey(0, Id);

    static bool Grab(KeyGesture g) =>
        RegisterHotKey(0, Id, (uint)g.Modifiers | 0x4000 /* MOD_NOREPEAT */, (uint)KeyInterop.VirtualKeyFromKey(g.Key));

    // ---- 상주 프로세스 ----

    static WinEventProc? _onForeground; // 네이티브가 들고 있는 동안 수거되지 않게 잡아 둔다
    static Mutex? _mutex;
    static bool _grabbed;

    /// <summary>상주를 시작한다. 켜져 있는 단축키가 없거나 이미 떠 있으면 false.</summary>
    public static bool RunResident(Action quit)
    {
        _mutex = new Mutex(false, OneInstance);
        try { if (!_mutex.WaitOne(5000)) return false; } // 키를 바꾸는 중이면 앞 프로세스가 끝나기를 기다린다
        catch (AbandonedMutexException) { } // 앞 프로세스가 강제로 끝났다. 뮤텍스는 이미 넘겨받았다
        var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopEvent);
        if (Current is not { } gesture) return false;
        ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => quit(), null, Timeout.Infinite, true);

        void Follow(nint window)
        {
            var explorer = IsExplorer(window);
            if (explorer == _grabbed) return;
            _grabbed = explorer ? Grab(gesture) : !UnregisterHotKey(0, Id);
        }
        ComponentDispatcher.ThreadFilterMessage += (ref MSG msg, ref bool handled) =>
        {
            if (msg.message != 0x0312 /* WM_HOTKEY */) return;
            handled = true;
            if (FolderOf(GetForegroundWindow()) is { } dir) Process.Start(Environment.ProcessPath!, ["--paste-to", dir]);
            else SystemSounds.Beep.Play(); // '내 PC'처럼 파일을 넣을 수 없는 곳
        };
        _onForeground = (_, _, window, _, _, _, _) => Follow(window);
        SetWinEventHook(3, 3 /* EVENT_SYSTEM_FOREGROUND */, 0, _onForeground, 0, 0, 0);
        Follow(GetForegroundWindow());
        return true;
    }

    static string ClassOf(nint window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    static bool IsDesktop(nint window) => ClassOf(window) is "Progman" or "WorkerW";
    static bool IsExplorer(nint window) => IsDesktop(window) || ClassOf(window) == "CabinetWClass";

    /// <summary>탐색기 창에서 지금 보고 있는 폴더(탭이 여러 개면 앞에 있는 탭). 실제 폴더가 아니면 null.</summary>
    static string? FolderOf(nint window)
    {
        if (IsDesktop(window)) return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var activeTab = FindWindowEx(window, 0, "ShellTabWindowClass", null); // 앞에 있는 탭이 항상 첫 번째다. Windows 10에는 없다
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            dynamic windows = shell.Windows();
            for (var i = 0; i < windows.Count; i++)
            {
                dynamic? w = windows.Item(i);
                if (w is null || (nint)(long)w.HWND != window) continue;
                if (activeTab != 0 && TabOf((object)w) != activeTab) continue;
                string path = w.Document.Folder.Self.Path;
                return Directory.Exists(path) ? path : null;
            }
        }
        catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException) { } // 그 사이 창이 닫혔다
        return null;
    }

    static nint TabOf(object explorerWindow)
    {
        var topLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        var iid = typeof(IShellBrowser).GUID;
        ((IServiceProvider)explorerWindow).QueryService(ref topLevelBrowser, ref iid, out var browser);
        ((IShellBrowser)browser).GetWindow(out var tab);
        return tab;
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider
    {
        void QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser // 첫 메서드만 쓴다
    {
        void GetWindow(out nint window);
    }

    delegate void WinEventProc(nint hook, uint ev, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
}
