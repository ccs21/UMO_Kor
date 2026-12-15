param([string]$Game)
# Builds UMO_Kor_Launcher.exe into the game folder and copies what it needs into Setup:
# the update script and the bundled optional DLC archives.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$Game) { $Game = Join-Path $repo 'Unity/Build/Windows/UMO_Kor' }
$Game = [IO.Path]::GetFullPath($Game)
New-Item -ItemType Directory -Path $Game -Force | Out-Null

# The launcher decides when to run the converter by this value; both must agree.
$launcherSource = Join-Path $PSScriptRoot 'GameLauncher.cs'
$launcherFormat = [regex]::Match((Get-Content -LiteralPath $launcherSource -Raw -Encoding UTF8), 'ConverterFormat\s*=\s*"([^"]+)"').Groups[1].Value
$converterFormat = [regex]::Match((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'prepare_texture_cache.py') -Raw -Encoding UTF8), 'CACHE_FORMAT\s*=\s*"([^"]+)"').Groups[1].Value
if (!$launcherFormat -or $launcherFormat -ne $converterFormat) { throw "Launcher ConverterFormat ($launcherFormat) differs from CACHE_FORMAT ($converterFormat)." }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework C# compiler not found.' }
$output = Join-Path $Game 'UMO_Kor_Launcher.exe'
$arguments = @('/nologo', '/target:winexe', '/optimize+', '/codepage:65001',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'GameLauncher.exe.manifest')),
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll',
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll')
$gameExe = Join-Path $Game 'UMO_Kor.exe'
if (Test-Path -LiteralPath $gameExe) {
    Add-Type -AssemblyName System.Drawing
    $iconPath = Join-Path $repo 'BuildTools/UMO_Kor_Launcher.ico'
    New-Item -ItemType Directory -Path (Split-Path $iconPath -Parent) -Force | Out-Null
    $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($gameExe)
    $stream = [IO.File]::Create($iconPath)
    try { $icon.Save($stream) } finally { $stream.Dispose() }
    $arguments += ('/win32icon:' + $iconPath)
}
$arguments += @(('/out:' + $output), $launcherSource, (Join-Path $repo 'Unity/Assets/Scripts/UMOKoreanVersion.cs'))
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GameLauncher.exe.config') -Destination ($output + '.config') -Force

$setup = Join-Path $Game 'Setup'
New-Item -ItemType Directory -Path (Join-Path $setup 'BundledDlc') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'apply-update.ps1') -Destination (Join-Path $setup 'apply-update.ps1') -Force
foreach ($bundle in Get-ChildItem -LiteralPath (Join-Path $repo 'Unity/Assets/Resources/BundledDlc') -Filter '*.bytes') {
    Copy-Item -LiteralPath $bundle.FullName -Destination (Join-Path $setup ('BundledDlc/' + [IO.Path]::GetFileNameWithoutExtension($bundle.Name) + '.zip')) -Force
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PLAYER_README_KO.txt') -Destination (Join-Path $Game '읽어주세요.txt') -Force
Write-Output "Launcher: $output"
