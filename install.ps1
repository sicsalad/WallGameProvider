#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$UnityRelease = (Join-Path $PSScriptRoot 'WallGames\Release'),
    [string]$SettingsSource = (Join-Path $env:LOCALAPPDATA 'EasyWall')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'A telepitocsomag Windows x64 rendszeren allithato elo.' }
$repo = $PSScriptRoot
$install = Join-Path $repo 'Install'
$output = Join-Path $install 'EasyWall.exe'
$driver = Join-Path $install 'CP210x_Universal_Windows_Driver.zip'
$cache = Join-Path $install 'Prerequisites'
$stage = Join-Path ([System.IO.Path]::GetTempPath()) ('EasyWallPack-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
$archive = Join-Path $stage 'payload.zip'
$bootstrap = Join-Path $stage 'bootstrap'
function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet hiba: $LASTEXITCODE" }
}
function Copy-Tree([string]$Source, [string]$Destination) {
    if (!(Test-Path -LiteralPath $Source -PathType Container)) { return }
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    Get-ChildItem -LiteralPath $Source -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $Destination -Recurse -Force
    }
}
function Get-Prerequisite([string]$Name, [string]$Url) {
    $file = Join-Path $cache $Name
    if (!(Test-Path -LiteralPath $file)) {
        Write-Host "Letöltés: $Name"
        $download = "$file.download"
        try {
            Invoke-WebRequest -Uri $Url -OutFile $download -UseBasicParsing
            Move-Item -LiteralPath $download -Destination $file -Force
        } finally { Remove-Item -LiteralPath $download -Force -ErrorAction SilentlyContinue }
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') {
        throw "Nem megfelelő Microsoft digitális aláírás: $file. Töröld a hibás gyorsítótárfájlt, majd próbáld újra."
    }
    Copy-Item -LiteralPath $file -Destination (Join-Path $payload 'Prerequisites')
}

foreach ($name in @('WallGames.exe', 'UnityPlayer.dll', 'WallGames_Data')) {
    if (!(Test-Path -LiteralPath (Join-Path $UnityRelease $name))) {
        throw "Hiányos Unity Windows Release: $UnityRelease (hiányzik: $name). Előbb készíts friss Windows x64 Unity buildet."
    }
}
if (!(Test-Path -LiteralPath $driver -PathType Leaf)) { throw "Hiányzik az USB driver: $driver" }
$unityExe = Get-Item -LiteralPath (Join-Path $UnityRelease 'WallGames.exe')
$latestUnitySource = Get-ChildItem -LiteralPath (Join-Path $repo 'WallGames\Assets\Scripts') -Filter '*.cs' -File -Recurse |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if ($latestUnitySource -and $unityExe.LastWriteTimeUtc -lt $latestUnitySource.LastWriteTimeUtc) {
    Write-Warning 'A Unity Release régebbi lehet a Unity forráskódjánál. A teljes funkcionalitáshoz építsd újra a WallGames Windows Release-t.'
}

try {
    New-Item -ItemType Directory -Force -Path $payload, $bootstrap, $cache | Out-Null
    Write-Host 'EasyWall Release közzététele, önálló .NET futtatókörnyezettel...'
    Invoke-DotNet publish (Join-Path $repo 'EasyWall\EasyWall.csproj') -c Release -r win-x64 --self-contained true -o $payload
    if (!(Test-Path -LiteralPath (Join-Path $payload 'EasyWall.exe'))) { throw 'Az EasyWall.exe nem jött létre.' }
    Set-Content -LiteralPath (Join-Path $payload 'EasyWall.install') -Value 'EasyWall portable data layout v1' -Encoding ASCII

    Write-Host 'WallGames teljes Release mappájának csomagolása...'
    Copy-Tree $UnityRelease (Join-Path $payload 'WallGames')
    $data = Join-Path $payload 'Data'
    New-Item -ItemType Directory -Force -Path (Join-Path $data 'MiniGames\Teams') | Out-Null
    # A fejlesztő gépéről csak az EasyWall tényleges beállításait/adatkönyvtárait csomagoljuk.
    # A böngésző/WebView gyorsítótárát nem.
    foreach ($name in @('game-host.json', 'displays.json')) {
        $file = Join-Path $SettingsSource $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Copy-Item -LiteralPath $file -Destination $data }
    }
    foreach ($relative in @('GameHost\Calibrations', 'Lidar\Configs', 'MiniGames\Teams', 'WallGames\Results')) {
        Copy-Tree (Join-Path $SettingsSource $relative) (Join-Path $data $relative)
    }
    if (!(Test-Path -LiteralPath (Join-Path $data 'game-host.json'))) { Write-Warning "Nem található mentett game-host.json ebben a mappában: $SettingsSource. Az URL-ek és beállítások alapértékekkel indulnak." }

    $drivers = Join-Path $payload 'Drivers'
    New-Item -ItemType Directory -Force -Path $drivers | Out-Null
    Copy-Item -LiteralPath $driver -Destination $drivers
    Expand-Archive -LiteralPath $driver -DestinationPath (Join-Path $drivers 'CP210x_Universal_Windows_Driver') -Force
    if (!(Get-ChildItem -LiteralPath (Join-Path $drivers 'CP210x_Universal_Windows_Driver') -Filter '*.inf' -Recurse -File | Select-Object -First 1)) { throw 'A CP210x csomag nem tartalmaz INF drivert.' }
    Copy-Item -LiteralPath (Join-Path $install 'Install-USB-Driver.cmd') -Destination $drivers

    New-Item -ItemType Directory -Force -Path (Join-Path $payload 'Prerequisites') | Out-Null
    Get-Prerequisite 'vc_redist.x64.exe' 'https://aka.ms/vc14/vc_redist.x64.exe'
    Get-Prerequisite 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe' 'https://go.microsoft.com/fwlink/?linkid=2124701'

    # A Windows hordozható csomag opcionális FFmpeg videorögzítője.
    if (Test-Path -LiteralPath (Join-Path $install 'ffmpeg.exe') -PathType Leaf) {
        Copy-Item -LiteralPath (Join-Path $install 'ffmpeg.exe') -Destination $payload
    }
    Copy-Item -LiteralPath (Join-Path $install 'TELEPITES.md') -Destination $payload
    Write-Host 'Payload tömörítése...'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $archive, [System.IO.Compression.CompressionLevel]::Fastest, $false)
    if ((Get-Item -LiteralPath $archive).Length -ge 2GB) { throw 'A csomag túl nagy a beágyazott egyfájlos telepítőhöz (2 GB). Csökkentsd a Unity Release méretét.' }
    Write-Host 'Egyfájlos Windows x64 telepítő készítése...'
    Invoke-DotNet publish (Join-Path $install 'Bootstrapper\EasyWall.Installer.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true "-p:PayloadPath=$archive" -o $bootstrap
    $exe = Join-Path $bootstrap 'EasyWall.exe'
    $verification = Start-Process -FilePath $exe -ArgumentList '--verify-payload' -Wait -PassThru
    if ($verification.ExitCode -ne 0) { throw 'A telepítő beágyazott csomagjának ellenőrzése sikertelen.' }
    Copy-Item -LiteralPath $exe -Destination $output -Force
    Write-Host "Elkészült: $output" -ForegroundColor Green
    Write-Host ('Méret: {0:N1} MB' -f ((Get-Item -LiteralPath $output).Length / 1MB))
    Write-Host 'A csomag csapatadatokat és URL-előzményeket tartalmazhat; csak jogosult személynek add át.'
}
finally {
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
