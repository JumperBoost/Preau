# Parle au service de Préau comme le font ses écrans.
function Envoyer([hashtable] $Demande, [int] $Secondes = 180) {
    $canal = [IO.Pipes.NamedPipeClientStream]::new('.', 'Preau', 'InOut', 'Asynchronous', 'Identification')
    try {
        $canal.Connect(10000)
        $corps = [Text.Encoding]::UTF8.GetBytes(($Demande | ConvertTo-Json -Compress))
        $message = [BitConverter]::GetBytes([int]$corps.Length) + $corps
        $canal.Write($message, 0, $message.Length)
        $canal.Flush()
        $lire = {
            param([int] $Taille)
            $octets = [byte[]]::new($Taille)
            $lus = 0
            while ($lus -lt $Taille) {
                $tache = $canal.ReadAsync($octets, $lus, $Taille - $lus)
                if (-not $tache.Wait([TimeSpan]::FromSeconds($Secondes))) { throw 'Le service ne répond pas.' }
                if ($tache.Result -eq 0) { throw 'Le service a fermé le canal.' }
                $lus += $tache.Result
            }
            , $octets
        }
        $taille = [BitConverter]::ToInt32((& $lire 4), 0)
        [Text.Encoding]::UTF8.GetString((& $lire $taille)) | ConvertFrom-Json
    }
    finally { $canal.Dispose() }
}

function Verifier([bool] $Condition, [string] $Quoi) {
    if (-not $Condition) { throw "ÉCHEC : $Quoi" }
    Write-Host "OK  $Quoi"
}
