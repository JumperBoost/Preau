# Lance les essais qui changent Windows, avec les droits du système.
# À utiliser seulement sur une machine jetable : le compte, le filtre et le réseau sont vraiment modifiés.
param([string] $Projet = 'tests/Preau.Windows.Tests', [int] $Minutes = 14)
$ErrorActionPreference = 'Stop'

$dotnet = (Get-Command dotnet).Source
$sortie = Join-Path $env:RUNNER_TEMP 'essai-windows.txt'
$resultat = Join-Path $env:RUNNER_TEMP 'essai-windows.code'
$commande = Join-Path $env:RUNNER_TEMP 'essai-windows.cmd'
$nom = Split-Path $Projet -Leaf
$programme = (Resolve-Path "$Projet/bin/Release/net10.0/$nom.dll").Path
$enSession = 'DesktopTests' # Eux ont besoin d'un Bureau, et des choix que Windows fait dans un compte ordinaire.
Set-Content -LiteralPath $commande -Encoding ASCII -Value @"
@echo off
set PREAU_MACHINE_JETABLE=1
set DOTNET_CLI_HOME=$env:RUNNER_TEMP
set DOTNET_NOLOGO=1
"$dotnet" vstest "$programme" --TestCaseFilter:"FullyQualifiedName!~$enSession" --logger:"console;verbosity=detailed" > "$sortie" 2>&1
> "$resultat" echo %ERRORLEVEL%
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
$texte = [IO.File]::ReadAllText($sortie)
Write-Host $texte
if (-not (Test-Path -LiteralPath $resultat)) { throw "Les essais ne se sont pas terminés en $Minutes minutes." }
$code = (Get-Content -LiteralPath $resultat -Raw).Trim()
if ($code -ne '0' -or $texte -notmatch 'Passed:\s+[1-9]' -or $texte -match 'Skipped:\s+[1-9]') {
    throw "Essais en échec, ignorés ou absents (code « $code », $($texte.Length) caractères lus)."
}

$env:PREAU_MACHINE_JETABLE = '1'
& $dotnet vstest $programme --TestCaseFilter:"FullyQualifiedName~$enSession" | Tee-Object -Variable lignes
if ($LASTEXITCODE -ne 0 -or "$lignes" -match 'Skipped:\s+[1-9]') { throw 'Les essais dans la session ont échoué, ou ont été ignorés.' }
