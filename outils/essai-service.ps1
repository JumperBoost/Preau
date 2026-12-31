# Installe le vrai service, crée le compte, vérifie, puis remet Windows comme avant.
# À utiliser seulement sur une machine jetable.
param([Parameter(Mandatory)] [string] $Programme)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/canal.ps1"

$cible = Join-Path $env:ProgramFiles 'Preau'
$donnees = Join-Path $env:ProgramData 'Preau'
$politiques = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\SrpV2'
Copy-Item $Programme $cible -Recurse

# Un dossier préparé d'avance par un compte sans droits : le service ne doit pas s'en servir.
New-Item $donnees -ItemType Directory -Force | Out-Null
'{}' | Set-Content "$donnees\piege.json"
icacls $donnees /setowner '*S-1-5-32-545' | Out-Null
New-Service -Name 'Preau' -BinaryPathName "`"$cible\PreauService.exe`"" -StartupType Automatic | Out-Null
$debut = Get-Date
try {
    Start-Service 'Preau'
    Write-Host "Service démarré en $([int]((Get-Date) - $debut).TotalMilliseconds) ms"
    $etat = Envoyer @{ kind = 'Status' }
    Verifier ($etat.ok -and -not $etat.installed) 'le service répond, sans compte pour l''instant'
    $proprietaire = (Get-Acl $donnees).GetOwner([Security.Principal.SecurityIdentifier]).Value
    Verifier (-not (Test-Path "$donnees\piege.json") -and $proprietaire -eq 'S-1-5-18') 'un dossier préparé par un autre compte est mis de côté'

    $etat = Envoyer @{ kind = 'CreateAccount' }
    Verifier ($etat.ok -and $etat.installed -and $etat.accountName -eq 'Examen') 'le compte Examen est créé'
    Verifier ($null -ne (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'Windows connaît le compte'
    $groupes = Get-LocalGroupMember -SID 'S-1-5-32-544' | ForEach-Object Name
    Verifier (-not ($groupes -match 'Examen')) 'le compte n''est pas administrateur'

    $rapport = (Envoyer @{ kind = 'Check' }).report
    $rapport.items | ForEach-Object { Write-Host ("    {0,-8} {1} {2}" -f $_.state, $_.name, $_.detail) }
    Verifier (@($rapport.items | Where-Object state -in 'Blocked', 'Open', 'Failed').Count -eq 0) 'chaque logiciel est ouvert ou bloqué comme prévu'
    Verifier (@($rapport.items | Where-Object id -eq 'copies').state -eq 'Ok') 'une copie va dans le compte et en revient'
    Verifier ((Envoyer @{ kind = 'Start'; modeId = 'controle' }).ok -eq $false) 'un autre compte ne peut pas commencer un contrôle'

    # Les copies : à relire par l'élève depuis sa session, jamais depuis un contrôle, et sans pouvoir les changer.
    $sid = (Get-LocalUser 'Examen').SID.Value
    $droits = (Get-Acl "$donnees\Copies").Access | ForEach-Object {
        [pscustomobject]@{ Sid = $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value; Type = "$($_.AccessControlType)"; Droits = $_.FileSystemRights }
    }
    $droits | ForEach-Object { Write-Host "    $($_.Type) $($_.Sid) $($_.Droits)" }
    Verifier (@($droits | Where-Object { $_.Sid -eq $sid -and $_.Type -eq 'Deny' -and $_.Droits -eq 'FullControl' }).Count -eq 1) 'le compte Examen n''ouvre pas les anciennes copies'
    $ecriture = [Security.AccessControl.FileSystemRights]'Write, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
    Verifier (-not ($droits | Where-Object { $_.Type -eq 'Allow' -and $_.Sid -notin 'S-1-5-18', 'S-1-5-32-544' -and ($_.Droits -band $ecriture) })) 'personne d''autre ne change une copie'

    $liste = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList'
    function Compte { (Get-ItemProperty $liste -ErrorAction SilentlyContinue).Examen }
    '{"hideAccount":true}' | Set-Content "$donnees\reglages.json" -Encoding utf8NoBOM
    Verifier (Envoyer @{ kind = 'ReloadSettings' }).ok 'les réglages sont relus'
    Start-Sleep 4
    Verifier ((Compte) -eq 0) 'le compte est masqué sur l''écran de connexion'
    Verifier (Envoyer @{ kind = 'ShowAccount' }).ok 'l''élève demande à commencer un contrôle'
    Start-Sleep 4
    Verifier ((Compte) -eq 1) 'le compte réapparaît le temps de l''ouvrir'
    Verifier (Envoyer @{ kind = 'SetAppearance'; appearance = @{ theme = 'Dark' } }).ok 'le thème change depuis la session de l''élève'
    $reglages = Get-Content "$donnees\reglages.json" -Raw | ConvertFrom-Json
    Verifier ($reglages.hideAccount -and $reglages.appearance.theme -eq 'Dark') 'les autres réglages restent'
    Envoyer @{ kind = 'ReportCrash'; crash = 'Erreur d''essai' } | Out-Null
    Verifier ([bool](Select-String "$donnees\Service\journal.txt" -Pattern 'Erreur d''essai' -Quiet)) 'une panne d''écran est notée dans le journal'
    Verifier (Envoyer @{ kind = 'CheckSoon' }).ok 'une vérification se demande sans attendre'
    Verifier (Envoyer @{ kind = 'SetPassword'; password = 'Essai-2027!' }).ok 'le mot de passe du compte change'
    Verifier (Envoyer @{ kind = 'SetPassword' }).ok 'le mot de passe s''enlève'
    $images = Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\$sid"
    Verifier ($images.Image448 -like '*\Preau\compte.png') 'le compte a son image'

    # Quelqu'un supprime le compte dans les Paramètres de Windows, puis l'élève veut commencer un contrôle.
    Verifier (Envoyer @{ kind = 'SetPassword'; password = 'Essai-2027!' }).ok 'un mot de passe est choisi'
    Verifier ($null -eq (Envoyer @{ kind = 'Status' }).accountRecreated) 'le compte est celui d''origine'
    Remove-LocalUser 'Examen'
    Verifier (Envoyer @{ kind = 'ShowAccount' }).ok 'le contrôle se lance quand même'
    $refait = Get-LocalUser 'Examen' -ErrorAction SilentlyContinue
    Verifier ($refait -and $refait.SID.Value -ne $sid) 'le compte supprimé est refait'
    $sid = $refait.SID.Value
    Verifier ($null -ne (Envoyer @{ kind = 'Status' }).accountRecreated) 'Gestion peut dire que le compte a été refait'
    Verifier (@(Get-ChildItem 'C:\Users' -Filter 'Examen*').Count -eq 1) 'l''ancien dossier du compte ne reste pas'
    Verifier (Envoyer @{ kind = 'SetPassword' }).ok 'le compte refait accepte un mot de passe'
    $rapport = (Envoyer @{ kind = 'Check' }).report
    $rapport.items | ForEach-Object { Write-Host ("    {0,-8} {1} {2}" -f $_.state, $_.name, $_.detail) }
    Verifier (@($rapport.items | Where-Object state -in 'Blocked', 'Open', 'Failed').Count -eq 0) 'le filtre vise le nouveau compte'
    Verifier (@((Get-Acl "$donnees\Copies").Access | Where-Object { $_.AccessControlType -eq 'Deny' -and
        $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -eq $sid }).Count -eq 1) 'le nouveau compte n''ouvre pas les anciennes copies'

    $service = Get-Process PreauService
    Write-Host ("Mémoire du service : {0:0.0} Mo" -f ($service.PrivateMemorySize64 / 1MB))

    # Une panne : le service est tué, puis relancé. Il doit retrouver le compte.
    Stop-Process -Id $service.Id -Force
    $service.WaitForExit()
    Start-Service 'Preau'
    Verifier (Envoyer @{ kind = 'Status' }).installed 'le service retrouve le compte après une panne'

    foreach ($etape in 'Internet', 'Software', 'Account') {
        $retrait = Envoyer @{ kind = 'Undo'; step = $etape }
        Verifier $retrait.ok "retrait, $etape $($retrait.message)"
    }
    Verifier ($null -eq (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'le compte est supprimé'
    Verifier ($null -eq (Compte)) 'plus aucune trace sur l''écran de connexion'
    Verifier (-not (Test-Path "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\$sid")) 'l''image du compte est retirée'
    Verifier (-not (Test-Path $politiques)) 'plus aucune règle de blocage'
    Verifier (-not (Get-ChildItem 'C:\Users' -Filter 'Examen*')) 'le dossier du compte est supprimé'
}
finally {
    Get-Content "$donnees\Service\journal.txt" -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "journal  $_" }
}
