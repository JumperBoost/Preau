# Lance les essais qui changent Windows, avec les droits du système.
# À utiliser seulement sur une machine jetable : le compte, le filtre et le réseau sont vraiment modifiés.
param([string] $Projet = 'tests/Preau.Windows.Tests', [int] $Minutes = 8)
$ErrorActionPreference = 'Stop'

$dotnet = (Get-Command dotnet).Source
$sortie = Join-Path $env:RUNNER_TEMP 'essai-windows.txt'
$resultat = Join-Path $env:RUNNER_TEMP 'essai-windows.code'
$commande = Join-Path $env:RUNNER_TEMP 'essai-windows.cmd'
$dossier = (Resolve-Path $Projet).Path
Set-Content -LiteralPath $commande -Encoding ASCII -Value @"
@echo off
set PREAU_MACHINE_JETABLE=1
set DOTNET_CLI_HOME=$env:RUNNER_TEMP
set DOTNET_NOLOGO=1
"$dotnet" test "$dossier" --no-build --configuration Release --logger "console;verbosity=detailed" > "$sortie" 2>&1
echo %ERRORLEVEL%> "$resultat"
"@
Remove-Item -LiteralPath $resultat, $sortie -ErrorAction SilentlyContinue

$action = New-ScheduledTaskAction -Execute "$env:WINDIR\System32\cmd.exe" -Argument "/c `"$commande`""
$systeme = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$options = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes $Minutes)
Register-ScheduledTask -TaskName 'PreauEssai' -Action $action -Principal $systeme -Settings $options -Force | Out-Null
Start-ScheduledTask -TaskName 'PreauEssai'

# Le fichier de résultat est la seule preuve que les essais sont allés au bout : l'état de la tâche ment au démarrage.
$limite = (Get-Date).AddMinutes($Minutes)
while (-not (Test-Path -LiteralPath $resultat) -and (Get-Date) -lt $limite) { Start-Sleep -Seconds 1 }
Unregister-ScheduledTask -TaskName 'PreauEssai' -Confirm:$false
$texte = Get-Content -LiteralPath $sortie -Encoding UTF8 -Raw
Write-Host $texte
if (-not (Test-Path -LiteralPath $resultat)) { throw "Les essais ne se sont pas terminés en $Minutes minutes." }
if ($texte -match 'Skipped:\s+[1-9]') { throw 'Des essais ont été ignorés.' }
exit [int](Get-Content -LiteralPath $resultat)
