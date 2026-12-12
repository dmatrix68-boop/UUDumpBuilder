<#
  Startet die Oberfläche und prüft, ob sie läuft (fängt Fehler beim Laden von XAML, fehlende Abhängigkeiten
  und Abstürze beim Start ab). Vorlage: tools/gui-startup-test.ps1 von Win-ProfileKit.
  Release-Builds fordern Administratorrechte an – ohne erhöhte Shell erscheint eine UAC-Abfrage.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
    [int] $Seconds = 20
)
$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path $Exe).Path
$exeDir = Split-Path $exePath

$start = Get-Date
$proc = Start-Process -FilePath $exePath -PassThru -WorkingDirectory $exeDir
Start-Sleep -Seconds $Seconds
$proc.Refresh()

if ($proc.HasExited) {
    Write-Host "Oberfläche hat sich nach dem Start beendet (Exitcode $($proc.ExitCode))." -ForegroundColor Red
    $crash = Join-Path $env:LOCALAPPDATA 'UUDumpBuilder\crash.log'
    if (Test-Path $crash) { Write-Host '--- crash.log'; Get-Content $crash -Tail 30 }
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $start } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in '.NET Runtime', 'Application Error', 'Windows Error Reporting' } |
        Select-Object -First 5 | ForEach-Object { Write-Host "--- $($_.ProviderName)"; Write-Host $_.Message }
    exit 1
}

$title = $proc.MainWindowTitle
Write-Host "Oberfläche läuft seit $Seconds s (PID $($proc.Id), Fenstertitel '$title', Arbeitsspeicher $([math]::Round($proc.WorkingSet64 / 1MB)) MB)."
Stop-Process -Id $proc.Id -Force
if ($title -notlike 'UUDumpBuilder*') { Write-Host "Warnung: unerwarteter Fenstertitel '$title' (ohne interaktive Sitzung möglich)." -ForegroundColor Yellow }
Write-Host 'Starttest bestanden.' -ForegroundColor Green
exit 0
