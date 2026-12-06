param(
    [string]$BlenderFolder = 'D:\Blender 5.3'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$script = Join-Path $PSScriptRoot 'generate_snail_v3.py'
$target = Join-Path $root 'Assets\Characters\FantasySnail\Models\FantasySnail.fbx'
$preview = Join-Path $root 'Tools\FantasySnailPreview.png'
$exe = Get-ChildItem -LiteralPath $BlenderFolder -Filter blender.exe -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
if (-not $exe) { throw "blender.exe not found under '$BlenderFolder'. Check the installation folder." }
New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
New-Item -ItemType Directory -Force -Path (Split-Path $preview) | Out-Null
Write-Host "Blender: $exe"
Write-Host "FBX output: $target"
& $exe --background --factory-startup --python-exit-code 17 --python $script -- $target $preview
if ($LASTEXITCODE -ne 0) { throw "Blender failed with exit code $LASTEXITCODE" }
if (-not (Test-Path $target)) { throw "FBX export did not create $target" }
Write-Host "Preview: $preview"
Write-Host "First inspect the PNG preview. Import to Unity only after you approve the model."
