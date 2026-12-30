# Signe des fichiers avec la clé du secret PREAU_CLE_SIGNATURE. Écrit « fichier.sig » à côté.
param([Parameter(Mandatory)] [string[]] $Fichiers)
$ErrorActionPreference = 'Stop'
if (-not $env:PREAU_CLE_SIGNATURE) { throw 'Le secret PREAU_CLE_SIGNATURE manque.' }
$cle = [Security.Cryptography.ECDsa]::Create()
$cle.ImportFromPem($env:PREAU_CLE_SIGNATURE)
foreach ($fichier in $Fichiers) {
    $chemin = (Resolve-Path $fichier).Path
    $signature = $cle.SignData([IO.File]::ReadAllBytes($chemin), [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.DSASignatureFormat]::Rfc3279DerSequence)
    [IO.File]::WriteAllBytes("$chemin.sig", $signature)
    Write-Host "Signé : $fichier"
}
