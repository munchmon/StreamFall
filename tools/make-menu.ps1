# src/StreamFall.Menu 를 빌드하고 서명해 src/StreamFall.App/menu.msix 와 menu.cer 를 만든다. 두 파일은 앱 exe 안에 들어간다.
# 메뉴 코드를 고쳤을 때만 실행한다(Visual Studio C++ 도구와 Windows SDK 필요):
#   powershell -ExecutionPolicy Bypass -File tools\make-menu.ps1
# 서명 인증서(CN=StreamFall)는 이 PC의 사용자 저장소에 한 번 만들어 계속 쓴다. 새로 만들어지면 사용자들은 메뉴를 다시 등록해야 한다.
# 서명 키가 다른 PC에 있으면 -Unsigned 파일이름.msix 로 서명 전 파일만 만들고, 키가 있는 PC에서 signtool로 서명한다.
param([string]$Unsigned)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$src = Join-Path $root 'src\StreamFall.Menu'
$app = Join-Path $root 'src\StreamFall.App'
$tmp = Join-Path $env:TEMP "streamfall-menu-$PID"
$pkg = Join-Path $tmp 'pkg'
New-Item -ItemType Directory $pkg | Out-Null

function Invoke-Checked([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe 실패 ($LASTEXITCODE)" }
}

$vcvars = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -products * -latest `
    -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'VC\Auxiliary\Build\vcvars64.bat' | Select-Object -First 1
if (-not $vcvars) { throw 'Visual Studio C++ 도구를 찾지 못했습니다.' }
$build = Join-Path $tmp 'build.cmd'
@"
call "$vcvars" >nul || exit /b 1
cd /d "$tmp"
cl /nologo /utf-8 /std:c++17 /EHsc /O2 /MT /W4 /DUNICODE /D_UNICODE /LD "$src\menu.cpp" /Fe"$pkg\menu.dll" /link /IMPLIB:menu.lib shlwapi.lib shell32.lib ole32.lib advapi32.lib runtimeobject.lib user32.lib || exit /b 1
cl /nologo /utf-8 /O2 /MT "$src\stub.cpp" /Fe"$pkg\stub.exe" /link /SUBSYSTEM:WINDOWS || exit /b 1
"@ -split "\r?\n" | Set-Content $build -Encoding Default
Invoke-Checked 'cmd.exe' @('/c', $build)

Add-Type -AssemblyName PresentationCore, WindowsBase
$icon = [Windows.Media.Imaging.BitmapDecoder]::Create([Uri](Join-Path $app 'streamfall.ico'), 'None', 'OnLoad')
$png = New-Object Windows.Media.Imaging.PngBitmapEncoder
$png.Frames.Add(($icon.Frames | Sort-Object PixelWidth | Select-Object -Last 1))
$file = [IO.File]::Create((Join-Path $pkg 'logo.png'))
$png.Save($file)
$file.Close()

# 버전이 올라가야 이미 등록한 PC에서도 새 패키지로 바뀐다
$now = Get-Date
$version = '1.{0}.{1}.{2}' -f [int]$now.ToString('yyMM'), [int]$now.ToString('ddHH'), $now.Minute
$manifest = [IO.File]::ReadAllText((Join-Path $src 'AppxManifest.xml')).Replace('Version="1.0.0.0"', "Version=`"$version`"")
[IO.File]::WriteAllText((Join-Path $pkg 'AppxManifest.xml'), $manifest)

$sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty DirectoryName
if ($Unsigned) {
    Invoke-Checked "$sdk\makeappx.exe" @('pack', '/o', '/d', $pkg, '/p', $Unsigned)
    Remove-Item $tmp -Recurse -Force
    Write-Host "서명 전 파일: $Unsigned ($version)"
    return
}

$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object Subject -eq 'CN=StreamFall' | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=StreamFall' -FriendlyName 'StreamFall menu signing' `
        -KeyUsage DigitalSignature -KeyExportPolicy NonExportable -CertStoreLocation Cert:\CurrentUser\My -NotAfter $now.AddYears(20) `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
}

$msix = Join-Path $app 'menu.msix'
Invoke-Checked "$sdk\makeappx.exe" @('pack', '/o', '/d', $pkg, '/p', $msix)
Invoke-Checked "$sdk\signtool.exe" @('sign', '/fd', 'SHA256', '/sha1', $cert.Thumbprint, $msix)
[IO.File]::WriteAllBytes((Join-Path $app 'menu.cer'), $cert.RawData)
Remove-Item $tmp -Recurse -Force
Write-Host "완료: $msix ($version)"
