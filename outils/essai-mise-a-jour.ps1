# Installe une version de Préau, puis en publie une plus récente sur ce PC : elle doit s'installer sans que personne ne fasse rien.
# Les deux versions viennent d'une source préparée par preparer-essai.ps1. À utiliser seulement sur une machine jetable.
param([Parameter(Mandatory)] [string] $Installation, [Parameter(Mandatory)] [string] $Publication, [Parameter(Mandatory)] [string] $Version)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/canal.ps1"
. "$PSScriptRoot/ecran.ps1"
$programme = Join-Path $env:ProgramFiles 'Preau\Preau.exe'
$journal = Join-Path $env:ProgramData 'Preau\Service\journal.txt'
$recu = Join-Path $env:TEMP 'preau-demandes.txt'

function Lire-Version { [Version]((Get-Item $programme).VersionInfo.FileVersion) }

function Attendre-Que([string] $Quoi, [int] $Secondes, [scriptblock] $Condition) {
    $debut = Get-Date
    while (((Get-Date) - $debut).TotalSeconds -lt $Secondes) {
        try { if (& $Condition) { Write-Host ("OK  {0}, en {1:0} s" -f $Quoi, ((Get-Date) - $debut).TotalSeconds); return } } catch { }
        Start-Sleep 2
    }
    throw "ÉCHEC : $Quoi"
}

try {
    Start-Process $Installation
    Attendre 'Ce PC convient' 90
    Cliquer 'Continuer'
    Attendre 'Le compte Examen'
    Cliquer 'Continuer'
    Attendre 'Remplir la trousse'
    'LibreOffice', 'Grammalecte', 'LireCouleur' | ForEach-Object { Decocher $_ }
    Cliquer 'Continuer'
    Attendre 'Prêt à installer'
    Cliquer 'Installer'
    Attendre 'Terminer' 300
    Verifier ((Lire-Version) -lt [Version] "$Version.0") "la première version est en place ($(Lire-Version))"

    # Personne ne répond encore : Préau le dit, et réessaie bientôt au lieu d'attendre le lendemain.
    Attendre-Que 'la première recherche échoue proprement' 90 { (Envoyer @{ kind = 'Status' }).update.problem -like 'GitHub*' }

    $serveur = Start-Job -ArgumentList (Resolve-Path $Publication).Path, $recu {
        param($Dossier, $Recu)
        $ecoute = [Net.HttpListener]::new()
        $ecoute.Prefixes.Add('http://localhost:8123/')
        $ecoute.Start()
        while ($true) {
            $demande = $ecoute.GetContext()
            $chemin = $demande.Request.Url.AbsolutePath
            Add-Content $Recu "$chemin  $($demande.Request.UserAgent)"
            $fichier = Join-Path $Dossier ($chemin -replace '^/latest/download/', '')
            if ($chemin -like '/latest/download/*' -and (Test-Path $fichier -PathType Leaf)) {
                $octets = [IO.File]::ReadAllBytes($fichier)
                $demande.Response.ContentLength64 = $octets.Length
                $demande.Response.OutputStream.Write($octets, 0, $octets.Length)
            }
            else { $demande.Response.StatusCode = 404 }
            $demande.Response.Close()
        }
    }

    # Les écrans sont ouverts : la nouvelle version se télécharge, mais attend.
    Attendre-Que 'la nouvelle version est téléchargée et vérifiée' 420 { (Envoyer @{ kind = 'Status' }).update.ready -eq $Version }
    Cliquer 'Terminer'
    Attendre-Que 'Préau se ferme' 20 { -not (Get-Process Preau -ErrorAction SilentlyContinue) }
    Attendre-Que "la version $Version s'installe seule" 300 { (Lire-Version) -eq [Version] "$Version.0" }
    Attendre-Que 'le service répond, avec le même compte' 60 { (Envoyer @{ kind = 'Status' }).accountName -eq 'Examen' }
    Verifier (-not (Test-Path "$env:ProgramFiles\Preau.ancien")) 'rien ne traîne à côté du programme'
    Start-Process $programme '--gestion'
    Attendre 'Vérifier maintenant' 60
    Verifier ([bool]((Textes) -match "Préau $([regex]::Escape($Version))")) 'Gestion montre la nouvelle version'
}
finally {
    Get-Content $recu -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "demande  $_" }
    Get-Content $journal -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "journal  $_" }
    if ($serveur) { Stop-Job $serveur; Receive-Job $serveur -ErrorAction Continue }
}
