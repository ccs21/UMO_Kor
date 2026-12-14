param(
    [string]$Game,
    [string]$OutputDirectory,
    [string]$Version
)
# Packs the built Windows game into UMO_Kor_Windows_Game-<version>.zip, the file the
# in-game updater downloads. It holds only the program files; game data (Data contents),
# saves (UserData), key settings (UMO_PC_Settings.ini) and dev folders stay out, so an
# update never touches them. Upload the ZIP as a release asset; do not commit it.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$Game) { $Game = Join-Path $repo 'Unity/Build/Windows/UMO_Kor' }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'Unity/Build/Release' }
if (!$Version) {
    $source = Get-Content -LiteralPath (Join-Path $repo 'Unity/Assets/Scripts/UMOKoreanVersion.cs') -Raw
    $match = [regex]::Match($source, 'Current\s*=\s*"([^"]+)"')
    if (!$match.Success) { throw 'Could not read UMOKoreanVersion.Current.' }
    $Version = $match.Groups[1].Value
}
$Game = [IO.Path]::GetFullPath($Game)
foreach ($required in @('UMO_Kor.exe', 'UMO_Kor_Data', 'UnityPlayer.dll', 'MonoBleedingEdge')) {
    if (!(Test-Path -LiteralPath (Join-Path $Game $required))) { throw "Not a built game folder (missing $required): $Game" }
}
# Top-level program files and folders. Everything else in the game folder is user-owned.
$include = @('UMO_Kor.exe', 'UnityPlayer.dll', 'UnityCrashHandler64.exe', 'WinPixEventRuntime.dll',
             'UMO_PC_Settings.exe', 'MonoBleedingEdge', 'UMO_Kor_Data')
# Only the request manifests inside Data are program files; the downloaded game data is not.
$dataFiles = @('RequestGetDB.json', 'RequestGetFiles.json', 'RequestMaster.json', 'RequestPlayerAccount.json')

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$zipPath = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ("UMO_Kor_Windows_Game-$Version.zip")
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$count = 0
$zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    function Add-Entry([string]$path, [string]$name) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $path, $name, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        $script:count++
    }
    foreach ($name in $include) {
        $path = Join-Path $Game $name
        if (!(Test-Path -LiteralPath $path)) { Write-Warning "Skipped (not found): $name"; continue }
        if (Test-Path -LiteralPath $path -PathType Leaf) { Add-Entry $path $name; continue }
        foreach ($file in Get-ChildItem -LiteralPath $path -Recurse -File -Force) {
            $relative = $file.FullName.Substring($Game.TrimEnd('\', '/').Length + 1).Replace('\', '/')
            Add-Entry $file.FullName $relative
        }
    }
    foreach ($name in $dataFiles) {
        $path = Join-Path (Join-Path $Game 'Data') $name
        if (Test-Path -LiteralPath $path) { Add-Entry $path ('Data/' + $name) }
        else { Write-Warning "Skipped (not found): Data/$name" }
    }
}
finally {
    $zip.Dispose()
}
$size = (Get-Item -LiteralPath $zipPath).Length
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output ("Windows game update ZIP: {0} ({1} files, {2:N0} MB, sha256 {3})" -f $zipPath, $count, ($size / 1MB), $hash)
