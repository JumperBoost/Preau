# Change la source des mises à jour, pour en essayer une sans rien publier : une adresse sur ce PC, et une clé qui ne sert qu'une fois.
# À utiliser seulement sur une copie jetable du dépôt.
param([string] $Adresse = 'http://localhost:8123/')
$ErrorActionPreference = 'Stop'
$dossier = Join-Path (Split-Path $PSScriptRoot) 'src/Preau.Core/Updates'

function Remplacer([string] $Fichier, [string] $Motif, [string] $Texte) {
    $chemin = Join-Path $dossier $Fichier
    $avant = Get-Content $chemin -Raw
    $apres = $avant -replace $Motif, $Texte
    if ($apres -eq $avant) { throw "Rien à remplacer dans $Fichier." }
    Set-Content $chemin $apres -NoNewline -Encoding utf8NoBOM
}

$cle = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$publique = ($cle.ExportSubjectPublicKeyInfoPem() -split '\r?\n' | ForEach-Object { "        $_" }) -join "`n"
Remplacer 'Updater.cs' 'https://github\.com/JumperBoost/Preau/releases/' $Adresse
Remplacer 'TrustedKeys.cs' '(?s) {8}-----BEGIN PUBLIC KEY-----.*?-----END PUBLIC KEY-----' $publique
$cle.ExportPkcs8PrivateKeyPem()
