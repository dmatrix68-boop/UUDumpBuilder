<#
.SYNOPSIS
  Baut die Release-Pakete wie ein GitHub-Release – lokal oder im Release-Workflow (release.yml).
  Vorlage: tools/build-release.ps1 von Win-ProfileKit.

.DESCRIPTION
  Ergebnis im Ordner dist\ im Repo-Root (wie bei ExplorerTabUtility; per .gitignore ausgenommen):
    UUDumpBuilder-<Version>-win-x64.zip        self-contained – keine .NET-Installation nötig (empfohlen)
    UUDumpBuilder-<Version>-win-x64-light.zip  ohne Runtime – nutzt die installierte .NET-10-Desktop-Runtime
    SHA256SUMS.txt
  Zwischenstände (entpackte Pakete) in <ArtifactsDir>\out (Standard: artifacts\release\out).
  Die CI (build.yml) baut die Pakete bei jedem Push und Pull Request mit diesem Skript und hängt dist\ als
  Artefakt an den Lauf; release.yml veröffentlicht denselben Ordner als GitHub-Release.

  Version: -Version oder der letzte Git-Tag vX.Y.Z. Liegen Commits nach dem Tag oder Änderungen vor, heißen die
  Dateien z. B. …-1.0.0-dev.3.g69c320a.dirty-… (das Programm selbst trägt dann Version 1.0.0, siehe
  Directory.Build.targets).

  Prüfungen: Unit-Tests, Paket-Inhalt, Starttest der Oberfläche (-SkipTests / -SkipGuiTest zum Abschalten).
  Release-Builds fordern Administratorrechte an: Der Starttest löst lokal eine UAC-Abfrage aus und ist für den
  CI-Runner gedacht (dort läuft alles bereits mit Adminrechten).

.EXAMPLE
  pwsh tools\build-release.ps1 -SkipGuiTest
.EXAMPLE
  pwsh tools\build-release.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')] [string] $Version,
    [string] $OutDir = (Split-Path $PSScriptRoot),
    [string] $ArtifactsDir = (Join-Path (Split-Path $PSScriptRoot) 'artifacts\release'),
    [switch] $SkipTests,
    [switch] $SkipGuiTest
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Push-Location $root
try {
    function Step([string] $Text) { Write-Host "`n=== $Text" -ForegroundColor Cyan }
    function Invoke-Native([string] $Exe, [string[]] $Arguments) {
        & $Exe @Arguments
        if ($LASTEXITCODE -ne 0) { throw "$Exe $($Arguments -join ' '): Exitcode $LASTEXITCODE" }
    }

    # ---- Version: vorgegeben (Release) oder aus dem letzten Git-Tag (lokal)
    $versionArgs = @()
    if ($Version) {
        $label = $Version
        $versionArgs = @("-p:Version=$Version")
    }
    else {
        $describe = (git --no-optional-locks describe --tags --match 'v[0-9]*' --long --dirty 2>$null)
        if ($LASTEXITCODE -ne 0 -or $describe -notmatch '^v(\d+\.\d+\.\d+)-(\d+)-g([0-9a-f]+)(-dirty)?$') {
            throw 'Kein Git-Tag vX.Y.Z gefunden – Version mit -Version angeben.'
        }
        $label = $Matches[1]
        if ($Matches[2] -ne '0' -or $Matches[4]) { $label += "-dev.$($Matches[2]).g$($Matches[3])" }
        if ($Matches[4]) { $label += '.dirty' }
    }
    Write-Host "Version: $label" -ForegroundColor Green

    $out = Join-Path $ArtifactsDir 'out'
    $dist = Join-Path $OutDir 'dist'
    foreach ($d in $out, $dist) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
    New-Item $out, $dist -ItemType Directory -Force | Out-Null
    $sc = Join-Path $out 'sc'; $fd = Join-Path $out 'fd'

    if (-not $SkipTests) {
        Step 'Unit-Tests'
        Invoke-Native dotnet (@('test', 'tests/UUDumpBuilder.Core.Tests', '-c', 'Release', '--logger', 'console;verbosity=minimal') + $versionArgs)
    }

    Step '1) self-contained – läuft ohne installierte .NET-Runtime'
    Invoke-Native dotnet (@('publish', 'src/UUDumpBuilder.App', '-c', 'Release', '-r', 'win-x64', '--self-contained',
        '-p:DebugType=none', '-o', $sc) + $versionArgs)

    Step '2) Light – ohne Runtime: .NET 10 Desktop Runtime kommt vom System'
    Invoke-Native dotnet (@('publish', 'src/UUDumpBuilder.App', '-c', 'Release', '-r', 'win-x64', '--no-self-contained',
        '-p:DebugType=none', '-o', $fd) + $versionArgs)

    Step 'Paket-Inhalt'
    foreach ($d in $sc, $fd) {
        foreach ($f in 'UUDumpBuilder.exe', 'UUDumpBuilder.Core.dll', 'libwim-15.dll') {
            if (-not (Test-Path (Join-Path $d $f))) { throw "${d}: $f fehlt" }
        }
        $pdb = Get-ChildItem $d -Filter *.pdb -Recurse
        if ($pdb) { throw "${d}: Debug-Symbole im Paket: $($pdb.Name -join ', ')" }
    }
    if (-not (Test-Path "$sc\hostfxr.dll")) { throw 'self-contained-Paket: hostfxr.dll fehlt' }
    if (Test-Path "$fd\hostfxr.dll") { throw 'Light-Paket enthält die .NET-Runtime (hostfxr.dll)' }
    $exeVersion = (Get-Item "$sc\UUDumpBuilder.exe").VersionInfo.ProductVersion
    Write-Host "UUDumpBuilder.exe: $exeVersion"
    if ($Version -and -not $exeVersion.StartsWith($Version)) { throw "Programmversion $exeVersion passt nicht zu $Version" }

    if (-not $SkipGuiTest) {
        Step 'Starttest Oberfläche (self-contained)'
        & ./tools/gui-startup-test.ps1 -Exe "$sc\UUDumpBuilder.exe"
        if ($LASTEXITCODE -ne 0) { throw "gui-startup-test.ps1 (self-contained): Exitcode $LASTEXITCODE" }

        Step 'Starttest Oberfläche (Light)'
        & ./tools/gui-startup-test.ps1 -Exe "$fd\UUDumpBuilder.exe" -Seconds 15
        if ($LASTEXITCODE -ne 0) { throw "gui-startup-test.ps1 (Light): Exitcode $LASTEXITCODE" }
    }

    Step 'Pakete'
    Compress-Archive "$sc\*" (Join-Path $dist "UUDumpBuilder-$label-win-x64.zip")
    Compress-Archive "$fd\*" (Join-Path $dist "UUDumpBuilder-$label-win-x64-light.zip")
    Get-ChildItem $dist -Filter *.zip | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } |
        Set-Content (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
    Get-ChildItem $dist | ForEach-Object { '{0,-48} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
    Write-Host "`nFertig: $dist" -ForegroundColor Green
}
finally { Pop-Location }
