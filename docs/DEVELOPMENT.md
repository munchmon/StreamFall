# 개발 문서

사용법은 [README](../README.md)에 있습니다.

| 폴더 | 내용 |
|---|---|
| `src/StreamFall.App` | Windows 앱(WPF). 설정 창, 진행 창, 탐색기 연동, 업데이트 |
| `src/StreamFall.Core` | 복사 엔진, 업데이트 검증, 의견 보내기. 화면과 무관한 코드 |
| `src/StreamFall.Agent` | NAS에서 도는 수신 서버(ASP.NET Core) |
| `src/StreamFall.Menu` | Windows 11 우클릭 메뉴(C++) |
| `tests` | xUnit 테스트 |
| `tools` | 설치 파일, 메뉴 패키지, 아이콘, 배포 스크립트 |

## 빌드와 실행

.NET 10 SDK가 필요합니다.

배포 폴더 `publish`를 만드는 명령 두 개(앱은 exe 하나로, 에이전트는 `publish\nas-agent\app`으로):

```powershell
dotnet publish src/StreamFall.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

```powershell
dotnet publish src/StreamFall.Agent -c Release -o publish/nas-agent/app
```

단축키를 켜 두면 `publish\StreamFall.exe`가 실행 중이라 덮어쓸 수 없으니, 설정에서 단축키를 지우고 빌드합니다.

설치 파일 `StreamFall-Setup-버전.exe`는 `tools\make-setup.ps1`로 만듭니다(Inno Setup 6 필요, 구성은 `tools\setup.iss`).
.NET을 함께 담고, 설치할 때 `StreamFall.exe --setup`으로 우클릭 메뉴를 등록하고 제거할 때 `--uninstall`로 모두 지웁니다(`Setup.cs`).
버전은 `StreamFall.App.csproj`의 `Version`만 고치면 됩니다. 배포까지 하려면 아래 "자동 업데이트"의 `tools\release.ps1`을 씁니다.
함께 담는 라이브러리를 바꾸면 `src/StreamFall.App/licenses.txt`도 고칩니다.

`publish\StreamFall.exe`를 실행합니다. 테스트는 `dotnet test`.
`publish` 폴더가 곧 배포본입니다. 사용자용 안내는 `publish\설명서.txt`, NAS 설정 파일은 `publish\nas-agent\compose.yml`이며
이 두 파일은 빌드로 만들어지지 않으니 지우지 마세요.

git에는 `publish\설명서.txt`만 들어 있고 `compose.yml`은 실제 토큰이 있을 수 있어 뺐습니다. 새로 받은 소스에서는
`tools\compose.sample.yml`을 `publish\nas-agent\compose.yml`로 복사하고 위의 두 명령으로 빌드합니다. `compose.yml`의 구성을 고치면 견본도 함께 고칩니다.

## 화면과 탐색기 연동

메인 창은 없습니다. 그냥 실행하면 설정 창(`SettingsWindow`)이 뜨고, 복사는 탐색기에서 시작합니다.

| 시작 방법 | 실행 인자 |
|---|---|
| 우클릭 메뉴 "StreamFall로 붙여넣기", 단축키 | `--paste-to 폴더` (원본은 클립보드의 파일) |
| 보내기 메뉴 | `--dst 폴더 파일…` |

- 세 가지 모두 바로 복사하고, 0.7초 안에 끝나지 않으면 진행 창(`PasteWindow`, `WaterView`)을 띄웁니다. 곧 끝날 것 같으면 2초까지 미룹니다. 끝나면 저절로 닫습니다.
  수위가 진행률, 물줄기 굵기가 속도(이번 복사의 최고 속도 대비)입니다. 실패하면 창을 닫지 않고 이유와 "다시 시도"를 보여 줍니다.
- 대상에 이름이 같고 내용이 다른 파일이 있으면 묻지 않고 덮어씁니다. 이름이 같은 원본이 둘 있으면 시작하지 않습니다.
- 우클릭 메뉴와 단축키는 설정 → "일반", 보내기는 "NAS" 탭에서 켭니다. exe 위치를 옮기면 다시 켜야 합니다.
- 단축키를 켜면 `StreamFall.exe --hotkey`가 로그인할 때 창 없이 실행됩니다. 탐색기나 바탕 화면이 앞에 있을 때만 키를 잡습니다.
- "프롬프트 복사"의 글은 `NasPrompt.cs`에 있습니다. exe 옆의 `nas-agent\compose.yml`을 붙이되 토큰은 가립니다.

Windows 11 메뉴는 서명된 앱 패키지(`src/StreamFall.App/menu.msix`, 소스는 `src/StreamFall.Menu`)로 넣으며 exe 안에 들어 있습니다.
메뉴 코드를 고쳤을 때만 `tools\make-menu.ps1`을 실행한 뒤 앱을 다시 빌드합니다(Visual Studio C++ 도구와 Windows SDK 필요).
서명 인증서 `CN=StreamFall`은 배포하는 PC의 사용자 인증서 저장소에 있습니다. 바뀌면 이미 메뉴를 켠 PC는 메뉴를 껐다 켜야 새 메뉴로 바뀌므로(그 전에는 옛 메뉴가 그대로 동작) 백업해 두세요.

## 복사 방식

자체 병렬 복사(`NativeEngine.cs`)는 원본과 대상의 위치에 따라 다르게 복사합니다.

- 둘 다 PC 안(내장·USB 디스크)이면, 64MB 미만인 파일과 같은 드라이브 안의 복사는 파일마다 Windows의 `CopyFileEx`에 맡기고(`LocalCopy.cs`), 여러 파일을 동시에 돌립니다. 수정 시각과 속성도 옮겨집니다.
- 한쪽이라도 네트워크이거나 64MB 이상을 다른 드라이브로 복사하면 직접 읽고 쓰며, 64MB 이상은 4조각으로 나눠 동시에 보냅니다. PC의 드라이브끼리이고 한쪽이라도 하드디스크면 나누지 않습니다(`PiecesFor`). 수정 시각만 옮깁니다.

README의 속도는 같은 SSD 안에서 탐색기의 복사 기능(진행 창 포함)과 번갈아 5번씩 재어 중앙값을 적은 것입니다. 앞 복사의 쓰기가 남아 있으면 결과가 크게 흔들리므로, 매번 `Write-VolumeCache C`로 비우고 몇 초 쉰 뒤 잽니다. 복사 코드를 고치면 다시 재서 그래프(`docs/images/**/speed.png`)도 고치세요.

## 언어

코드와 XAML에는 한국어를 그대로 적고, 다른 언어는 `src/StreamFall.Core/lang.json`에서 그 한국어를 찾아 바꿉니다(`Lang.cs`).

- C#: `T("복사 실패")`, 값이 들어가면 `F($"{n}개 복사 실패")`. XAML: `{local:Tr '단축키'}`
- 표의 열쇠는 한국어, 값은 [영어, 일본어, 중국어]입니다. 값이 들어가는 자리는 `{0}`으로 적습니다. 한국어를 고치면 열쇠도 고칩니다.
- 빠지거나 남는 번역은 `LangTests`가 잡습니다. AI에게 줄 글은 길어서 `NasPrompt.cs`에 언어별로 있습니다.
- 처음에는 Windows 언어를 따르고(없는 언어면 영어), 설정에서 고르면 그것을 씁니다. 바꾸면 설정 창이 새로 열립니다.
- Windows 11 우클릭 메뉴의 글자는 앱이 `HKCU\Software\StreamFall`의 `Title`에 적고 메뉴 DLL이 읽습니다.
- 설치 화면의 문구는 `tools\setup.iss`에 있습니다. 중국어는 Inno Setup에 번역이 없어 영어로 나옵니다.

## NAS 에이전트 설치

NAS에서 빌드하지 않습니다. PC에서 만든 `publish\nas-agent` 폴더를 올리고 Docker 앱에서 실행만 합니다.

1. 파일을 받을 NAS 폴더를 정합니다. 이 폴더가 Docker 프로젝트 폴더(저장 경로)가 됩니다.
2. `publish\nas-agent` 폴더를 통째로 그 폴더 안에 복사하고, `compose.yml`의 ★1 `STREAMFALL_TOKEN`만 고칩니다.
   compose의 받을 폴더는 `.`(프로젝트 폴더)이고, 에이전트는 그 안에서 `nas-agent/app`을 스스로 찾습니다.
   UGREEN Docker 앱은 compose를 프로젝트 폴더에 저장하고 상대 경로를 그 폴더 기준으로 풉니다(첫 compose의 `./app`이 프로젝트 폴더 안에 생긴 것으로 확인).
   `/volume1/...` 같은 절대 경로는 공유 폴더 표시 이름과 실제 경로가 달라 맞히기 어려워 쓰지 않습니다.
3. NAS의 Docker 앱 → 프로젝트 → 새로 만들기에서, 저장 경로를 1번 폴더로 지정하고 `compose.yml` 내용으로 배포합니다.
4. PC 앱의 "NAS" 탭에 입력합니다.
   - NAS 주소: `http://<NAS 주소>:8722` (밖에서도 쓰려면 NAS의 Tailscale IP)
   - 토큰: ★1에 적은 비밀번호
   - 공유 경로: 1번 폴더가 PC에서 보이는 경로 (예: `Z:\`)
5. "연결 확인"을 누릅니다.

에이전트는 받은 파일을 공유 폴더의 소유자 계정으로 만듭니다(uid/gid를 따로 적을 필요 없음).
대상 폴더가 "공유 경로" 안에 있을 때만 가속 전송을 씁니다. 통신은 암호화하지 않은 HTTP이므로
집 내부망이나 Tailscale 안에서만 쓰고, 8722 포트를 공유기에서 외부로 열지 마세요.

## 저장 위치

- NAS 가속 설정과 마지막 복사 옵션: `%AppData%\StreamFall\streamfall.json`
- 작업 로그: `%LocalAppData%\StreamFall\logs`

## 자동 업데이트

새 버전은 [GitHub Releases](../../../releases)에 올립니다.
0.3.0은 저장소의 옛 이름(`StreamFall-releases`)으로 확인하고 GitHub가 새 주소로 넘겨 줍니다. 옛 이름으로 저장소를 새로 만들면 끊기니 만들지 마세요.

- 확인: 설정 창을 열 때, 그리고 6시간에 한 번(단축키 상주 프로세스 또는 복사가 끝났을 때 `StreamFall.exe --update`를 창 없이 띄웁니다)
- 설치: "자동 업데이트"가 켜져 있으면 창이나 복사가 없을 때 조용히 설치합니다. "설치" 버튼을 누르면 바로 설치하고 설정 창을 다시 엽니다
- 설치 파일로 설치한 경우에만 됩니다(`unins000.exe`가 옆에 있는지로 압니다). exe만 두고 쓰면 받는 곳을 열어 줍니다
- 검증: `latest.json`은 ECDSA P-256으로 서명하고 앱에 넣은 공개 키(`Updates.cs`)로 확인합니다. 설치 파일은 그 안의 SHA-256과 맞을 때만 실행합니다

### 배포

1. `StreamFall.App.csproj`의 `Version`을 올립니다
2. 커밋하고 `git push` 합니다
3. 설치된 모든 PC가 이 버전으로 바뀌므로 테스트한 뒤 실행합니다

```powershell
powershell -ExecutionPolicy Bypass -File tools\release.ps1
```

잘못 올렸으면 고쳐서 더 높은 버전으로 다시 올립니다. 앱은 낮은 버전으로 돌아가지 않습니다.

**서명 키** `%USERPROFILE%\.streamfall\update-key.pem`은 배포하는 PC에만 있습니다. 잃어버리면 이미 설치된 앱을 업데이트할 수 없고,
새어 나가면 가짜 버전에 서명할 수 있습니다. 안전한 곳에 백업하고 저장소나 서버에는 올리지 마세요.

## 의견 보내기

설정 창의 글을 서버로 보냅니다(`Feedback.cs`). 보내는 것은 글뿐이고, 어느 앱의 의견인지 알 수 있게 앞에 `[StreamFall]`을 붙입니다. 서버는 글과 받은 시각만 저장합니다.

## 고쳐서 따로 배포할 때

아래는 원래 프로젝트를 가리키므로 자기 것으로 바꾸세요. 그대로 두면 고친 앱이 원래 버전으로 업데이트되고, 의견도 원래 개발자에게 갑니다.

- `Updates.cs`의 `Releases`와 `PublicKey`, `tools/release.ps1`의 `$repo`. 키는 `dotnet run tools/sign.cs -- keygen 개인키.pem`으로 만듭니다
- `Feedback.cs`의 `Url`, `MainViewModel.cs`의 `Email`
- `menu.msix`와 `menu.cer`: `tools\make-menu.ps1`이 자기 인증서로 다시 만듭니다
