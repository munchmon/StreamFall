# StreamFall

**한국어** · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

**여러 파일을 한꺼번에, 빠르게 복사하세요.**

파일이 수천 개 든 폴더를 옮기며 한참 기다려 보셨나요? StreamFall은 여러 파일을 동시에 복사해 그 시간을 줄여 주는 무료 Windows 프로그램입니다.
새로 배울 것은 없습니다. 평소처럼 `Ctrl+C`로 복사하고, 받을 폴더에서 **우클릭 → StreamFall로 붙여넣기**만 누르세요.

**[⬇ 무료로 내려받기](../../releases/latest)** · Windows 10/11 · 광고와 회원 가입 없음

<img src="docs/images/paste.png" width="850" alt="탐색기에서 Ctrl+C로 복사하고 우클릭 메뉴의 StreamFall로 붙여넣기를 고르면 바로 복사가 시작되는 그림">

<sub>이해를 돕기 위한 그림입니다. 실제 메뉴의 항목은 PC마다 다릅니다.</sub>

## 파일 5,000개, 8.7초 → 2.2초

<img src="docs/images/speed.png" width="640" alt="복사 시간 비교: 파일 5,000개는 StreamFall 2.2초, 탐색기 8.7초">

문서, 소스 코드, 웹사이트처럼 자잘한 파일이 많은 폴더를 탐색기보다 **약 3~4배** 빠르게 복사했습니다.

<details>
<summary>측정 방법</summary>

- 같은 NVMe SSD 안에서 복사했습니다. Windows 11, Ryzen 5 PRO 6650H, Windows 보안의 실시간 검사는 켠 상태입니다
- 탐색기 쪽은 Windows 셸의 복사 기능(진행 창 포함)을 스크립트로 불러 쟀습니다. 원본은 미리 한 번 읽어 메모리에 올려 둔 상태입니다
- 매번 디스크 쓰기가 끝나기를 기다린 뒤 번갈아 5번씩 잰 값의 중앙값입니다. StreamFall은 프로그램이 뜨고 꺼지는 시간(약 0.4초)까지 포함했습니다
- 파일 5,000개는 두 차례 재어 2.9배와 4.0배가 나왔습니다. 그래프는 두 번째 결과입니다
- 0.3.1 개발 버전, 기본 설정으로 쟀습니다. 디스크와 파일 종류에 따라 결과가 달라지며, 네트워크와 USB 디스크는 아직 재지 않았습니다

</details>

## 이런 점이 편합니다

- **쓰던 방식 그대로:** 우클릭이나 단축키로 바로 시작합니다. 프로그램을 따로 열 필요가 없습니다
- **끊겨도 이어서:** 중간에 멈춰도 다시 붙여넣으면 남은 파일만 복사합니다
- **원본은 안전하게:** 복사만 합니다. 원본이나 대상의 파일을 지우는 기능이 아예 없습니다
- **무엇이 안 됐는지 분명하게:** 복사하지 못한 파일이 있으면 이유를 보여 주고, 그 파일만 다시 시도할 수 있습니다
- **똑같이 복사됐는지 확인(선택):** 복사한 파일을 다시 읽어 원본과 비교합니다
- **네 가지 언어:** 한국어, 영어, 일본어, 중국어(간체)

> 받을 폴더에 이름이 같고 내용이 다른 파일이 있으면 **묻지 않고 덮어씁니다.** 중요한 파일이 있는 폴더라면 먼저 확인하세요.

## 진행 창

물이 차오른 높이가 진행률, 물줄기의 굵기가 속도입니다. 금방 끝나는 복사는 창을 띄우지 않고, 다 끝나면 창이 저절로 닫힙니다.

<p>
  <img src="docs/images/progress-1.png" width="250" alt="복사 진행 창 26%">
  <img src="docs/images/progress-2.png" width="250" alt="복사 진행 창 45%">
  <img src="docs/images/progress-3.png" width="250" alt="복사 진행 창 61%">
