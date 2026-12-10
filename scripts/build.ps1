param([switch]$Publish, [switch]$Smoke, [string]$OutputDirectory = 'artifacts\CultoPro')
# Keep the default installation path stable across releases so shortcuts remain valid.
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if ($Publish) {
    $targetExe = [IO.Path]::GetFullPath((Join-Path $projectRoot (Join-Path $OutputDirectory 'CultoStudio.exe')))
    if (Get-Process -Name CultoStudio -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $targetExe }) {
        throw 'Cierra Luxon antes de actualizar esta instalación. Después podrás abrirlo con el mismo acceso.'
    }
}
$sdk = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $sdk)) { $sdk = (Get-Command dotnet -ErrorAction Stop).Source }
Push-Location -LiteralPath $projectRoot
try {
    & $sdk build CultoStudio.slnx -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación.' }
    & $sdk test tests/Culto.Core.Tests/Culto.Core.Tests.csproj -c Release --no-build --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas del núcleo.' }
    & $sdk test tests/Culto.Remote.Tests/Culto.Remote.Tests.csproj -c Release --no-build --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas del mando.' }
    if ($Smoke) {
        & $sdk run --project tests/Culto.Desktop.Smoke -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Falló el ensayo de escritorio.' }
        & $sdk run --project tests/Culto.Renderer.Smoke -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Falló el ensayo del reproductor.' }
        Get-Content -LiteralPath 'tests\Culto.Renderer.Smoke\fixtures\result.txt'
    }
    if ($Publish) {
        $destination = [System.IO.Path]::GetFullPath((Join-Path $projectRoot $OutputDirectory))
        $localDataRoot = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'CultoStudio'))
        if ($destination.Length -le 3 -or $destination.TrimEnd('\') -eq $localDataRoot.TrimEnd('\')) {
            throw "Ruta de destino inválida para publicar: $destination"
        }
        $runtime = Join-Path $projectRoot 'artifacts\ObsMoveRuntime'
        if (-not (Test-Path -LiteralPath (Join-Path $runtime 'manifest.json'))) {
            throw 'Prepara primero el motor con scripts\prepare-obs-move.ps1 (no ejecuta OBS ni instala programas).'
        }
        if (Test-Path -LiteralPath $destination) {
            Get-ChildItem -LiteralPath $destination -Force |
                Where-Object { $_.Name -ne 'Content' } |
                Remove-Item -Recurse -Force
        }
        New-Item -ItemType Directory -Path $destination -Force | Out-Null
        & $sdk publish src/Culto.Desktop/Culto.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o $destination --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación local.' }
        # Strip non-x64 LibVLC binaries (~193 MB) and unused CefSharp locales (~47 MB) from the win-x64 publish.
        foreach ($unusedArch in @('libvlc\win-x86', 'libvlc\win-arm64')) {
            $unusedPath = Join-Path $destination $unusedArch
            if (Test-Path -LiteralPath $unusedPath) { Remove-Item -LiteralPath $unusedPath -Recurse -Force }
        }
        $cefLocales = Join-Path $destination 'locales'
        if (Test-Path -LiteralPath $cefLocales) {
            Get-ChildItem -LiteralPath $cefLocales -Filter '*.pak' -File |
                Where-Object { $_.Name -notmatch '^(es|en)([-_.].*)?\.pak$' } |
                Remove-Item -Force
        }
        & $sdk publish src/Culto.MoveHost/Culto.MoveHost.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o (Join-Path $destination 'MoveHost') --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación del motor Move.' }
        $bundledRuntime = Join-Path $destination 'Runtime\ObsMove'
        New-Item -ItemType Directory -Path $bundledRuntime -Force | Out-Null
        Get-ChildItem -LiteralPath $runtime -Force | Where-Object Name -ne '.downloads' | Copy-Item -Destination $bundledRuntime -Recurse -Force
        Copy-Item -LiteralPath (Join-Path $projectRoot 'README.md'), (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') -Destination $destination
        $documentation = Join-Path $destination 'docs'
        New-Item -ItemType Directory -Path $documentation -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\formato-biblia.md'), (Join-Path $projectRoot 'docs\validacion.md'), (Join-Path $projectRoot 'docs\importacion-biblia-local.md'), (Join-Path $projectRoot 'docs\obs-move-native.md') -Destination $documentation
        Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\stream-deck.md'), (Join-Path $projectRoot 'docs\mando-movil.md'), (Join-Path $projectRoot 'docs\crear-paquetes.md') -Destination $documentation
        $streamDeckInstaller = Join-Path $projectRoot 'artifacts\StreamDeck\com.cultostudio.control.streamDeckPlugin'
        if (Test-Path -LiteralPath $streamDeckInstaller) {
            $streamDeckDirectory = Join-Path $destination 'StreamDeck'
            New-Item -ItemType Directory -Path $streamDeckDirectory -Force | Out-Null
            Copy-Item -LiteralPath $streamDeckInstaller -Destination $streamDeckDirectory -Force
        }
        Write-Output ('Aplicación disponible en: ' + (Join-Path $destination 'CultoStudio.exe'))
    }
}
finally { Pop-Location }
