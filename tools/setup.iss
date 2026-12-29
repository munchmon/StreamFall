; StreamFall 설치 파일. tools\make-setup.ps1이 Version과 Source(담을 파일 폴더)를 넘겨 컴파일한다.
; 현재 사용자에게만 설치한다. 관리자 권한은 우클릭 메뉴 인증서를 넣고 뺄 때 앱이 따로 한 번 묻는다.

[Setup]
AppId={{5E0B7B1C-6E0E-4B52-9C0B-2B1D6C8F4A17}
AppName=StreamFall
AppVersion={#Version}
AppVerName=StreamFall {#Version}
VersionInfoVersion={#Version}
AppPublisher=StreamFall
DefaultDirName={autopf}\StreamFall
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; 창이 떠 있거나 복사 중이면 먼저 닫으라고 안내한다(Setup.cs의 WindowMutex)
AppMutex=StreamFall.Window
CloseApplications=no
SetupIconFile=..\src\StreamFall.App\streamfall.ico
UninstallDisplayIcon={app}\StreamFall.exe
OutputDir=..
OutputBaseFilename=StreamFall-Setup-{#Version}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\StreamFall"; Filename: "{app}\StreamFall.exe"

[Run]
; 앱의 업데이트(Updates.cs)는 /UPDATE=1을, 끝나고 설정 창을 다시 열려면 /REOPEN=1을 붙여 부른다
Filename: "{app}\StreamFall.exe"; Parameters: "--setup"; StatusMsg: "우클릭 메뉴를 등록하는 중... 관리자 권한을 물으면 '예'를 누르세요."; Check: not Asked('UPDATE')
Filename: "{app}\StreamFall.exe"; Parameters: "--setup-update"; StatusMsg: "마무리하는 중..."; Check: Asked('UPDATE')
Filename: "{app}\StreamFall.exe"; Parameters: "--updated"; Flags: nowait; Check: Asked('REOPEN')
Filename: "{app}\StreamFall.exe"; Description: "StreamFall 실행"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{app}\StreamFall.exe"; Parameters: "--uninstall"; RunOnceId: "Unregister"

[Code]
function Asked(Name: String): Boolean;
begin
  Result := ExpandConstant('{param:' + Name + '|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  { 덮어 설치할 때 단축키를 기다리는 프로그램이 exe를 잡고 있지 않게 먼저 끝낸다 }
  if FileExists(ExpandConstant('{app}\StreamFall.exe')) then
    Exec(ExpandConstant('{app}\StreamFall.exe'), '--stop-hotkey', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  if not (DirExists(ExpandConstant('{userappdata}\StreamFall')) or DirExists(ExpandConstant('{localappdata}\StreamFall'))) then Exit;
  if SuppressibleMsgBox('설정(NAS 주소와 토큰, 복사 옵션)과 복사 기록도 지울까요?' + #13#10 + '다시 설치할 계획이면 "아니요"를 누르세요.',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
  begin
    DelTree(ExpandConstant('{userappdata}\StreamFall'), True, True, True);
    DelTree(ExpandConstant('{localappdata}\StreamFall'), True, True, True);
  end;
end;
