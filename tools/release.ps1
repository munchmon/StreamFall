# 새 버전을 배포한다. 설치 파일을 만들고, 서명한 latest.json과 함께 GitHub Releases에 올린다.
#   1) StreamFall.App.csproj의 Version을 올린다   2) 이 스크립트를 실행한다
# 올리는 순간 설치된 모든 StreamFall이 이 버전으로 업데이트된다. 소스는 먼저 커밋하고 push해 둔다.
# 필요한 것: Inno Setup 6, gh 로그인, 서명 키(%USERPROFILE%\.streamfall\update-key.pem)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$repo = 'munchmon/StreamFall' # Updates.cs의 Releases와 같아야 한다
$key = "$HOME\.streamfall\update-key.pem"
$version = ([xml](Get-Content "$root\src\StreamFall.App\StreamFall.App.csproj" -Raw -Encoding UTF8)).Project.PropertyGroup.Version | Where-Object { $_ }
$tag = "v$version"

if (-not (Test-Path $key)) { throw "서명 키가 없습니다: $key (백업에서 되돌리세요. 새로 만들면 이미 설치된 앱은 업데이트되지 않습니다)" }
$public = dotnet run "$PSScriptRoot\sign.cs" -- public $key
if ($LASTEXITCODE) { throw '서명 키를 읽지 못했습니다.' }
if (-not (Get-Content "$root\src\StreamFall.App\Updates.cs" -Raw -Encoding UTF8).Contains("`"$public`"")) { throw '서명 키가 Updates.cs의 PublicKey와 짝이 아닙니다.' }

# 릴리스의 태그가 이 설치 파일을 만든 소스를 가리키게 한다
$commit = git -C $root rev-parse HEAD
if (git -C $root status --porcelain) { throw '커밋하지 않은 변경이 있습니다. 먼저 커밋하세요.' }
if ((gh api "repos/$repo/commits/main" --jq .sha) -ne $commit) { throw 'GitHub의 main과 다릅니다. 먼저 git push 하세요.' }

$tags = @(gh release list --repo $repo --limit 1000 --json tagName --jq '.[].tagName')
if ($LASTEXITCODE) { throw '배포 저장소를 읽지 못했습니다.' }
if ($tags -contains $tag) { throw "$tag 은 이미 있습니다. csproj의 Version을 올리세요. (초안만 남은 것이면 GitHub에서 지우고 다시 하세요)" }
foreach ($t in $tags) { if ([version]$t.TrimStart('v') -gt [version]$version) { throw "이미 더 높은 버전($t)이 있습니다." } }

& "$PSScriptRoot\make-setup.ps1"
$setup = "$root\StreamFall-Setup-$version.exe"
$tmp = Join-Path $env:TEMP "streamfall-release-$PID"
New-Item -ItemType Directory $tmp | Out-Null
try {
    dotnet run "$PSScriptRoot\sign.cs" -- sign $key $version $setup "$tmp\latest.json"
    if ($LASTEXITCODE) { throw '서명하지 못했습니다.' }
    # 두 파일이 다 올라간 뒤에 공개한다. 그래야 앱이 반쯤 올라간 버전을 보지 않는다
    gh release create $tag $setup "$tmp\latest.json" --repo $repo --target $commit --title "StreamFall $version" --notes "StreamFall-Setup-$version.exe 를 받아 실행하세요." --draft
    if ($LASTEXITCODE) { throw '올리지 못했습니다. GitHub에 초안이 남았으면 지우고 다시 하세요.' }
    gh release edit $tag --repo $repo --draft=false --latest
    if ($LASTEXITCODE) { throw '초안을 공개하지 못했습니다.' }
}
finally { Remove-Item $tmp -Recurse -Force }
"배포했습니다: https://github.com/$repo/releases/tag/$tag"
