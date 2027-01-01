# Installe Préau par ses écrans, avec LibreOffice et les extensions, l'essaie, puis le retire.
# À utiliser seulement sur une machine jetable.
param([Parameter(Mandatory)] [string] $Installation, [string] $InstallationCassee)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/canal.ps1"
. "$PSScriptRoot/ecran.ps1"
$cible = Join-Path $env:ProgramFiles 'Preau'
$donnees = Join-Path $env:ProgramData 'Preau'
$retrait = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Preau'

function Mesurer([string] $Quoi, [scriptblock] $Action) {
    $debut = Get-Date
    & $Action
    Write-Host ("    {0} : {1:0.0} s" -f $Quoi, ((Get-Date) - $debut).TotalSeconds)
}

function AttendreAide([string] $Page) {
    $limite = (Get-Date).AddSeconds(60)
    do { Start-Sleep 1; $titres = @(Get-Process msedge -ErrorAction SilentlyContinue | Where-Object MainWindowTitle).MainWindowTitle }
    until ($titres -like "$Page, aide de Préau*" -or (Get-Date) -gt $limite)
    Write-Host "    navigateur : $($titres -join ' | ')"
    Verifier ([bool]($titres -like "$Page, aide de Préau*")) "l'aide s'ouvre dans le navigateur, à la page « $Page »"
    Get-Process msedge | Stop-Process -Force
}

