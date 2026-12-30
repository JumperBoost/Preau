# Fabrique le fichier d'installation. Demande Windows, le SDK .NET et les outils C++ de Visual Studio.
param([ValidateSet('x64', 'arm64')] [string] $Processeur = 'x64', [string] $Sortie = 'sortie', [string] $Version)
$ErrorActionPreference = 'Stop'
$racine = Split-Path $PSScriptRoot
$cible = @('--configuration', 'Release', '--runtime', "win-$Processeur")
if ($Version) { $cible += "-p:Version=$Version" }
$programme = Join-Path $Sortie "programme-$Processeur"
$contenu = Join-Path $Sortie "contenu-$Processeur.zip"

function Publier([string] $Projet, [string] $Dossier, [string[]] $Options = @()) {
    dotnet publish "$racine/src/$Projet" @cible --output $Dossier @Options
    if ($LASTEXITCODE -ne 0) { throw "La publication de $Projet a échoué." }
}

Remove-Item $programme, $contenu -Recurse -Force -ErrorAction SilentlyContinue
Publier 'Preau.App' $programme
Publier 'Preau.Service' $programme
Remove-Item "$programme/*.pdb"
Compress-Archive "$programme/*" $contenu -CompressionLevel Optimal
$contenu = (Resolve-Path $contenu).Path
Publier 'Preau.Setup' "$Sortie/installation-$Processeur" @("-p:Contenu=$contenu")
Move-Item "$Sortie/installation-$Processeur/Preau-Installation.exe" "$Sortie/Preau-Installation-$Processeur.exe" -Force
Get-ChildItem $programme, $Sortie -File | ForEach-Object { '{0,8:0.0} Mo  {1}' -f ($_.Length / 1MB), $_.Name }
