using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace StreamFall.App;

public partial class SettingsWindow : Window
{
    readonly HookProc _hookProc; // 네이티브가 들고 있는 동안 수거되지 않게 잡아 둔다
    nint _hook;
    uint _held;
    bool _reopening;

    public SettingsWindow()
    {
        Fonts.Apply(this);
        InitializeComponent();
        _hookProc = OnKey;
        Deactivated += (_, _) => Unhook();
        Closed += (_, _) => Unhook();
        Activated += (_, _) => Vm.Refresh();
        Closing += (_, _) => { Vm.SaveData(); if (!_reopening) Vm.UpdateOnClose(); };
        MaxHeight = SystemParameters.WorkArea.Height; // 화면보다 길면 안쪽을 스크롤한다
        Loaded += (_, _) =>
        {
            Vm.LanguageChanged += () => Dispatcher.BeginInvoke(Reopen); // 고르기 상자가 닫힌 뒤에
            Vm.ShowHotkey();
            TokenHidden.Password = Vm.AgentToken;
            Vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Vm.AgentToken) && TokenHidden.Password != Vm.AgentToken) TokenHidden.Password = Vm.AgentToken;
            };
        };
    }

    /// <summary>바뀐 언어로 같은 자리에 창을 새로 연다. 쓰던 의견은 옮긴다.</summary>
    void Reopen()
    {
        if (_reopening) return;
        _reopening = true;
        Vm.SaveData();
        var vm = new MainViewModel { FeedbackText = Vm.FeedbackText };
        var next = new SettingsWindow { DataContext = vm, WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top };
        Application.Current.MainWindow = next;
        next.Show();
        next.LanguageBox.Focus();
        Close();
        _ = vm.CheckUpdateAsync();
    }

    MainViewModel Vm => (MainViewModel)DataContext;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        base.OnKeyDown(e);
    }

    async void Menu_Toggled(object? sender, EventArgs e)
    {
        if (!Vm.ToggleMenuCommand.IsRunning) await Vm.ToggleMenuCommand.ExecuteAsync(null);
        Vm.Refresh();
    }

    // PasswordBox는 값을 바인딩할 수 없어 직접 옮긴다
    void Token_Changed(object sender, RoutedEventArgs e) => Vm.AgentToken = TokenHidden.Password;

    // 단축키 칸에 있는 동안만 키보드 훅으로 키를 읽는다.
    // 다른 프로그램이 이미 전역 단축키로 잡은 조합은 일반 KeyDown으로는 오지 않아서, 눌러도 아무 반응이 없어 보이기 때문이다.
    void Hotkey_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Unhook();
        (Vm.HotkeyText, Vm.HotkeyHint, Vm.Notice) = (T("키를 누르세요…"), T("Esc 취소 · Delete, Backspace 삭제"), "");
        _hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _hookProc, GetModuleHandle(null), 0);
    }

    void Hotkey_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Unhook();
        Vm.ShowHotkey();
    }

    void Unhook()
    {
        if (_hook != 0) UnhookWindowsHookEx(_hook);
        (_hook, _held) = (0, 0);
    }

    nint OnKey(int code, nint message, ref KeyInfo info)
    {
        if (code < 0) return CallNextHookEx(0, code, message, ref info);
        var down = message is 0x100 or 0x104; // WM_KEYDOWN, WM_SYSKEYDOWN
        var key = KeyInterop.KeyFromVirtualKey((int)info.Vk);
        var modifier = ModifierOf(key);
        // Ctrl, Shift 등은 그대로 흘려보내면서 지금 눌린 것만 보여 준다. 이 키 자신은 아직 상태에 반영되기 전이라 따로 더하고 뺀다
        var mods = Held(0x11, ModifierKeys.Control) | Held(0x12, ModifierKeys.Alt) | Held(0x10, ModifierKeys.Shift)
            | Held(0x5B, ModifierKeys.Windows) | Held(0x5C, ModifierKeys.Windows);
        if (modifier != 0)
        {
            mods = down ? mods | modifier : mods & ~modifier;
            if (down) Vm.HotkeyText = new ModifierKeysConverter().ConvertToInvariantString(mods) + "+…";
            else if (mods == 0 && Vm.HotkeyText.EndsWith('…')) Vm.ShowHotkey(); // 조합을 완성하지 않고 손을 뗐다
            return CallNextHookEx(0, code, message, ref info);
        }
        if (mods == 0 && (key is Key.Escape or Key.Delete or Key.Back))
        {
            // 초점이 바탕으로 나가면 Hotkey_LostFocus가 훅을 풀고 등록된 키를 다시 보여 준다
            if (down) Dispatcher.BeginInvoke(() =>
            {
                if (key != Key.Escape) Vm.ClearHotkey();
                Page.Focus();
            });
            return 1;
        }
        // 칸 이동, 창 전환, 창 닫기에 쓰는 키는 원래 동작을 남겨 둔다
        if (key is Key.Tab or Key.Escape || key == Key.F4 && mods == ModifierKeys.Alt) return CallNextHookEx(0, code, message, ref info);
        if (!down) _held = 0;
        else if (_held != info.Vk) // 누르고 있을 때의 반복 입력은 한 번으로 친다
        {
            _held = info.Vk;
            Dispatcher.BeginInvoke(() => { if (Vm.SetHotkey(key, mods)) Page.Focus(); }); // 등록했으면 입력을 마친다
        }
        return 1; // 다른 프로그램의 단축키가 실행되지 않게 여기서 멈춘다
    }

    static ModifierKeys Held(int vk, ModifierKeys modifier) => GetAsyncKeyState(vk) < 0 ? modifier : 0;

    static ModifierKeys ModifierOf(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => ModifierKeys.Control,
        Key.LeftShift or Key.RightShift => ModifierKeys.Shift,
        Key.LeftAlt or Key.RightAlt => ModifierKeys.Alt,
        Key.LWin or Key.RWin => ModifierKeys.Windows,
        _ => 0,
    };

    [StructLayout(LayoutKind.Sequential)]
    struct KeyInfo { public uint Vk, Scan, Flags, Time; public nint Extra; }

    delegate nint HookProc(int code, nint message, ref KeyInfo info);
    [DllImport("user32.dll")] static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint message, ref KeyInfo info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string? name);
}
