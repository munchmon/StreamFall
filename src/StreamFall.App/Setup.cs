using System.Diagnostics;
using System.IO;
using System.Windows;

namespace StreamFall.App;

/// <summary>설치 파일(tools/setup.iss)이 부르는 명령. 창 없이 일을 마치고 끝난다.</summary>
static class Setup
{
    /// <summary>창이나 진행 팝업이 떠 있는 동안 잡고 있는 뮤텍스. 설치·제거 파일이 이것을 보고 먼저 닫으라고 안내한다.</summary>
    public const string WindowMutex = @"Local\StreamFall.Window";

    public static bool IsCommand(string[] args) => args is ["--setup" or "--setup-update" or "--stop-hotkey" or "--uninstall"];

    public static async Task RunAsync(string command)
    {
        if (command is "--setup" or "--setup-update")
        {
            // 업데이트할 때는 꺼 둔 우클릭 메뉴를 다시 켜지 않는다
            if ((command == "--setup" || ExplorerMenu.RegisteredExe != null) && await ExplorerMenu.RegisterAsync(mayAsk: command == "--setup") is { } error)
                Warn(F($"우클릭 메뉴를 등록하지 못했습니다.\n{error}\n\nStreamFall의 설정 → [일반] 탭에서 우클릭 메뉴를 켜면 다시 할 수 있습니다."));
            if (Hotkey.Current is { } g) Hotkey.Set(g); // 쓰던 단축키가 새로 설치한 exe를 부르게 한다
            return;
        }

        if (command == "--uninstall")
        {
            Hotkey.Set(null);
            // 0.3.1까지 있던 보내기 메뉴의 바로가기
            foreach (var lnk in Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "StreamFall - *.lnk")) File.Delete(lnk);
            var error = await ExplorerMenu.UnregisterAsync() ?? await ExplorerMenu.UntrustAsync();
            if (error != null) Warn(F($"우클릭 메뉴를 모두 지우지 못했습니다.\n{error}"));
        }

        // exe 파일을 바꾸거나 지울 수 있게 상주 프로세스가 끝나기를 기다린다
        Hotkey.Stop();
        foreach (var p in Process.GetProcessesByName("StreamFall"))
            if (p.Id != Environment.ProcessId) p.WaitForExit(3000);
    }

    static void Warn(string message) => MessageBox.Show(message, "StreamFall", MessageBoxButton.OK, MessageBoxImage.Warning);
}
