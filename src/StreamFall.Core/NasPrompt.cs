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
        var safe = compose != null && TokenLine().IsMatch(compose)
            ? TokenLine().Replace(compose, "$1\"" + Pick("여기에_토큰을_적으세요", "PUT_YOUR_TOKEN_HERE", "ここにトークンを書く", "在此填写令牌") + "\"").Trim() : null;
        return Pick(Korean(agentFolder, safe), English(agentFolder, safe), Japanese(agentFolder, safe), Chinese(agentFolder, safe));
    }

    static string Pick(params string[] words) => words[Lang.Index];

    static string Korean(string agentFolder, string? compose)
    {
        var body = compose ?? "(파일을 읽지 못했습니다. nas-agent 폴더의 compose.yml을 열어 토큰만 지우고 보여 달라고 해 주세요.)";
        return $"""
            제 NAS에 "StreamFall 에이전트"를 설치하려고 합니다. 저는 초보자이니 한 번에 한 단계씩 안내하고, 제가 했다고 하면 다음 단계로 넘어가 주세요.

            [무엇인가요]
            PC에서 보낸 작은 파일을 묶어서 받아 주는 NAS용 프로그램이고, Docker로 실행합니다.

            [먼저 저에게 물어볼 것]
            1. NAS 제조사와 모델
            2. NAS에 Docker 앱이 있는지
            3. 파일을 받을 NAS 폴더가 제 PC에서 어떤 경로로 보이는지 (예: Z:\백업)

            [설치 순서]
            1. PC의 {agentFolder} 폴더를 통째로 "받을 폴더" 안에 복사합니다.
            2. 복사한 nas-agent\compose.yml을 메모장으로 열어 STREAMFALL_TOKEN 값을 비밀번호(8자 이상)로 바꿉니다. StreamFall 설정의 NAS 탭에서 토큰 [만들기]를 누르면 안전한 값이 만들어지고 복사됩니다.
            3. NAS의 Docker 앱에서 프로젝트를 만듭니다. 이름은 streamfall, 저장 경로는 "받을 폴더"(nas-agent 폴더가 아니라 그 바깥 폴더), 내용은 2번의 compose.yml.
            4. 실행한 뒤 streamfall-agent 컨테이너가 "실행 중"인지 확인합니다.
            5. StreamFall 설정의 NAS 탭에 입력합니다.
               NAS 주소: http://NAS의 IP:8722
               토큰: 2번에서 정한 비밀번호
               공유 경로: "받을 폴더"가 PC에서 보이는 경로
            6. [연결 확인]을 누릅니다.

            [꼭 지킬 것]
            - 토큰을 이 대화에 적으라고 하지 마세요.
            - 공유기에서 8722 포트를 인터넷으로 열게 하지 마세요. 밖에서 쓰려면 Tailscale 같은 VPN을 써야 합니다.
            - 기존 파일이나 다른 컨테이너를 지우게 하지 마세요.
            - 잘 안 되면 컨테이너 로그를 보여 달라고 해 주세요.

            [compose.yml 내용]
            {body}
            """;
    }

    static string English(string agentFolder, string? compose)
    {
        var body = compose ?? "(The file could not be read. Ask me to open compose.yml in the nas-agent folder, remove only the token, and show it to you.)";
        return $"""
            I want to install the "StreamFall agent" on my NAS. I am a beginner, so guide me one step at a time and move on only when I say I have done it.

            [What it is]
            A program for the NAS that receives small files bundled together by my PC. It runs with Docker.

            [Ask me these first]
            1. The make and model of my NAS
            2. Whether the NAS has a Docker app
            3. The path, as seen from my PC, of the NAS folder that will receive files (for example Z:\backup)

            [Installation steps]
            1. Copy the whole {agentFolder} folder from my PC into the "receiving folder".
            2. Open the copied nas-agent\compose.yml in Notepad and change the value of STREAMFALL_TOKEN to a password of 8 or more characters. The [Create] button next to the token on the NAS tab of StreamFall's settings makes a safe one and copies it.
            3. Create a project in the NAS's Docker app. Name: streamfall. Path: the "receiving folder" (not nas-agent itself, but the folder that contains it). Content: the compose.yml from step 2.
            4. Start it and check that the streamfall-agent container is running.
            5. Fill in the NAS tab of StreamFall's settings.
               NAS address: http://<IP of the NAS>:8722
               Token: the password from step 2
               Shared folder: the path of the "receiving folder" as seen from my PC
            6. Press [Test connection].

            [Rules]
            - Do not ask me to type the token into this chat.
            - Do not have me open port 8722 to the internet on my router. To use it from outside, I should use a VPN such as Tailscale.
            - Do not have me delete existing files or other containers.
            - If something goes wrong, ask to see the container log.

            [compose.yml]
            {body}
            """;
    }

    static string Japanese(string agentFolder, string? compose)
    {
        var body = compose ?? "(ファイルを読み取れませんでした。nas-agent フォルダーの compose.yml を開き、トークンだけを消して見せるように頼んでください。)";
        return $"""
            私の NAS に「StreamFall エージェント」を導入したいです。初心者なので一度に一段階ずつ案内し、私が「できた」と言ったら次へ進んでください。

            [これは何か]
            PC から送った小さなファイルをまとめて受け取る NAS 用のプログラムで、Docker で動きます。

            [最初に私に聞くこと]
            1. NAS のメーカーと機種
            2. NAS に Docker アプリがあるか
            3. ファイルを受け取る NAS のフォルダーが、私の PC からどのパスで見えるか (例: Z:\backup)

            [導入の手順]
            1. PC の {agentFolder} フォルダーを丸ごと「受け取るフォルダー」の中にコピーする。
            2. コピーした nas-agent\compose.yml をメモ帳で開き、STREAMFALL_TOKEN の値を 8 文字以上のパスワードに変える。StreamFall の設定の NAS タブで、トークンの [作成] を押すと安全な値が作られてコピーされる。
            3. NAS の Docker アプリでプロジェクトを作る。名前は streamfall、保存先は「受け取るフォルダー」(nas-agent ではなく、その一つ上のフォルダー)、内容は手順 2 の compose.yml。
            4. 起動して、streamfall-agent コンテナーが実行中か確認する。
            5. StreamFall の設定の NAS タブに入力する。
               NAS のアドレス: http://NAS の IP:8722
               トークン: 手順 2 で決めたパスワード
               共有フォルダー: 「受け取るフォルダー」の PC から見たパス
            6. [接続確認] を押す。

            [必ず守ること]
            - トークンをこの会話に書かせないでください。
            - ルーターで 8722 番ポートをインターネットに公開させないでください。外から使うには Tailscale などの VPN を使います。
            - 既存のファイルやほかのコンテナーを削除させないでください。
            - うまくいかないときは、コンテナーのログを見せるように言ってください。

            [compose.yml の内容]
            {body}
            """;
    }

    static string Chinese(string agentFolder, string? compose)
    {
        var body = compose ?? "(无法读取文件。请让我打开 nas-agent 文件夹中的 compose.yml，只删除令牌后给你看。)";
        return $"""
            我想在我的 NAS 上安装“StreamFall 代理”。我是新手，请一次只指导一步，等我说完成后再进行下一步。

            [这是什么]
            一个在 NAS 上运行的程序，用来接收电脑打包发送的小文件，通过 Docker 运行。

            [请先问我]
            1. NAS 的品牌和型号
            2. NAS 上是否有 Docker 应用
            3. 接收文件的 NAS 文件夹在我的电脑上显示为什么路径 (例如 Z:\backup)

            [安装步骤]
            1. 将电脑上的 {agentFolder} 文件夹整个复制到“接收文件夹”中。
            2. 用记事本打开复制后的 nas-agent\compose.yml，把 STREAMFALL_TOKEN 的值改成 8 个字符以上的密码。在 StreamFall 设置的 NAS 选项卡中点击令牌旁的 [生成]，会生成安全的值并复制。
            3. 在 NAS 的 Docker 应用中新建项目。名称为 streamfall，存放路径为“接收文件夹”(不是 nas-agent 文件夹，而是它的上一级)，内容为第 2 步的 compose.yml。
            4. 启动后，确认 streamfall-agent 容器正在运行。
            5. 在 StreamFall 设置的 NAS 选项卡中填写：
               NAS 地址：http://NAS 的 IP:8722
               令牌：第 2 步中设定的密码
               共享路径：“接收文件夹”在电脑上显示的路径
            6. 点击 [测试连接]。

            [必须遵守]
            - 不要让我把令牌写在这个对话里。
            - 不要让我在路由器上把 8722 端口开放到互联网。如需从外部使用，应使用 Tailscale 等 VPN。
            - 不要让我删除现有文件或其他容器。
            - 如果不成功，请让我提供容器日志。

            [compose.yml 内容]
            {body}
            """;
    }
}
