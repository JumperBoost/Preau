# Crée la clé qui signe les mises à jour. À lancer une seule fois, sur ton PC, avec PowerShell 7.
# La clé privée va dans le presse-papiers, jamais dans un fichier : la coller dans le secret GitHub
# PREAU_CLE_SIGNATURE et dans un gestionnaire de mots de passe, car GitHub ne la remontre jamais. Sans elle,
# plus aucun PC ne se met à jour. La clé publique s'affiche : elle va dans TrustedKeys.cs.
#Requires -Version 7
$ErrorActionPreference = 'Stop'
$cle = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
Set-Clipboard $cle.ExportPkcs8PrivateKeyPem()
Write-Host 'Clé privée copiée. La coller dans GitHub : Settings, Secrets and variables, Actions, New repository secret.'
Write-Host 'Nom du secret : PREAU_CLE_SIGNATURE'
Write-Host "En garder une copie dans un gestionnaire de mots de passe, puis vider le presse-papiers (Windows + V, Effacer tout).`n"
Write-Host 'Clé publique, à envoyer telle quelle (elle n''est pas secrète) :'
Write-Host $cle.ExportSubjectPublicKeyInfoPem()