try {
    # Le fichier reste ouvert tant que ses écrans le sont.
    $fichier = Start-Process $Installation -PassThru
    Mesurer 'ouverture' { Attendre 'Ce PC convient' 90 }
    Write-Host "    $((Textes) -join ' | ')"
    Cliquer 'Continuer'
    Attendre 'Le compte Examen'
    Cliquer 'Continuer'
    Attendre 'Remplir la trousse'
    Write-Host "    $((Textes) -join ' | ')"
    Cliquer 'Continuer'
    Attendre 'Prêt à installer'
    Write-Host "    $((Textes) -join ' | ')"
    Verifier (-not (Test-Path $cible) -and -not (Test-Path $donnees) -and -not (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'rien n''est installé avant le bouton'
    Cliquer 'Installer'
    Mesurer 'installation complète' { Attendre 'Terminer' 900 }
    Write-Host "    $((Textes) -join ' | ')"
    Verifier ((Textes) -contains 'Préau est installé') 'tout s''est installé'
    Verifier ($null -ne (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'le compte Examen existe'
    Verifier ((Get-ItemProperty $retrait).UninstallString -like '*--retrait') 'Préau est dans les applications installées'
    Verifier (Test-Path "$env:ProgramFiles\LibreOffice\program\soffice.exe") 'LibreOffice est installé'
    Verifier ([bool](Get-ChildItem "$env:PUBLIC\Desktop" -Filter 'LibreOffice*.lnk')) 'LibreOffice a son raccourci sur le Bureau'
    Verifier (@(Get-ChildItem "$donnees\Aides" -Filter *.oxt).Count -eq 2) 'les deux extensions sont rangées'
    Verifier (-not (Get-ChildItem $env:ProgramData -Filter 'Preau.ecarte-*')) 'l''installation ne se méfie pas de son propre dossier'
    (Envoyer @{ kind = 'Status' }).report.items | ForEach-Object { Write-Host ("    {0,-8} {1} {2}" -f $_.state, $_.name, $_.detail) }
    foreach ($mode in 'controle', 'sans-correcteur', 'maths') {
        Verifier (Test-Path "$donnees\Modeles\$mode\preau.txt") "LibreOffice est prêt pour le mode $mode"
    }

    # Le même LibreOffice que l'élève : la voix répond, et la feuille s'enregistre pendant qu'on écrit.
    $essai = Join-Path $env:TEMP 'preau-voix'
    Copy-Item "$donnees\Modeles\controle" $essai -Recurse
    $adresse = ([Uri] $essai).AbsoluteUri
    $lecture = Start-Process "$env:ProgramFiles\LibreOffice\program\soffice.exe" -PassThru -ArgumentList '--headless', "-env:UserInstallation=$adresse",
        "`"macro:///Preau.Lecture.TestVoice(\`"$adresse\`",\`"The children were playing in the yard.\`")`""
    $limite = (Get-Date).AddSeconds(60)
    while (-not (Test-Path "$essai\voix.txt") -and (Get-Date) -lt $limite) { Start-Sleep 1 }
    Start-Sleep 1
    $voix = (Get-Content "$essai\voix.txt" -Raw -ErrorAction SilentlyContinue)?.Trim()
    $son = (Get-Item "$essai\essai.wav" -ErrorAction SilentlyContinue).Length
    Write-Host "    $voix ($son octets)"
    Get-Process soffice.bin, soffice -ErrorAction SilentlyContinue | Stop-Process -Force
    Verifier ($voix -like '*LU' -and $son -gt 20000) 'une voix de Windows lit dans LibreOffice'
    $env:PREAU_LIBREOFFICE = "$env:ProgramFiles\LibreOffice\program"
    dotnet test "$PSScriptRoot/../tests/Preau.Core.Tests" --configuration Release --filter 'FullyQualifiedName~LibreOfficeEndToEndTests' --logger 'console;verbosity=normal' | Out-Host
    Verifier ($LASTEXITCODE -eq 0) 'LibreOffice enregistre la feuille et crée son PDF'

    Cliquer 'Ouvrir Gestion'
    Mesurer 'Gestion' { Attendre 'Vérifier maintenant' 60 }
    Verifier ($fichier.WaitForExit(30000)) 'l''installation s''est fermée'
    Verifier (-not (Get-ChildItem "$env:WINDIR\Temp" -Filter 'Preau-Installation-*')) 'le dossier provisoire est effacé'
    Write-Host "    $((Textes) -join ' | ')"
    Verifier ([bool]((Textes) -match '^Prêt')) 'Gestion dit que le PC est prêt'
    foreach ($page in 'Modes', 'Logiciels', 'Internet', 'Réglages') {
        Cliquer $page
        Attendre 'Retour à l''accueil'
        Cliquer 'Retour à l''accueil'
        Attendre 'Vérifier maintenant'
    }

    # Windows oublie la fin de l'adresse d'un fichier : l'aide doit quand même s'ouvrir à la page où l'on est.
    Cliquer 'Modes'
    Attendre 'Retour à l''accueil'
    Cliquer 'Aide'
    AttendreAide 'Modes'
    Cliquer 'Retour à l''accueil'
    Attendre 'Vérifier maintenant'

    # Depuis la session d'un élève, c'est le service qui l'ouvre. Il n'ouvre rien d'autre qu'un site ou l'aide.
    Verifier (Envoyer @{ kind = 'OpenPage'; address = "$(([Uri] $cible).AbsoluteUri)/Aide/eleve.html?font=Luciole#copies" }).ok 'le service ouvre l''aide'
    AttendreAide 'Retrouver ses copies'
    Verifier (-not (Envoyer @{ kind = 'OpenPage'; address = 'file:///C:/Windows/System32/cmd.exe' }).ok) 'le service refuse d''ouvrir un programme'

    (Start-Process "$cible\Preau.exe" '--gestion' -PassThru).WaitForExit(20000) | Out-Null
    Verifier (@(Get-Process Preau).Count -eq 1) 'ouvrir Gestion deux fois montre la même fenêtre'
    Get-Process Preau | ForEach-Object { Write-Host ("    mémoire de Gestion : {0:0} Mo" -f ($_.PrivateMemorySize64 / 1MB)) }
    Verifier (Test-Path "$cible\compte.png") 'l''image du compte est là'
    Verifier (Test-Path "$cible\barre-des-taches.xml") 'la barre des tâches du compte aussi'
    $raccourci = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Préau.lnk'
    $bureau = Join-Path $env:PUBLIC 'Desktop\Préau.lnk'
    foreach ($lien in $raccourci, $bureau) {
        Verifier ((New-Object -ComObject WScript.Shell).CreateShortcut($lien).TargetPath -eq "$cible\Preau.exe") "raccourci : $lien"
    }

    # La même version par-dessus elle-même, comme le service le fait la nuit. Gestion est encore ouverte,
    # et Préau l'est aussi dans une autre session.
    $ailleurs = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask 'Preau-essai' -Action (New-ScheduledTaskAction "$cible\Preau.exe" '--gestion') -Principal $ailleurs -Force | Out-Null
    Start-ScheduledTask 'Preau-essai'
    Start-Sleep 5
    Write-Host "    résultat de la tâche : $((Get-ScheduledTaskInfo 'Preau-essai').LastTaskResult), sessions : $((Get-Process Preau).SessionId -join ', ')"
    Verifier ([bool](Get-Process Preau | Where-Object SessionId -eq 0)) 'Préau est ouvert dans une autre session'
    $avant = (Envoyer @{ kind = 'Status' }).accountName
    $code = Start-Process $Installation '--silencieux' -PassThru
    Mesurer 'mise à jour' { $code.WaitForExit() }
    Unregister-ScheduledTask 'Preau-essai' -Confirm:$false
    Verifier ($code.ExitCode -eq 0) 'la mise à jour se fait sans écran'
    Verifier ($null -eq (Get-Process Preau -ErrorAction SilentlyContinue)) 'Gestion s''est fermée, même dans l''autre session'
    Verifier ((Envoyer @{ kind = 'Status' }).accountName -eq $avant) 'le service repart avec le même compte'
    Verifier (-not (Test-Path "$cible.ancien") -and -not (Test-Path "$cible.nouveau")) 'rien ne traîne à côté du programme'

    # Une version cassée : le service ne démarre pas, l'ancienne doit revenir.
    if ($InstallationCassee) {
        $code = Start-Process $InstallationCassee '--silencieux' -PassThru
        Mesurer 'mise à jour cassée' { $code.WaitForExit() }
        Verifier ($code.ExitCode -eq 1) 'la version cassée est refusée'
        Verifier ((Envoyer @{ kind = 'Status' }).accountName -eq $avant) 'la version d''avant est revenue'
    }

    # Comme une personne : Gestion ouverte par le menu Démarrer, puis le retrait demandé dans ses réglages.
    Start-Process $raccourci
    Attendre 'Vérifier maintenant' 60
    Cliquer 'Réglages'
    Cliquer 'Retirer Préau de ce PC'
    Attendre 'Retirer Préau de ce PC ?'
    Cliquer 'Retirer Préau'
    Mesurer 'retrait' { Attendre 'Préau est retiré' 600 }
    Verifier (-not (Test-Path $raccourci) -and -not (Test-Path $bureau)) 'Préau n''est plus dans le menu Démarrer ni sur le Bureau'
    Verifier (-not (Test-Path $cible)) 'le programme est effacé'
    Verifier (-not (Test-Path $donnees)) 'les réglages sont effacés'
    Verifier (-not (Test-Path $retrait)) 'Préau n''est plus dans les applications installées'
    Verifier ($null -eq (Get-LocalUser 'Examen' -ErrorAction SilentlyContinue)) 'le compte est supprimé'
    Verifier ($null -eq (Get-Service Preau -ErrorAction SilentlyContinue)) 'le service est supprimé'
    Verifier (-not (Test-Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\SrpV2')) 'plus aucune règle de blocage'
    Cliquer 'Fermer'
}
finally {
    Get-Content "$donnees\Service\journal.txt" -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "journal  $_" }
}
