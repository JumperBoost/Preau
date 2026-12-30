# Crée la clé qui signe les mises à jour. À lancer une seule fois, sur ton PC. Marche avec le PowerShell de Windows.
# La clé privée va dans le presse-papiers, jamais dans un fichier : la coller dans le secret GitHub
# PREAU_CLE_SIGNATURE et dans un gestionnaire de mots de passe, car GitHub ne la remontre jamais. Sans elle,
# plus aucun PC ne se met à jour. La clé publique s'affiche : elle va dans TrustedKeys.cs.
& {
    $ErrorActionPreference = 'Stop'
    function Pem([string] $Nom, [byte[]] $Octets) {
        $texte = [Convert]::ToBase64String($Octets) -replace '(.{64})(?=.)', "`$1`n"
        "-----BEGIN $Nom-----`n$texte`n-----END $Nom-----"
    }

    # Sans nom, la clé n'est pas gardée par Windows : elle disparaît avec cette fenêtre.
    $reglages = New-Object Security.Cryptography.CngKeyCreationParameters
    $reglages.ExportPolicy = [Security.Cryptography.CngExportPolicies]'AllowExport, AllowPlaintextExport'
    $cle = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256, [NullString]::Value, $reglages)
    try {
        $privee = Pem 'PRIVATE KEY' $cle.Export([Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)

        # Les 26 premiers octets disent « clé publique P-256 ». Windows en met 8 des siens devant le point.
        $point = $cle.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
        $debut = [Convert]::FromBase64String('MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgA=') + [byte] 4
        $publique = Pem 'PUBLIC KEY' ([byte[]] ($debut + $point[8..71]))
    }
    finally { $cle.Dispose() }

    Set-Clipboard $privee
    Write-Host 'Clé privée copiée. La coller dans GitHub : Settings, Secrets and variables, Actions, New repository secret.'
    Write-Host 'Nom du secret : PREAU_CLE_SIGNATURE'
    Write-Host "En garder une copie dans un gestionnaire de mots de passe, puis vider le presse-papiers (Windows + V, Effacer tout).`n"
    Write-Host 'Clé publique, à envoyer telle quelle (elle n''est pas secrète) :'
    $publique
}
