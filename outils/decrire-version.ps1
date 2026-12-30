# Écrit mise-a-jour.json, que Préau lit pour savoir s'il existe une version plus récente.
param([Parameter(Mandatory)] [string] $Installeur, [Parameter(Mandatory)] [string] $Version)
$ErrorActionPreference = 'Stop'
$fichier = Get-Item $Installeur
[ordered]@{
    version  = $Version
    fileName = $fichier.Name
    size     = $fichier.Length
    sha256   = (Get-FileHash $fichier -Algorithm SHA256).Hash
} | ConvertTo-Json | Set-Content (Join-Path $fichier.Directory 'mise-a-jour.json') -Encoding utf8NoBOM
