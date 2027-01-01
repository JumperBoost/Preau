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

function Droits([string] $Dossier) {
    (Get-Acl $Dossier).Access | ForEach-Object {
        [pscustomobject]@{ Sid = $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value; Type = "$($_.AccessControlType)"; Droits = $_.FileSystemRights; Suite = "$($_.InheritanceFlags)" }
    }
}

New-Service -Name 'Preau' -BinaryPathName "`"$cible\PreauService.exe`"" -StartupType Automatic | Out-Null
$debut = Get-Date
try {
    Start-Service 'Preau'
    Write-Host "Service démarré en $([int]((Get-Date) - $debut).TotalMilliseconds) ms"
    $etat = Envoyer @{ kind = 'Status' }
    Verifier ($etat.ok -and -not $etat.installed) 'le service répond, sans compte pour l''instant'
    $proprietaire = (Get-Acl $donnees).GetOwner([Security.Principal.SecurityIdentifier]).Value
    Verifier (-not (Test-Path "$donnees\piege.json") -and $proprietaire -eq 'S-1-5-18') 'un dossier préparé par un autre compte est mis de côté'

    Stop-Service 'Preau'
    # Le PC d'un élève qui avait déjà la version 0.1.0 : un seul compte standard, une copie, des réglages sans profil.
    New-LocalUser 'PreauEleve' -NoPassword | Out-Null
    Add-LocalGroupMember -SID 'S-1-5-32-545' -Member 'PreauEleve'
    $eleve = (Get-LocalUser 'PreauEleve').SID.Value
    $seance = '2026-12-30 10h15'
    New-Item "$donnees\Copies\$seance\Fichiers" -ItemType Directory -Force | Out-Null
    '{"start":"2026-12-30T10:15:00+01:00","modeName":"Maths"}' | Set-Content "$donnees\Copies\$seance\seance.json" -Encoding utf8NoBOM
    'réponse' | Set-Content "$donnees\Copies\$seance\Fichiers\Ma copie.odt" -Encoding utf8NoBOM
    '{"schema":1,"studentName":"Essai"}' | Set-Content "$donnees\reglages.json" -Encoding utf8NoBOM
    Start-Service 'Preau'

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

    # La version d'avant : sa copie va au premier élève, relié au seul compte standard de ce PC.
    $reglages = Get-Content "$donnees\reglages.json" -Raw | ConvertFrom-Json
    Verifier ($reglages.schema -eq 2 -and $reglages.students[0].name -eq 'Essai' -and $reglages.students[0].accountSid -eq $eleve) 'l''élève de la version précédente est repris, avec son compte'
    $copies = "$donnees\Copies\eleve-1"
    Verifier ((Get-Content "$copies\$seance\Fichiers\Ma copie.odt") -eq 'réponse') 'sa copie aussi'

    # Les copies : à relire par l'élève depuis sa session, jamais depuis un contrôle ni par un autre, et sans pouvoir les changer.
    $sid = (Get-LocalUser 'Examen').SID.Value
    $administration = 'S-1-5-18', 'S-1-5-32-544'
    function Verifier-Acces([string] $Dossier, [string[]] $Lecteurs, [string] $Quoi) {
        $droits = Droits $Dossier
        $droits | ForEach-Object { Write-Host "    $($_.Type) $($_.Sid) $($_.Droits) $($_.Suite)" }
        $autres = @($droits | Where-Object Sid -notin $administration)
        $ecriture = [Security.AccessControl.FileSystemRights]'Write, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
        Verifier ((@($autres.Sid) -join ' ') -eq ($Lecteurs -join ' ') -and -not ($autres | Where-Object { $_.Droits -band $ecriture })) $Quoi
    }
    Verifier-Acces "$copies\$seance\Fichiers\Ma copie.odt" @($eleve) 'l''élève relit sa copie sans pouvoir la changer, les autres ne la voient pas'
    Verifier (@(Droits "$donnees\Copies" | Where-Object { $_.Sid -notin $administration -and $_.Suite -ne 'None' }).Count -eq 0) 'le dossier de toutes les copies ne donne accès à aucune'
    Verifier (Envoyer @{ kind = 'DeleteCopy'; studentId = 'eleve-1'; copyFolder = $seance }).ok 'une copie se supprime'
    Verifier (-not (Test-Path "$copies\$seance")) 'elle n''est plus chez l''élève'
    $corbeille = "$donnees\Corbeille\eleve-1"
    Verifier-Acces "$corbeille\$seance\Fichiers\Ma copie.odt" @($eleve) 'l''élève la retrouve dans sa corbeille, sans pouvoir la changer'

    # L'élève, depuis son compte : il récupère une copie, et c'est tout.
    $mot = ConvertTo-SecureString 'Eleve-2027!' -AsPlainText -Force
    Set-LocalUser 'PreauEleve' -Password $mot
    function Envoyer-Eleve([hashtable] $Demande) {
        $reponse = Join-Path $env:TEMP 'preau-reponse.json'
        $script = Join-Path $env:PUBLIC 'preau-demande.ps1' # Un endroit que l'élève peut lire.
        "function Envoyer {$(${function:Envoyer})}", "Envoyer ('$($Demande | ConvertTo-Json -Compress)' | ConvertFrom-Json -AsHashtable) | ConvertTo-Json -Depth 9 -Compress" |
            Set-Content $script -Encoding utf8BOM
        Start-Process pwsh -Credential ([pscredential]::new('PreauEleve', $mot)) -WorkingDirectory $env:WINDIR -Wait -RedirectStandardOutput $reponse `
            -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $script
        Get-Content $reponse -Raw | ConvertFrom-Json
    }
    $refus = Envoyer-Eleve @{ kind = 'EraseCopy'; studentId = 'eleve-1'; copyFolder = $seance }
    Verifier ($refus.ok -eq $false -and (Test-Path "$corbeille\$seance\Fichiers\Ma copie.odt")) 'l''élève ne supprime rien définitivement'
    Verifier (Envoyer-Eleve @{ kind = 'RestoreCopy'; studentId = 'eleve-1'; copyFolder = $seance }).ok 'il récupère sa copie'
    Verifier-Acces "$copies\$seance\Fichiers\Ma copie.odt" @($eleve) 'l''élève la relit à nouveau'
    Verifier ((Envoyer @{ kind = 'DeleteCopy'; studentId = '..\Service'; copyFolder = 'x' }).ok -eq $false) 'une demande ne sort pas du dossier des copies'
    Verifier ((Envoyer @{ kind = 'EraseCopy'; studentId = 'eleve-1'; copyFolder = $seance }).ok -eq $false -and (Test-Path "$copies\$seance")) 'une copie gardée ne se supprime pas définitivement'
    Copy-Item "$copies\$seance" "$copies\2026-12-31 08h00" -Recurse
    Verifier (Envoyer @{ kind = 'DeleteCopy'; studentId = 'eleve-1'; copyFolder = '2026-12-31 08h00' }).ok 'une autre copie va dans la corbeille'
    Verifier (Envoyer @{ kind = 'EraseCopy'; studentId = 'eleve-1'; copyFolder = '2026-12-31 08h00' }).ok 'un administrateur la supprime définitivement'
    Verifier (-not (Test-Path "$corbeille\2026-12-31 08h00") -and (Test-Path "$copies\$seance\Fichiers\Ma copie.odt")) 'et seulement elle'

    $liste = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList'
    function Compte { (Get-ItemProperty $liste -ErrorAction SilentlyContinue).Examen }
    '{"hideAccount":true}' | Set-Content "$donnees\reglages.json" -Encoding utf8NoBOM
    Verifier (Envoyer @{ kind = 'ReloadSettings' }).ok 'les réglages sont relus'
    Start-Sleep 4
    Verifier ((Compte) -eq 0) 'le compte est masqué sur l''écran de connexion'
    Verifier (Envoyer @{ kind = 'ShowAccount' }).ok 'l''élève demande à commencer un contrôle'
    Start-Sleep 4
    Verifier ((Compte) -eq 1) 'le compte réapparaît le temps de l''ouvrir'
    Verifier (Envoyer @{ kind = 'SetPreferences'; studentId = 'eleve-1'; preferences = @{ appearance = @{ theme = 'Dark' }; clock = 'Hidden' } }).ok 'un élève garde ses préférences'
    $choix = Get-Content "$donnees\Preferences\eleve-1.json" -Raw | ConvertFrom-Json
    Verifier ($choix.clock -eq 'Hidden' -and $choix.appearance.theme -eq 'Dark') 'elles sont à part des réglages'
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
