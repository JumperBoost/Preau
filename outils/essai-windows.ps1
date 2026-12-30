# Lance les essais qui changent Windows, avec les droits du système.
# À utiliser seulement sur une machine jetable : le compte, le filtre et le réseau sont vraiment modifiés.
param([string] $Projet = 'tests/Preau.Windows.Tests', [int] $Minutes = 8)
$ErrorActionPreference = 'Stop'

$dotnet = (Get-Command dotnet).Source
$sortie = Join-Path $env:RUNNER_TEMP 'essai-windows.txt'
$commande = Join-Path $env:RUNNER_TEMP 'essai-windows.cmd'
$dossier = (Resolve-Path $Projet).Path
Set-Content -LiteralPath $commande -Encoding ASCII -Value @"
@echo off
set PREAU_MACHINE_JETABLE=1
set DOTNET_CLI_HOME=$env:RUNNER_TEMP
set DOTNET_NOLOGO=1
"$dotnet" test "$dossier" --no-build --configuration Release --logger "console;verbosity=detailed" > "$sortie" 2>&1
"@

$action = New-ScheduledTaskAction -Execute "$env:WINDIR\System32\cmd.exe" -Argument "/c `"$commande`""
$systeme = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$options = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes $Minutes)
Register-ScheduledTask -TaskName 'PreauEssai' -Action $action -Principal $systeme -Settings $options -Force | Out-Null
Start-ScheduledTask -TaskName 'PreauEssai'
do {
    Start-Sleep -Seconds 1
    $etat = (Get-ScheduledTask -TaskName 'PreauEssai').State
} while ($etat -eq 'Running' -or $etat -eq 'Queued')
$code = (Get-ScheduledTaskInfo -TaskName 'PreauEssai').LastTaskResult
Unregister-ScheduledTask -TaskName 'PreauEssai' -Confirm:$false
Get-Content -LiteralPath $sortie -Encoding UTF8
exit $code
