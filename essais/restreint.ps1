# Essai : ce que le mode restreint change sur le PC, et ce qui peut être rétabli.
$ErrorActionPreference = 'Stop'
$dossier = 'C:\essai'; [void](New-Item -ItemType Directory -Path $dossier -Force)
$mdp = ConvertTo-SecureString 'Essai-Preau-2027!' -AsPlainText -Force
$compte = New-LocalUser -Name 'EssaiEleve' -Password $mdp
Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $compte
Add-LocalGroupMember -SID 'S-1-5-32-555' -Member $compte
$sid = $compte.SID.Value

function Photo($nom) {
    foreach ($r in 'HKLM\SOFTWARE\Policies', 'HKLM\SOFTWARE\Microsoft\PolicyManager\current', 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies') {
        & reg.exe query $r /s 2>$null
    }
}
$avant = Photo
@"
<?xml version="1.0" encoding="utf-8"?>
<AssignedAccessConfiguration xmlns="http://schemas.microsoft.com/AssignedAccess/2017/config" xmlns:rs5="http://schemas.microsoft.com/AssignedAccess/201810/config" xmlns:v3="http://schemas.microsoft.com/AssignedAccess/2020/config" xmlns:v5="http://schemas.microsoft.com/AssignedAccess/2022/config">
  <Profiles><Profile Id="{9A2A490F-10F6-4764-974A-43B19E722C23}">
    <AllAppsList><AllowedApps>
      <App DesktopAppPath="%windir%\explorer.exe" />
      <App DesktopAppPath="%windir%\System32\charmap.exe" />
      <App DesktopAppPath="%windir%\System32\reg.exe" />
    </AllowedApps></AllAppsList>
    <rs5:FileExplorerNamespaceRestrictions><v3:NoRestriction /></rs5:FileExplorerNamespaceRestrictions>
    <v5:StartPins><![CDATA[{"pinnedList":[{"desktopAppLink":"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\File Explorer.lnk"}]}]]></v5:StartPins>
    <Taskbar ShowTaskbar="true" />
  </Profile></Profiles>
  <Configs><Config><Account>EssaiEleve</Account><DefaultProfile Id="{9A2A490F-10F6-4764-974A-43B19E722C23}" /></Config></Configs>
</AssignedAccessConfiguration>
"@ | Set-Content -LiteralPath "$dossier\config.xml" -Encoding UTF8
@'
try {
    $o = Get-CimInstance -Namespace 'root\cimv2\mdm\dmmap' -ClassName 'MDM_AssignedAccess' -ErrorAction Stop
    $o.Configuration = [Net.WebUtility]::HtmlEncode((Get-Content C:\essai\config.xml -Raw))
    Set-CimInstance -CimInstance $o -ErrorAction Stop
    'Appliqué' | Set-Content C:\essai\resultat.txt
} catch { "Echec : $_" | Set-Content C:\essai\resultat.txt }
'@ | Set-Content -LiteralPath "$dossier\appliquer.ps1" -Encoding UTF8
function EnSysteme($script) {
    $a = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -File $script"
    $p = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
    [void](Register-ScheduledTask -TaskName 'EssaiPreau' -Action $a -Principal $p -Force)
    Start-ScheduledTask -TaskName 'EssaiPreau'
    $n = 0; while ((Get-ScheduledTask -TaskName 'EssaiPreau').State -ne 'Ready' -or $n -lt 4) { Start-Sleep -Milliseconds 500; $n++; if ($n -gt 80) { break } }
}
EnSysteme "$dossier\appliquer.ps1"
Get-Content "$dossier\resultat.txt" | Write-Host
Start-Sleep -Seconds 3
Write-Host '--- Réglages du PC entier modifiés dès maintenant'
Compare-Object $avant (Photo) | Where-Object InputObject | ForEach-Object { Write-Host "$($_.SideIndicator) $($_.InputObject)" }

Write-Host '--- Ouverture de session'
$apresConfig = Photo
Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server' fDenyTSConnections 0
Enable-NetFirewallRule -Group '@FirewallAPI.dll,-28752' -ErrorAction SilentlyContinue
Start-Service TermService
& cmdkey.exe /generic:TERMSRV/127.0.0.2 /user:EssaiEleve /pass:Essai-Preau-2027! | Out-Null
New-Item 'HKCU:\Software\Microsoft\Terminal Server Client' -Force | Set-ItemProperty -Name AuthenticationLevelOverride -Value 0
Start-Process mstsc.exe -ArgumentList '/v:127.0.0.2 /w:1280 /h:720'
$fin = (Get-Date).AddSeconds(75)
do { Start-Sleep -Seconds 3; $s = (& quser.exe 2>&1 | Out-String) } while ($s -notmatch 'essaieleve' -and (Get-Date) -lt $fin)
Write-Host $s
Start-Sleep -Seconds 30
Write-Host '--- Réglages du PC entier modifiés après ouverture'
Compare-Object $apresConfig (Photo) | Where-Object InputObject | ForEach-Object { Write-Host "$($_.SideIndicator) $($_.InputObject)" }
Write-Host '--- Réglages du compte élève'
foreach ($r in "HKU\$sid\Software\Policies", "HKU\$sid\Software\Microsoft\Windows\CurrentVersion\Policies") { & reg.exe query $r /s 2>&1 | ForEach-Object { Write-Host $_ } }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$e = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$b = New-Object Drawing.Bitmap $e.Width, $e.Height
[Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$dossier\ecran1.png")
Get-Process -IncludeUserName | Where-Object UserName -like '*EssaiEleve' | ForEach-Object { Write-Host "Processus $($_.Name)" }