</p>

마우스를 올리면 일시정지 버튼이 나옵니다. 창을 닫으면 복사를 중지합니다.

## 설치

[Releases](../../releases/latest)에서 `StreamFall-Setup-버전.exe`를 받아 실행하세요. Windows 10(1809 이상)과 11의 64비트용입니다.

- Windows 11에서는 우클릭 메뉴용 인증서를 설치하느라 관리자 권한을 한 번 묻습니다
- 코드 서명 인증서가 없어 Windows가 "알 수 없는 게시자"라고 경고할 수 있습니다
- 이후 업데이트는 자동입니다(설정에서 끌 수 있습니다)

## 사용법

1. 탐색기에서 파일이나 폴더를 복사(`Ctrl+C`)하세요
2. 받을 폴더의 빈 곳을 우클릭해 **StreamFall로 붙여넣기**를 고르세요. 설정에서 정한 단축키를 눌러도 됩니다

시작 메뉴에서 StreamFall을 실행하면 설정 창이 열립니다.

<img src="docs/images/settings.png" width="330" alt="설정: 일반">

## NAS로 복사할 때 (선택)

네트워크 폴더로도 그대로 복사할 수 있습니다. NAS에서 Docker를 쓸 수 있다면 작은 파일을 한 줄기로 묶어 보내는 **NAS 가속**도 쓸 수 있습니다.

1. 파일을 받을 NAS 폴더를 정하고, `%LocalAppData%\Programs\StreamFall\nas-agent` 폴더를 통째로 그 안에 복사하세요
2. 복사한 `nas-agent/compose.yml`의 `STREAMFALL_TOKEN`을 추측하기 어려운 비밀번호로 바꾸세요. 설정의 **만들기** 버튼이 안전한 값을 만들어 줍니다
3. NAS의 Docker 앱에서 프로젝트를 만드세요. 저장 경로는 1번 폴더(`nas-agent`의 바깥 폴더), 내용은 `compose.yml`입니다
4. 설정의 **NAS** 탭에 주소(`http://NAS주소:8722`), 토큰, 1번 폴더가 PC에서 보이는 경로를 넣고 **연결 확인**을 누르세요

> 통신이 암호화되지 않습니다. 집 안 네트워크나 Tailscale 같은 VPN 안에서만 쓰고, **8722 포트를 인터넷에 열지 마세요.**

<img src="docs/images/settings-nas.png" width="330" alt="설정: NAS">

## 개인정보

파일은 고른 폴더로만 복사됩니다. 인터넷을 쓰는 곳은 둘뿐입니다.

- **업데이트 확인:** 설정 창을 열 때, 그리고 자동 업데이트가 켜져 있으면 6시간에 한 번 GitHub에 접속합니다
- **의견 보내기:** 직접 보낼 때만 접속합니다. 쓴 글만 익명으로 보냅니다

설정은 `%AppData%\StreamFall`, 복사 기록은 `%LocalAppData%\StreamFall\logs`에 저장됩니다. NAS 토큰은 설정 파일에 암호화 없이 저장됩니다.

## 직접 빌드하기

[.NET 10 SDK](https://dotnet.microsoft.com/download)가 필요합니다. 구조, 설치 파일 만들기, 배포는 [개발 문서](docs/DEVELOPMENT.md)에 있습니다.

```powershell
dotnet run --project src/StreamFall.App
dotnet test
```

## 기여

혼자 만드는 프로젝트라 코드 기여(Pull Request)는 받지 않습니다. 버그 제보와 의견은 [Issues](../../issues)나 앱의 "의견 보내기"로 언제든 환영합니다.

## 라이선스

[GPL-3.0-or-later](LICENSE)입니다. 함께 배포하는 오픈소스의 라이선스는 [licenses.txt](src/StreamFall.App/licenses.txt)에 있습니다.
