$ErrorActionPreference = 'Continue'
$texte = [guid]::NewGuid().ToString() + 'Aa1!'
$mdp = ConvertTo-SecureString $texte -AsPlainText -Force
$compte = New-LocalUser -Name 'EssaiEleve' -Password $mdp
Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $compte
$ident = New-Object PSCredential("$env:COMPUTERNAME\EssaiEleve", $mdp)
$sid = $compte.SID.Value
$racine = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\SrpV2\Exe'
function Regle($action, $qui, $chemin) {
    $id = [guid]::NewGuid().ToString()
    New-Item "$racine\$id" -Force | Out-Null
    Set-ItemProperty "$racine\$id" Value "<FilePathRule Id=""$id"" Name=""Essai"" Description="""" UserOrGroupSid=""$qui"" Action=""$action""><Conditions><FilePathCondition Path=""$chemin""/></Conditions></FilePathRule>"
}
function Etat($quoi) {
    Write-Host "--- $quoi"
    Get-ChildItem "$env:WINDIR\System32\AppLocker" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    fichier $($_.Name) $($_.Length) $($_.LastWriteTime.ToString('HH:mm:ss.fff'))" }
    $i = Get-ScheduledTaskInfo -TaskPath '\Microsoft\Windows\AppID\' -TaskName 'PolicyConverter'
    Write-Host "    tâche $($i.LastRunTime.ToString('HH:mm:ss')) résultat $($i.LastTaskResult), maintenant $((Get-Date).ToString('HH:mm:ss.fff'))"
    Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-AppLocker/EXE and DLL'; Id = 8001, 8000; StartTime = $script:debut } -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    événement $($_.Id) $($_.TimeCreated.ToString('HH:mm:ss.fff')) $($_.Message.Split("`n")[0])" }
}
function Bloque($exe) {
    try { $p = Start-Process -FilePath "$env:WINDIR\System32\$exe" -ArgumentList '/?' -Credential $ident -WorkingDirectory $env:WINDIR -PassThru -WindowStyle Hidden; $p.WaitForExit(3000) | Out-Null; $false } catch { $true }
}
function Attendre($exe, $s = 12) {
    $t = Get-Date
    while (((Get-Date) - $t).TotalSeconds -lt $s) { if (Bloque $exe) { Write-Host "    $exe bloqué après $([int]((Get-Date) - $t).TotalMilliseconds) ms"; return $true }; Start-Sleep -Milliseconds 300 }
    Write-Host "    $exe toujours ouvert après $s s"; $false
}
function Convertir { & schtasks.exe /run /tn '\Microsoft\Windows\AppID\PolicyConverter' }
$debut = Get-Date
Get-ScheduledTask -TaskPath '\Microsoft\Windows\AppID\' | ForEach-Object { Write-Host "$($_.TaskName) $($_.State) $($_.Settings.MultipleInstances) $($_.Actions.Execute) $($_.Actions.Arguments) $($_.Actions.ClassId) déclencheurs $($_.Triggers.Count) $($_.Principal.UserId)" }
New-Item $racine -Force | Out-Null
Set-ItemProperty $racine EnforcementMode 1 -Type DWord
Regle Allow 'S-1-1-0' '*'
Regle Deny $sid '%SYSTEM32%\cmd.exe'
& sc.exe config AppIDSvc start= auto | Out-Null; & sc.exe start AppIDSvc | Out-Null
Convertir; Attendre 'cmd.exe' 30 | Out-Null; Etat 'premier filtre'
Start-Sleep 2
Regle Deny $sid '%SYSTEM32%\whoami.exe'
Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Srp\Gp' | Format-List | Out-String | Write-Host
$r = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\SrpV2'
Set-ItemProperty $r Essai 1 -Type DWord; Remove-ItemProperty $r Essai
Convertir; $ok = Attendre 'whoami.exe'; Etat 'racine touchée'
Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Srp\Gp' | Format-List | Out-String | Write-Host
if (-not $ok) { Remove-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Srp\Gp' LastWriteTime; Convertir; $ok = Attendre 'whoami.exe'; Etat 'date oubliée' }
Regle Deny $sid '%SYSTEM32%\hostname.exe'
Set-ItemProperty $r Essai 1 -Type DWord; Remove-ItemProperty $r Essai
Convertir; $ok = Attendre 'hostname.exe'; Etat 'troisième filtre'
Remove-Item "$racine\*" -Recurse -Force; Remove-ItemProperty $racine EnforcementMode; Remove-Item $r -Recurse -Force
Convertir; $t = Get-Date; while ((Bloque 'cmd.exe') -and ((Get-Date) - $t).TotalSeconds -lt 12) { Start-Sleep -Milliseconds 300 }
Write-Host "    après retrait : cmd bloqué = $(Bloque 'cmd.exe'), $([int]((Get-Date) - $t).TotalMilliseconds) ms"; Etat 'retrait'
