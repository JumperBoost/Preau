# Essai : un filtre AppLocker réglé pour un seul compte, sans gêner les autres.
$ErrorActionPreference = 'Stop'
$v = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
Write-Host "Windows : $($v.ProductName) $($v.EditionID) $($v.CurrentBuildNumber).$($v.UBR)"

$texte = [guid]::NewGuid().ToString() + 'Aa1!'
$mdp = ConvertTo-SecureString $texte -AsPlainText -Force
$compte = New-LocalUser -Name 'EssaiEleve' -Password $mdp
Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $compte
$ident = New-Object PSCredential("$env:COMPUTERNAME\EssaiEleve", $mdp)
$sid = $compte.SID.Value

function Regle($action, $qui, $nom, $chemin, $sauf) {
    $exceptions = if ($sauf) { '<Exceptions>' + (($sauf | ForEach-Object { "<FilePathCondition Path=""$_"" />" }) -join '') + '</Exceptions>' }
    "<FilePathRule Id=""$([guid]::NewGuid())"" Name=""$nom"" Description="""" UserOrGroupSid=""$qui"" Action=""$action""><Conditions><FilePathCondition Path=""$chemin"" /></Conditions>$exceptions</FilePathRule>"
}
$regles = @(
    (Regle 'Allow' 'S-1-1-0' 'Tous' '*'),
    (Regle 'Deny' $sid 'Eleve : hors liste' '*' @('%WINDIR%\*', '%PROGRAMFILES%\Git\*')),
    (Regle 'Deny' $sid 'Eleve : PowerShell' '%SYSTEM32%\WindowsPowerShell\*'),
    (Regle 'Deny' $sid 'Eleve : invite' '%SYSTEM32%\cmd.exe')
)
$xml = "<AppLockerPolicy Version=""1""><RuleCollection Type=""Exe"" EnforcementMode=""Enabled"">$($regles -join '')</RuleCollection></AppLockerPolicy>"
$fichier = Join-Path $env:RUNNER_TEMP 'filtre.xml'
Set-Content -LiteralPath $fichier -Value $xml -Encoding UTF8
Write-Host "Avant : $((Get-AppLockerPolicy -Effective -Xml).Length) caractères"
$debut = Get-Date
& sc.exe config AppIDSvc start= auto | Out-Null
& sc.exe start AppIDSvc | Out-Null
Set-AppLockerPolicy -XmlPolicy $fichier
& gpupdate.exe /target:computer /force | Out-Null
Get-ScheduledTask -TaskPath '\Microsoft\Windows\AppID\' | ForEach-Object { Write-Host "Tâche $($_.TaskName) : $($_.State)" }
& "$env:WINDIR\System32\appidpolicyconverter.exe" 2>&1 | Out-String | Write-Host
Write-Host "Convertisseur : code $LASTEXITCODE"
Write-Host "gpupdate : $([int]((Get-Date) - $debut).TotalSeconds) s"
while (((Get-Date) - $debut).TotalSeconds -lt 30) {
    $e = Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-AppLocker/EXE and DLL'; Id = 8001; StartTime = $debut } -ErrorAction SilentlyContinue
    if ($e) { Write-Host "Filtre appliqué après $([int]((Get-Date) - $debut).TotalSeconds) s"; break }
    Start-Sleep -Milliseconds 500
}
Start-Sleep -Seconds 3
Write-Host "Effectif : $(Get-AppLockerPolicy -Effective -Xml)"
Get-ChildItem "$env:WINDIR\System32\AppLocker" -Recurse -File | ForEach-Object { Write-Host "$($_.Name) $($_.Length) $($_.LastWriteTime)" }
& sc.exe query appid | Out-String | Write-Host
Get-Service AppIDSvc, AppLockerFltr -ErrorAction SilentlyContinue | Format-Table Name, Status, StartType | Out-String | Write-Host

Copy-Item "$env:WINDIR\System32\whoami.exe" 'C:\Users\Public\outil.exe'
function Essai($chemin, $arguments, $attendu) {
    $resultat = try {
        $p = Start-Process -FilePath $chemin -ArgumentList $arguments -Credential $ident -WorkingDirectory "$env:WINDIR" -PassThru -Wait
        "ouvert (code $($p.ExitCode))"
    } catch { "bloqué : $($_.Exception.Message)" }
    $bon = $resultat.StartsWith($attendu)
    Write-Host ("{0}  {1}  attendu : {2}, obtenu : {3}" -f $(if ($bon) { 'OK    ' } else { 'ECHEC ' }), $chemin, $attendu, $resultat)
    $bon
}
$git = 'C:\Program Files\Git\cmd\git.exe'
$ok = @(
    (Essai "$env:WINDIR\System32\whoami.exe" '/user' 'ouvert'),
    (Essai "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" '-Command exit 0' 'bloqué'),
    (Essai "$env:WINDIR\System32\cmd.exe" '/c exit 0' 'bloqué'),
    (Essai 'C:\Users\Public\outil.exe' '/user' 'bloqué')
)
if (Test-Path $git) { $ok += Essai $git '--version' 'ouvert' }
& C:\Users\Public\outil.exe | Out-Null
Write-Host "Compte administrateur, même outil : code $LASTEXITCODE (attendu 0)"
Get-WinEvent -LogName 'Microsoft-Windows-AppLocker/EXE and DLL' -MaxEvents 30 -ErrorAction SilentlyContinue | Where-Object { $_.TimeCreated -ge $debut } | ForEach-Object { Write-Host "$($_.Id) $($_.Message)" }
if ($ok -contains $false -or $LASTEXITCODE -ne 0) { exit 1 }
