# StreamFall

**한국어** · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

PC에서 NAS로 파일을 빠르게 복사하는 Windows 프로그램. 특히 **작은 파일이 많을 때** 여러 개를 동시에 보내 시간을 줄인다.
탐색기에서 `Ctrl+C`로 복사하고, 받을 폴더에서 **우클릭 → StreamFall로 붙여넣기**를 누르면 끝이다.

<p>
  <img src="docs/images/progress-1.png" width="250" alt="복사 진행 창 26%">
  <img src="docs/images/progress-2.png" width="250" alt="복사 진행 창 45%">
  <img src="docs/images/progress-3.png" width="250" alt="복사 진행 창 61%">
</p>

물이 차오른 높이가 진행률, 물줄기의 굵기가 속도다. 금방 끝나는 복사는 창을 띄우지 않고, 다 끝나면 창이 저절로 닫힌다.

## 특징

- **탐색기에서 바로:** 우클릭 메뉴, 단축키, "보내기" 메뉴로 시작한다. 따로 여는 메인 창이 없다
- **이어서 보내기:** 크기와 수정 시각이 같은 파일은 건너뛴다. 끊겨도 다시 붙여넣으면 남은 것만 보낸다
- **지우지 않음:** 복사만 한다. 원본이나 대상의 파일을 지우는 기능이 없다
- **실패는 분명하게:** 못 보낸 파일이 있으면 창을 닫지 않고 이유를 보여 주며, 그 파일만 다시 보낼 수 있다
- **네 가지 언어:** 한국어, 영어, 일본어, 중국어(간체). 처음에는 Windows 언어를 따르고 설정에서 바꿀 수 있다
- **원본과 비교(선택):** 복사한 파일을 다시 읽어 원본과 똑같은지 확인한다

> 대상에 이름이 같고 내용이 다른 파일이 있으면 **묻지 않고 덮어쓴다.**

## 설치

[Releases](../../releases/latest)에서 `StreamFall-Setup-버전.exe`를 받아 실행한다. Windows 10(1809 이상) · 11, 64비트용이다.

- Windows 11에서는 우클릭 메뉴용 인증서를 넣느라 관리자 권한을 한 번 묻는다
- 코드 서명 인증서가 없어 Windows가 "알 수 없는 게시자"라고 경고할 수 있다
- 이후 업데이트는 자동이다(설정에서 끌 수 있음)

## 사용법

1. 탐색기에서 보낼 파일이나 폴더를 복사(`Ctrl+C`)한다
2. 받을 폴더의 빈 곳을 우클릭해 **StreamFall로 붙여넣기**를 고른다. 설정에서 정한 단축키를 눌러도 된다

진행 창에 마우스를 올리면 일시정지 버튼이 나오고, 창을 닫으면 복사를 중지한다.

<p>
  <img src="docs/images/settings.png" width="330" alt="설정: 일반">
  <img src="docs/images/settings-nas.png" width="330" alt="설정: NAS">
</p>

## 복사 엔진

| 엔진 | 방식 | NAS 설치 |
|---|---|---|
| 자동 (권장) | NAS 가속을 쓸 수 있으면 쓰고, 아니면 자체 병렬 복사 | |
| 자체 병렬 복사 | 작은 파일은 여러 개를 동시에, 64MB 이상은 4조각으로 나눠 동시에 | 불필요 |
| NAS 가속 | 작은 파일을 한 줄기로 묶어 NAS의 수신 프로그램으로 전송 | Docker 필요 |
| robocopy | Windows 기본 복사 도구를 실행 | 불필요 |

## NAS 가속 설치 (선택)

NAS에서 Docker를 쓸 수 있을 때만 해당한다. 없어도 복사는 된다.

1. 파일을 받을 NAS 폴더를 정하고, `%LocalAppData%\Programs\StreamFall\nas-agent` 폴더를 통째로 그 안에 복사한다
2. 복사한 `nas-agent/compose.yml`의 `STREAMFALL_TOKEN`을 추측하기 어려운 비밀번호로 바꾼다. 설정의 **만들기** 버튼이 안전한 값을 만들어 준다
3. NAS의 Docker 앱에서 프로젝트를 만든다. 저장 경로는 1번 폴더(`nas-agent`의 바깥 폴더), 내용은 `compose.yml`
4. StreamFall 설정의 **NAS** 탭에 주소(`http://NAS주소:8722`), 토큰, 1번 폴더가 PC에서 보이는 경로를 넣고 **연결 확인**을 누른다

> 통신이 암호화되지 않는다. 집 안 네트워크나 Tailscale 같은 VPN 안에서만 쓰고, **8722 포트를 인터넷에 열지 않는다.**

## 개인정보

파일은 PC에서 대상 폴더(NAS)로만 간다. 그 밖에 인터넷을 쓰는 곳은 둘뿐이다.

- **업데이트 확인:** 설정 창을 열 때, 그리고 자동 업데이트가 켜져 있으면 6시간에 한 번 GitHub에 접속한다
- **의견 보내기:** 직접 보낼 때만. 쓴 글만 익명으로 보낸다

설정은 `%AppData%\StreamFall`, 복사 기록은 `%LocalAppData%\StreamFall\logs`에 저장된다. NAS 토큰은 설정 파일에 암호화 없이 저장된다.

## 직접 빌드하기

[.NET 10 SDK](https://dotnet.microsoft.com/download)가 필요하다. 구조, 설치 파일 만들기, 배포는 [개발 문서](docs/DEVELOPMENT.md)에 있다.

```powershell
dotnet run --project src/StreamFall.App
dotnet test
```

## 기여

혼자 만드는 프로젝트라 코드 기여(Pull Request)는 받지 않는다. 버그 제보와 의견은 [Issues](../../issues)나 앱의 "의견 보내기"로 언제든 환영한다.

## 라이선스

[GPL-3.0-or-later](LICENSE). 함께 배포하는 오픈소스의 라이선스는 [licenses.txt](src/StreamFall.App/licenses.txt)에 있다.
