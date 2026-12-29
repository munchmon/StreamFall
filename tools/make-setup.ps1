# 설치 파일(StreamFall-Setup-버전.exe)을 만든다. Inno Setup 6이 필요하다(winget install JRSoftware.InnoSetup).
# 버전은 StreamFall.App.csproj의 Version을 쓴다. .NET 런타임을 함께 담아, 설치할 PC에 .NET이 없어도 된다.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$proj = "$root\src\StreamFall.App\StreamFall.App.csproj"
$version = ([xml](Get-Content $proj -Raw -Encoding UTF8)).Project.PropertyGroup.Version | Where-Object { $_ }
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6이 없습니다.' }

$tmp = Join-Path $env:TEMP "streamfall-setup-$PID"
try {
    dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=ko -o $tmp
    if ($LASTEXITCODE) { throw '빌드하지 못했습니다.' }
    Copy-Item "$root\publish\설명서.txt" $tmp
    Copy-Item "$root\publish\nas-agent" $tmp -Recurse

    # publish의 compose.yml에는 직접 쓰는 토큰이 들어 있을 수 있다. 배포본에는 안내 문구를 넣는다
    $compose = "$tmp\nas-agent\compose.yml"
    $line = '(?m)^(\s*STREAMFALL_TOKEN:[ \t]*)[^\r\n]*'
    $text = [IO.File]::ReadAllText($compose)
    if ([regex]::Matches($text, $line).Count -ne 1) { throw 'compose.yml에서 토큰 줄을 찾지 못했습니다.' }
    [IO.File]::WriteAllText($compose, [regex]::Replace($text, $line, '${1}"여기에_토큰을_적으세요"'))

    & $iscc /Qp "/DVersion=$version" "/DSource=$tmp" "$PSScriptRoot\setup.iss"
    if ($LASTEXITCODE) { throw '설치 파일을 만들지 못했습니다.' }
}
finally { if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force } }
Get-Item "$root\StreamFall-Setup-$version.exe" | Select-Object Name, Length
