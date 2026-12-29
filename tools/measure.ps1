# 같은 파일을 탐색기 방식과 StreamFall로 번갈아 복사해 시간을 비교한다. 원본은 읽기만 하고, 만든 사본은 잴 때마다 지운다.
# powershell -ExecutionPolicy Bypass -File measure.ps1 [-Source 폴더나 파일] [-Target 폴더] [-Rounds 2]
param([string]$Source, [string]$Target, [int]$Rounds = 2, [string]$Exe = "$env:LOCALAPPDATA\Programs\StreamFall\StreamFall.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.VisualBasic, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class FileCache {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    // 캐시를 쓰지 않는 방식으로 열었다 닫으면 Windows가 메모리에 올려 둔 내용을 버린다
    public static void Drop(string file) { using (CreateFile(file, 0x80000000, 7, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero)) { } }
}
'@
function Select-Folder($text) {
    $d = New-Object Windows.Forms.FolderBrowserDialog -Property @{ Description = $text }
    if ($d.ShowDialog() -ne 'OK') { exit }
    $d.SelectedPath
}
function Get-Kind($path) {
    try { $p = Get-Partition -DriveLetter $path[0] | Get-Disk | Get-PhysicalDisk; "$($p.MediaType) $($p.BusType)" } catch { '알 수 없음' }
}
if (!(Test-Path -LiteralPath $Exe)) { throw "StreamFall을 찾지 못했습니다: $Exe" }
if (!$Source) { $Source = Select-Folder '복사할 원본 폴더를 고르세요 (읽기만 합니다)' }
if (!$Target) { $Target = Select-Folder '받을 드라이브나 폴더를 고르세요 (시험용 폴더를 만들었다가 지웁니다)' }
$item = Get-Item -LiteralPath $Source
$files = @(if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $Source -Recurse -File -Force } else { $item })
$bytes = ($files | Measure-Object Length -Sum).Sum
$free = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot((Get-Item -LiteralPath $Target).FullName))).AvailableFreeSpace
if ($free -lt $bytes * 1.1) { throw "받을 드라이브에 빈 공간이 부족합니다." }

$out = New-Object Collections.Generic.List[string]
function Write-Line($text) { $out.Add($text); Write-Host $text }
Write-Line ('파일 {0:N0}개, {1:N2} GB' -f $files.Count, ($bytes / 1e9))
Write-Line "원본 $(Get-Kind $item.FullName) -> 대상 $(Get-Kind $Target), StreamFall $((Get-Item -LiteralPath $Exe).VersionInfo.FileVersion)"
$times = @{ '탐색기' = @(); 'StreamFall' = @() }
for ($r = 0; $r -lt $Rounds; $r++) {
    foreach ($tool in $(if ($r % 2) { 'StreamFall', '탐색기' } else { '탐색기', 'StreamFall' })) {
        $dst = Join-Path $Target "StreamFall-measure-$([guid]::NewGuid().ToString('N'))"
        [void](New-Item -ItemType Directory $dst)
        try {
            foreach ($f in $files) { [FileCache]::Drop($f.FullName) }
            Start-Sleep 10 # 앞에서 쓰고 지운 것이 정리되기를 기다린다
            $copy = Join-Path $dst $item.Name
            $sw = [Diagnostics.Stopwatch]::StartNew()
            if ($tool -eq 'StreamFall') { (Start-Process $Exe "--dst `"$dst`" `"$($item.FullName)`"" -PassThru).WaitForExit() }
            elseif ($item.PSIsContainer) { [Microsoft.VisualBasic.FileIO.FileSystem]::CopyDirectory($item.FullName, $copy, 'AllDialogs') }
            else { [Microsoft.VisualBasic.FileIO.FileSystem]::CopyFile($item.FullName, $copy, 'AllDialogs') }
            $sec = $sw.Elapsed.TotalSeconds
            $made = @(Get-ChildItem -LiteralPath $dst -Recurse -File -Force)
            $ok = $made.Count -eq $files.Count -and ($made | Measure-Object Length -Sum).Sum -eq $bytes
            if ($ok) { $times[$tool] += $sec }
            Write-Line ('{0}번째 {1}: {2:N1}초{3}' -f ($r + 1), $tool, $sec, $(if ($ok) { '' } else { ' (다 복사되지 않아 뺌)' }))
        }
        finally { Remove-Item -LiteralPath $dst -Recurse -Force }
    }
}
$out -join "`r`n" | Set-Clipboard
Write-Host "`n결과를 클립보드에 복사했습니다. 그대로 붙여넣어 보내 주세요."
