using System.ComponentModel;
using System.Net.Sockets;

namespace StreamFall.Core;

/// <summary>로그와 화면에 쓰는 글을 사람이 읽기 쉬운 말로 만든다.</summary>
public static class Text
{
    public static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{v:0} B" : $"{v:0.0} {units[i]}";
    }

    /// <summary>남은 시간을 말로. 분 단위 이상은 올림해서 실제보다 짧게 말하지 않는다.</summary>
    public static string Eta(double seconds)
    {
        if (seconds < 60) return F($"약 {Math.Max(1, Math.Ceiling(seconds)):0}초 남음");
        var minutes = (long)Math.Ceiling(seconds / 60);
        if (minutes < 60) return F($"약 {minutes}분 남음");
        return minutes % 60 == 0 ? F($"약 {minutes / 60}시간 남음") : F($"약 {minutes / 60}시간 {minutes % 60}분 남음");
    }

    /// <summary>
    /// 오류를 읽기 쉬운 사유로 바꾼다. .NET의 오류 문구는 영어뿐이라, 자주 나오는 Windows 오류 번호는 쉬운 말로 직접 적고
    /// 나머지는 Windows가 주는 문구(Windows 언어를 따른다)를 쓴다.
    /// </summary>
    public static string Reason(Exception e)
    {
        if (e is HttpRequestException or SocketException)
        {
            var inner = e.GetBaseException();
            // 연결 자체가 안 된 경우. 연결됐다가 끊긴 경우(reset/aborted)는 아래의 '응답 없이 끊김'으로 보낸다
            if (inner is SocketException s && s.SocketErrorCode is not (SocketError.ConnectionReset or SocketError.ConnectionAborted))
                return F($"NAS 에이전트에 연결하지 못했습니다({Win32(s.NativeErrorCode)})");
            if (e is Engines.AgentReplyException) return e.Message;
            if (inner is System.Security.Authentication.AuthenticationException)
                return T("주소가 https:// 로 되어 있습니다. 에이전트는 http:// 로만 받습니다");
            // 포트는 열려 있는데 바로 끊기는 경우. Docker는 컨테이너 안에서 듣는 프로그램이 없어도 포트를 받아 준 뒤 끊는다.
            // 원문을 덧붙여 둔다. 사람이 읽을 일은 드물지만 원인을 좁힐 때 필요하다
            return F($"포트에는 연결됐지만 응답 없이 끊겼습니다. NAS의 컨테이너 로그에서 에이전트가 제대로 시작됐는지 확인하세요 (원문: {inner.Message})");
        }
        if (e is TaskCanceledException) return T("응답이 없습니다(시간 초과)");
        if (e is UriFormatException) return T("주소 형식이 올바르지 않습니다(예: http://100.64.0.10:8722)");
        // 0x8007xxxx 꼴이면 아래 16비트가 Windows 오류 번호다
        return ((uint)e.HResult >> 16) == 0x8007 ? Win32(e.HResult & 0xFFFF) : e.Message;
    }

    static string Win32(int code) => code switch
    {
        2 or 3 => T("파일이나 폴더를 찾을 수 없습니다"),
        5 => T("접근 권한이 없습니다(읽기 전용이거나 권한이 부족함)"),
        19 => T("쓰기 금지된 디스크입니다"),
        32 or 33 => T("다른 프로그램이 이 파일을 사용 중입니다"),
        39 or 112 => T("대상 디스크의 남은 공간이 부족합니다"),
        53 or 67 => T("네트워크 경로를 찾을 수 없습니다(NAS 연결을 확인하세요)"),
        59 or 64 or 121 or 1231 => T("네트워크 연결이 끊겼습니다"),
        80 or 183 => T("같은 이름이 이미 있습니다"),
        123 or 161 => T("파일 이름이나 경로가 올바르지 않습니다"),
        206 => T("경로가 너무 깁니다"),
        1326 => T("NAS 로그인 정보가 맞지 않습니다"),
        10060 => T("응답이 없습니다(시간 초과)"),
        10061 => T("상대가 연결을 거부했습니다(에이전트가 꺼져 있거나 주소·포트가 다름)"),
        _ => new Win32Exception(code).Message.TrimEnd('.', ' ', '\r', '\n'),
    };
}
