using System.Diagnostics;
using System.Runtime.InteropServices;
using StreamFall.Agent;

// 설정은 환경 변수로 받는다(nas-agent/compose.yml 참고)
var root = Environment.GetEnvironmentVariable("STREAMFALL_ROOT") ?? "/data";
var token = Environment.GetEnvironmentVariable("STREAMFALL_TOKEN") ?? "";
var port = Environment.GetEnvironmentVariable("STREAMFALL_PORT") ?? "8722";

if (token.Length < 8 || token.Contains("여기에"))
{
    Console.Error.WriteLine("STREAMFALL_TOKEN이 설정되지 않았습니다. compose.yml의 토큰 자리에 8자 이상의 비밀번호를 적으세요.");
    return 1;
}

Unix.MatchOwner(root);
AgentApp.Build(root, token, $"http://0.0.0.0:{port}").Run();
return 0;

static class Unix
{
    [DllImport("libc")] static extern uint geteuid();
    [DllImport("libc")] static extern int setgid(uint gid);
    [DllImport("libc")] static extern int setuid(uint uid);
    [DllImport("libc")] static extern uint umask(uint mask);

    /// <summary>
    /// 컨테이너는 보통 root로 뜬다. 그대로 쓰면 받은 파일이 root 소유가 되어 SMB(탐색기)에서 수정·삭제가 안 될 수 있다.
    /// 그래서 공유 폴더의 소유자와 같은 계정으로 내려가서 파일을 만든다. uid/gid를 사람이 찾아 적을 필요가 없게 하려는 것이다.
    /// 실패해도 서버는 그대로 뜬다(그 경우 파일은 root 소유).
    /// </summary>
    public static void MatchOwner(string root)
    {
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            umask(0b000_000_010); // 002: 같은 그룹도 쓸 수 있게
            if (geteuid() != 0) return; // compose에서 user를 직접 지정한 경우
            using var stat = Process.Start(new ProcessStartInfo("stat", ["-c", "%u:%g", root]) { RedirectStandardOutput = true })!;
            var owner = stat.StandardOutput.ReadToEnd().Trim().Split(':');
            stat.WaitForExit();
            var (uid, gid) = (uint.Parse(owner[0]), uint.Parse(owner[1]));
            if (uid == 0) { Console.WriteLine($"{root}의 소유자가 root라서 root로 실행합니다."); return; }
            // 그룹을 먼저 바꿔야 한다(uid를 먼저 내리면 그룹을 바꿀 권한이 사라진다)
            if (setgid(gid) != 0 || setuid(uid) != 0) Console.WriteLine("공유 폴더 소유자 계정으로 전환하지 못해 root로 실행합니다.");
            else Console.WriteLine($"공유 폴더 소유자(uid {uid}, gid {gid})로 실행합니다.");
        }
        catch (Exception e)
        {
            Console.WriteLine($"공유 폴더 소유자를 확인하지 못해 root로 실행합니다: {e.Message}");
        }
    }
}
