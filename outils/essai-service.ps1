# Installe le vrai service, crée le compte, vérifie, puis remet Windows comme avant.
# À utiliser seulement sur une machine jetable.
param([Parameter(Mandatory)] [string] $Programme)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/canal.ps1"

$cible = Join-Path $env:ProgramFiles 'Preau'
$donnees = Join-Path $env:ProgramData 'Preau'
$politiques = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\SrpV2'
Copy-Item $Programme $cible -Recurse
New-Service -Name 'Preau' -BinaryPathName "`"$cible\PreauService.exe`"" -StartupType Automatic | Out-Null
$debut = Get-Date
try {
    Start-Service 'Preau'
    Write-Host "Service démarré en $([int]((Get-Date) - $debut).TotalMilliseconds) ms"
    $etat = Envoyer @{ kind = 'Status' }
    Verifier ($etat.ok -and -not $etat.installed) 'le service répond, sans compte pour l''instant'

    $etat = Envoyer @{ kind = 'CreateAccount' }
    Verifier ($etat.ok -and $etat.installed -and $etat.accountName -eq 'Examen') 'le compte Examen est créé'
    Verifier ($null -ne (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'Windows connaît le compte'
    $groupes = Get-LocalGroupMember -SID 'S-1-5-32-544' | ForEach-Object Name
    Verifier (-not ($groupes -match 'Examen')) 'le compte n''est pas administrateur'

    $rapport = (Envoyer @{ kind = 'Check' }).report
    $rapport.items | ForEach-Object { Write-Host ("    {0,-8} {1} {2}" -f $_.state, $_.name, $_.detail) }
    Verifier (@($rapport.items | Where-Object state -in 'Blocked', 'Open', 'Failed').Count -eq 0) 'chaque logiciel est ouvert ou bloqué comme prévu'
    Verifier ((Envoyer @{ kind = 'Start'; modeId = 'controle' }).ok -eq $false) 'un autre compte ne peut pas commencer un contrôle'
    $droits = (Get-Acl "$donnees\Copies").Access | ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value }
    Verifier (-not ($droits | Where-Object { $_ -notin 'S-1-5-18', 'S-1-5-32-544' })) 'les copies sont réservées au service et aux administrateurs'
    $service = Get-Process PreauService
    Write-Host ("Mémoire du service : {0:0.0} Mo" -f ($service.PrivateMemorySize64 / 1MB))

    # Une panne : le service est tué, puis relancé. Il doit retrouver le compte.
    Stop-Process -Id $service.Id -Force
    $service.WaitForExit()
    Start-Service 'Preau'
    Verifier (Envoyer @{ kind = 'Status' }).installed 'le service retrouve le compte après une panne'

    $retrait = Envoyer @{ kind = 'Undo' }
    $retrait.undone | ForEach-Object { Write-Host "    $($_.step) : $(if ($_.failure) { $_.failure } else { 'rétabli' })" }
    Verifier $retrait.ok 'Windows est remis comme avant'
    Verifier ($null -eq (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'le compte est supprimé'
    Verifier (-not (Test-Path $politiques)) 'plus aucune règle de blocage'
    Verifier (-not (Get-ChildItem 'C:\Users' -Filter 'Examen*')) 'le dossier du compte est supprimé'
}
finally {
    Get-Content "$donnees\Service\journal.txt" -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "journal  $_" }
}
