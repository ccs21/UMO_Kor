param(
    [string]$Python,
    [string]$OutputDirectory
)
# Freezes prepare_texture_cache.py into Setup\TextureConverter\UMO_TextureConverter.exe so
# players need no Python. Uses its own virtual environment under BuildTools.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo 'Unity/Build/Windows/UMO_Kor/Setup/TextureConverter' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$work = Join-Path $repo 'BuildTools/texture-converter'
$venv = Join-Path $work 'venv'
$venvPython = Join-Path $venv 'Scripts/python.exe'
New-Item -ItemType Directory -Path $work -Force | Out-Null

if (!(Test-Path -LiteralPath $venvPython)) {
    if ($Python) { & $Python -m venv $venv }
    elseif (Get-Command py.exe -ErrorAction SilentlyContinue) {
        # Newest installed of 3.12 / 3.11 / 3.10 (the pinned packages support these).
        foreach ($version in @('3.12', '3.11', '3.10')) {
            & py.exe -$version -c 'import sys' 2>$null
            if ($LASTEXITCODE -eq 0) { & py.exe -$version -m venv $venv; break }
        }
    }
    else { & python.exe -m venv $venv }
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $venvPython)) { throw 'Could not create the converter Python environment (Python 3.10-3.12 needed).' }
}
& $venvPython -m pip install --disable-pip-version-check -r (Join-Path $PSScriptRoot 'requirements-converter.txt')
if ($LASTEXITCODE -ne 0) { throw 'Installing converter packages failed.' }

$dist = Join-Path $work 'dist'
if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
# --contents-directory . keeps DLL paths short: Windows cannot load a DLL from a path over
# 260 characters, even with long paths enabled. onedir never unpacks to %TEMP%.
$arguments = @('-m', 'PyInstaller', '--noconfirm', '--clean', '--onedir', '--console', '--contents-directory', '.',
    '--name', 'UMO_TextureConverter',
    '--distpath', $dist, '--workpath', (Join-Path $work 'build'), '--specpath', $work,
    '--paths', $PSScriptRoot,
    '--collect-all', 'UnityPy', '--collect-all', 'etcpak', '--collect-all', 'texture2ddecoder',
    '--collect-all', 'astc_encoder', '--collect-all', 'archspec', '--collect-all', 'fmod_toolkit', '--collect-all', 'pyfmodex',
    '--exclude-module', 'numpy',
    (Join-Path $PSScriptRoot 'prepare_texture_cache.py'))
& $venvPython @arguments
if ($LASTEXITCODE -ne 0) { throw 'PyInstaller failed.' }
$exe = Join-Path $dist 'UMO_TextureConverter/UMO_TextureConverter.exe'
& $exe --help | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The frozen converter does not start.' }

if (Test-Path -LiteralPath $OutputDirectory) { Remove-Item -LiteralPath $OutputDirectory -Recurse -Force }
New-Item -ItemType Directory -Path (Split-Path $OutputDirectory -Parent) -Force | Out-Null
Move-Item -LiteralPath (Join-Path $dist 'UMO_TextureConverter') -Destination $OutputDirectory
Write-Output "Texture converter: $OutputDirectory"
