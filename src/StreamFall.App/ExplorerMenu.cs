using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32;

namespace StreamFall.App;

/// <summary>
/// 폴더 빈 곳 우클릭 메뉴의 "StreamFall로 붙여넣기".
/// Windows 11 새 메뉴의 첫 화면에는 서명된 앱 패키지만 항목을 넣을 수 있어, exe에 넣어 둔 menu.msix를 설치한다
/// (소스는 src/StreamFall.Menu). Windows 10에서는 레지스트리 항목으로 충분하다.
/// </summary>
static class ExplorerMenu
{
    const string ClassicKey = @"Software\Classes\Directory\Background\shell\StreamFall";
    const string AppKey = @"Software\StreamFall";
    static string Title => T("StreamFall로 붙여넣기");
    static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>메뉴가 부르는 exe의 경로. 등록되어 있지 않으면 null.</summary>
    public static string? RegisteredExe
    {
        get
        {
            if (IsWindows11)
            {
                uint count = 0, length = 0;
                GetPackagesByPackageFamily("StreamFall.Menu_33903e0v4dmee", ref count, 0, ref length, 0); // 뒤의 값은 서명자 CN=StreamFall에서 정해진다
                using var key = Registry.CurrentUser.OpenSubKey(AppKey);
                return count > 0 && key?.GetValue("Exe") is string exe && File.Exists(exe) ? exe : null;
            }
            using var cmd = Registry.CurrentUser.OpenSubKey(ClassicKey + @"\command");
            return cmd?.GetValue("") is string line && line.Split('"') is [_, var path, ..] && File.Exists(path) ? path : null;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetPackagesByPackageFamily(string family, ref uint count, nint names, ref uint length, nint buffer);

    /// <summary>등록하고 성공하면 null, 실패하면 사용자에게 보여 줄 이유를 돌려준다.</summary>
    /// <param name="mayAsk">false면 관리자 권한을 묻지 않는다. 서명 인증서가 바뀌어 물어야 하는 경우에는 전에 넣은 메뉴를 그대로 둔다</param>
    public static async Task<string?> RegisterAsync(bool mayAsk = true)
    {
        var exe = Environment.ProcessPath!;
        if (!IsWindows11)
        {
            using var key = Registry.CurrentUser.CreateSubKey(ClassicKey);
            key.SetValue("", Title);
            key.SetValue("Icon", exe);
            using var cmd = key.CreateSubKey("command");
            cmd.SetValue("", $"\"{exe}\" --paste-to \"%V\"");
            return null;
        }

        using (var cert = X509CertificateLoader.LoadCertificate(Resource("menu.cer")))
        {
            if (!IsTrusted(cert))
            {
                if (!mayAsk)
                {
                    WriteSettings(exe);
                    return null;
                }
                // 이 PC가 menu.msix의 서명을 믿게 한다. 이 단계만 관리자 권한이 필요하고 PC마다 한 번이면 된다.
                var (code, _) = await PowerShell(
                    "$s = New-Object Security.Cryptography.X509Certificates.X509Store 'TrustedPeople','LocalMachine'; $s.Open('ReadWrite'); " +
                    $"$s.Add((New-Object Security.Cryptography.X509Certificates.X509Certificate2 (,[Convert]::FromBase64String('{Convert.ToBase64String(cert.RawData)}'))))",
                    admin: true);
                if (code != 0 || !IsTrusted(cert)) return T("인증서를 설치하지 못했습니다. 관리자 권한 확인 창에서 '예'를 눌러야 합니다.");
            }
        }

        WriteSettings(exe);
        var msix = Path.Combine(Path.GetTempPath(), $"streamfall-menu-{Environment.ProcessId}.msix");
        try
        {
            File.WriteAllBytes(msix, Resource("menu.msix"));
            var (code, error) = await PowerShell($"Add-AppxPackage -Path '{msix.Replace("'", "''")}' -ForceUpdateFromAnyVersion -ForceApplicationShutdown");
            if (code != 0) return error;
        }
        finally { File.Delete(msix); }
        Registry.CurrentUser.DeleteSubKeyTree(ClassicKey, false); // 예전 버전이 '추가 옵션 표시'에 넣은 항목과 겹치지 않게
        return null;
    }

    /// <summary>메뉴 DLL이 읽는 값.</summary>
    static void WriteSettings(string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(AppKey);
        key.SetValue("Exe", exe);
        key.SetValue("Title", Title);
    }

    /// <summary>언어를 바꿨을 때 이미 등록된 메뉴의 글자도 바꾼다.</summary>
    public static void UpdateTitle()
    {
        if (RegisteredExe is null) return;
        using var key = Registry.CurrentUser.CreateSubKey(IsWindows11 ? AppKey : ClassicKey);
        key.SetValue(IsWindows11 ? "Title" : "", Title);
    }

    public static async Task<string?> UnregisterAsync()
    {
        Registry.CurrentUser.DeleteSubKeyTree(ClassicKey, false);
        if (!IsWindows11) return null;
        var (code, error) = await PowerShell("Get-AppxPackage StreamFall.Menu | Remove-AppxPackage");
        if (code != 0) return error;
        Registry.CurrentUser.DeleteSubKeyTree(AppKey, false);
        return null;
    }

    /// <summary>등록할 때 설치한 인증서를 지운다. 관리자 권한을 한 번 묻는다.</summary>
    public static async Task<string?> UntrustAsync()
    {
        // 예전 버전이 다른 인증서를 넣었을 수도 있어 이름으로 찾아 모두 지운다
        const string subject = "CN=StreamFall";
        static bool Any()
        {
            using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadOnly);
            return store.Certificates.Any(c => c.Subject == subject);
        }
        if (!Any()) return null;
        await PowerShell($"Get-ChildItem Cert:\\LocalMachine\\TrustedPeople | Where-Object Subject -eq '{subject}' | Remove-Item", admin: true);
        return Any() ? T("인증서를 지우지 못했습니다. 관리자 권한 확인 창에서 '예'를 눌러야 합니다.") : null;
    }

    static bool IsTrusted(X509Certificate2 cert)
    {
        using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, cert.Thumbprint, false).Count > 0;
    }

    static byte[] Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    static async Task<(int Code, string Error)> PowerShell(string script, bool admin = false)
    {
        script = "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; "
            + "try { " + script + " } catch { [Console]::Out.Write($_.Exception.Message); exit 1 }";
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        if (admin) (info.UseShellExecute, info.Verb, info.WindowStyle) = (true, "runas", ProcessWindowStyle.Hidden);
        else
        {
            (info.CreateNoWindow, info.RedirectStandardOutput, info.StandardOutputEncoding) = (true, true, Encoding.UTF8);
            info.Environment.Remove("PSModulePath"); // PowerShell 7에서 앱을 켰으면 7용 모듈 경로가 섞여 Appx 모듈을 못 찾는다
        }
        try
        {
            using var p = Process.Start(info)!;
            var output = admin ? "" : await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return (p.ExitCode, output.Trim());
        }
        catch (System.ComponentModel.Win32Exception e) { return (-1, e.Message); } // 관리자 권한 창에서 '아니요'
    }
}
