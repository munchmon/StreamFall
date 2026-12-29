using System.Text.RegularExpressions;

namespace StreamFall.Core;

/// <summary>NAS 에이전트 설치를 도와 달라고 AI에게 붙여넣을 글. 사용자의 토큰은 절대 넣지 않는다.</summary>
public static partial class NasPrompt
{
    [GeneratedRegex(@"(STREAMFALL_TOKEN[ \t]*[:=][ \t]*)[^\r\n]*")] private static partial Regex TokenLine();

    /// <param name="compose">compose.yml 내용. 없으면 null</param>
    public static string Build(string agentFolder, string? compose)
    {
        // 토큰 줄을 못 알아보면 가리지 못한 것일 수 있으므로 내용을 통째로 뺀다
        var body = compose != null && TokenLine().IsMatch(compose)
            ? TokenLine().Replace(compose, "$1\"여기에_토큰을_적으세요\"").Trim()
            : "(파일을 읽지 못했습니다. nas-agent 폴더의 compose.yml을 열어 토큰만 지우고 보여 달라고 해 줘.)";
        return $"""
            내 NAS에 "StreamFall 에이전트"를 설치하려고 해. 나는 초보자니까 한 번에 한 단계씩 안내하고, 내가 했다고 하면 다음 단계로 넘어가 줘.

            [이게 뭐야]
            PC에서 보낸 작은 파일을 묶어서 받아 주는 NAS용 프로그램이고, Docker로 실행해.

            [먼저 나에게 물어볼 것]
            1. NAS 제조사와 모델
            2. NAS에 Docker 앱이 있는지
            3. 파일을 받을 NAS 폴더가 내 PC에서 어떤 경로로 보이는지 (예: Z:\백업)

            [설치 순서]
            1. PC의 {agentFolder} 폴더를 통째로 "받을 폴더" 안에 복사한다.
            2. 복사한 nas-agent\compose.yml을 메모장으로 열어 STREAMFALL_TOKEN 값을 비밀번호(8자 이상)로 바꾼다. StreamFall 설정의 NAS 탭에서 토큰 [만들기]를 누르면 안전한 값이 만들어지고 복사된다.
            3. NAS의 Docker 앱에서 프로젝트를 만든다. 이름은 streamfall, 저장 경로는 "받을 폴더"(nas-agent 폴더가 아니라 그 바깥 폴더), 내용은 2번의 compose.yml.
            4. 실행한 뒤 streamfall-agent 컨테이너가 "실행 중"인지 확인한다.
            5. StreamFall 설정의 NAS 탭에 입력한다.
               NAS 주소: http://NAS의 IP:8722
               토큰: 2번에서 정한 비밀번호
               공유 경로: "받을 폴더"가 PC에서 보이는 경로
            6. [연결 확인]을 누른다.

            [꼭 지킬 것]
            - 토큰을 이 대화에 적으라고 하지 마.
            - 공유기에서 8722 포트를 인터넷으로 열게 하지 마. 밖에서 쓰려면 Tailscale 같은 VPN을 써야 해.
            - 기존 파일이나 다른 컨테이너를 지우게 하지 마.
            - 잘 안 되면 컨테이너 로그를 보여 달라고 해.

            [compose.yml 내용]
            {body}
            """;
    }
}
