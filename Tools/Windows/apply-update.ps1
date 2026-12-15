param([string]$Zip, [string]$Stage, [string]$Game, [int]$GamePid, [string]$Exe, [string]$Log)
# Swaps the Windows game's program files for a new version after the launcher (or the
# game) has exited, then starts the game again through the launcher.
# Only items that exist in the new version are replaced. Game data (Data, except the
# four request manifests), saves (UserData), the data archives (Archive), key settings
# and other user files are never touched. Any error restores the old files.
# Keep the copy embedded in Unity/Assets/Scripts/UMOAutoUpdater.cs in step with this file.
$ErrorActionPreference = 'Stop'
try { $Host.UI.RawUI.WindowTitle = '우타마크로스 업데이트' } catch { }
function Note([string]$t) { $line = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $t; Write-Host $t; Add-Content -LiteralPath $Log -Value $line -Encoding UTF8 }
function Retry([scriptblock]$Do) {
    for ($i = 0; $i -lt 30; $i++) { try { & $Do; return } catch { if ($i -eq 29) { throw }; Start-Sleep -Seconds 1 } }
}
# Remove-Item fails on paths over 260 characters in Windows PowerShell; rd accepts \\?\ paths.
function Remove-Tree([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return }
    try { Remove-Item -LiteralPath $Path -Recurse -Force } catch { }
    if (Test-Path -LiteralPath $Path) { cmd.exe /d /c ('rd /s /q "\\?\' + $Path + '"') | Out-Null }
}
Write-Host '업데이트 중입니다. 이 창을 닫지 마세요.'
$protected = @('Data', 'Archive', 'UserData', 'ImageTranslation', 'UMO_PC_Settings.ini', 'UMO_PC_Settings.ini.bak')
if (-not $Stage) { $Stage = Join-Path $Game '.umo-update-stage' }
$backup = Join-Path $Game '.umo-update-backup'
$moved = New-Object System.Collections.Generic.List[string]
$added = New-Object System.Collections.Generic.List[string]
try {
    Note ('update start: ' + $(if ($Zip) { $Zip } else { $Stage }))
    if ($GamePid -gt 0) { try { Wait-Process -Id $GamePid -Timeout 60 -ErrorAction SilentlyContinue } catch { } }
    Get-Process -Name 'UMO_Kor', 'UnityCrashHandler64', 'UMO_PC_Settings' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Game, [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { try { $_.WaitForExit(15000) | Out-Null } catch { } }
    Remove-Tree $backup
    if ($Zip) {
        Remove-Tree $Stage
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        Note 'extracting'
        [System.IO.Compression.ZipFile]::ExtractToDirectory($Zip, $Stage)
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Stage 'UMO_Kor.exe')) -or -not (Test-Path -LiteralPath (Join-Path $Stage 'UMO_Kor_Data'))) { throw 'The update does not contain UMO_Kor.exe and UMO_Kor_Data' }
    New-Item -ItemType Directory -Path $backup | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $Stage -Force) {
        if ($protected -contains $item.Name -or $item.Name.StartsWith('.umo-')) { continue }
        $target = Join-Path $Game $item.Name
        if (Test-Path -LiteralPath $target) {
            Retry { Move-Item -LiteralPath $target -Destination (Join-Path $backup $item.Name) -Force }
            $moved.Add($item.Name)
        } else { $added.Add($item.Name) }
        Retry { Move-Item -LiteralPath $item.FullName -Destination $target -Force }
        Note ('replaced ' + $item.Name)
    }
    $newData = Join-Path $Stage 'Data'
    if (Test-Path -LiteralPath $newData) {
        $gameData = Join-Path $Game 'Data'
        if (-not (Test-Path -LiteralPath $gameData)) { New-Item -ItemType Directory -Path $gameData | Out-Null }
        $dataBackup = Join-Path $backup 'Data'
        New-Item -ItemType Directory -Path $dataBackup | Out-Null
        foreach ($file in Get-ChildItem -LiteralPath $newData -File -Force) {
            $target = Join-Path $gameData $file.Name
            if (Test-Path -LiteralPath $target) { Copy-Item -LiteralPath $target -Destination (Join-Path $dataBackup $file.Name) -Force }
            Copy-Item -LiteralPath $file.FullName -Destination $target -Force
            Note ('updated Data\' + $file.Name)
        }
    }
    Note 'done'
    Remove-Tree $backup
    Remove-Tree $Stage
    if ($Zip) { try { Remove-Item -LiteralPath $Zip -Force } catch { } }
    $launcher = Join-Path $Game 'UMO_Kor_Launcher.exe'
    if (Test-Path -LiteralPath $launcher) { Start-Process -FilePath $launcher -WorkingDirectory $Game }
    else { Start-Process -FilePath (Join-Path $Game 'UMO_Kor.exe') -WorkingDirectory $Game }
}
catch {
    $err = $_.Exception.Message
    try { Note ('failed: ' + $err) } catch { }
    try {
        foreach ($name in $added) { $p = Join-Path $Game $name; if (Test-Path -LiteralPath $p) { Remove-Tree $p } }
        foreach ($name in $moved) {
            $p = Join-Path $Game $name
            if (Test-Path -LiteralPath $p) { Remove-Tree $p }
            Move-Item -LiteralPath (Join-Path $backup $name) -Destination $p -Force
        }
        $dataBackup = Join-Path $backup 'Data'
        if (Test-Path -LiteralPath $dataBackup) { Get-ChildItem -LiteralPath $dataBackup -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path (Join-Path $Game 'Data') $_.Name) -Force } }
        Note 'rolled back'
    } catch { try { Note ('rollback failed: ' + $_.Exception.Message) } catch { } }
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show('업데이트를 적용하지 못해 이전 버전으로 되돌렸습니다.' + [Environment]::NewLine + [Environment]::NewLine + $err + [Environment]::NewLine + [Environment]::NewLine + '기록: ' + $Log, '우타마크로스 업데이트') | Out-Null
    } catch { }
    if ($Exe -and (Test-Path -LiteralPath $Exe)) { Start-Process -FilePath $Exe -WorkingDirectory $Game }
}
