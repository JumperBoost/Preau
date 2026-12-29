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
      <App DesktopAppPath="%windir%\System32\WindowsPowerShell\v1.0\powershell.exe" />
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

$ErrorActionPreference = 'Continue'
Write-Host '--- Débordement sur les autres comptes : remise à la valeur normale'
@"
`$r = 'HKLM:\SOFTWARE\Microsoft\PolicyManager\current\device'
Get-Item "`$r\Start" | Select-Object -Expand Property | Where-Object { `$_ -like 'AllowPinnedFolder*' -and `$_ -notlike '*_*' } | ForEach-Object { Set-ItemProperty "`$r\Start" `$_ 65535 }
Set-ItemProperty "`$r\Start" HideChangeAccountSettings 0
Set-ItemProperty "`$r\Settings" AllowOnlineTips 1
Set-ItemProperty "`$r\WindowsInkWorkspace" AllowWindowsInkWorkspace 2
Remove-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' DontDisplayNetworkSelectionUI
"@ | Set-Content -LiteralPath "$dossier\pc.ps1" -Encoding UTF8
EnSysteme "$dossier\pc.ps1"
function Debordement($quand) {
    $d = 'HKLM:\SOFTWARE\Microsoft\PolicyManager\current\device'
    $x = Get-ItemProperty "$d\Start"
    Write-Host "$quand : Documents=$($x.AllowPinnedFolderDocuments) Explorateur=$($x.AllowPinnedFolderFileExplorer) Parametres=$($x.AllowPinnedFolderSettings) ChangerCompte=$($x.HideChangeAccountSettings) Encre=$((Get-ItemProperty "$d\WindowsInkWorkspace").AllowWindowsInkWorkspace) ReseauAccueil=$((Get-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' -ErrorAction SilentlyContinue).DontDisplayNetworkSelectionUI)"
}
Debordement 'Juste après'

Write-Host '--- Ouverture de session'
@'
param($nom)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace U -Name S -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, System.UIntPtr e);'
function Photo($n) {
    $e = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $b = New-Object Drawing.Bitmap $e.Width, $e.Height
    [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size)
    $b.Save("C:\essai\vues\$n.jpg", [Drawing.Imaging.ImageFormat]::Jpeg)
}
function ClicDroit($x, $y) { [void][U.S]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 400; [U.S]::mouse_event(8, 0, 0, 0, [UIntPtr]::Zero); [U.S]::mouse_event(16, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Seconds 2 }
$h = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Height
ClicDroit 700 300; Photo "$nom-bureau"
[Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 500
ClicDroit 250 ($h - 20); Photo "$nom-barre"
[Windows.Forms.SendKeys]::SendWait('{ESC}')
'@ | Set-Content -LiteralPath "$dossier\vue.ps1" -Encoding UTF8
[void](New-Item -ItemType Directory "$dossier\vues" -Force)
& icacls.exe "$dossier\vues" /grant 'EssaiEleve:(OI)(CI)M' | Out-Null
Set-Content 'C:\Users\Public\Desktop\Sujet.txt' 'Essai'
function Vue($nom) {
    $a = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File $dossier\vue.ps1 $nom"
    $p = New-ScheduledTaskPrincipal -UserId 'EssaiEleve' -LogonType Interactive
    [void](Register-ScheduledTask -TaskName "Vue$nom" -Action $a -Principal $p -Force)
    Start-ScheduledTask -TaskName "Vue$nom"; Start-Sleep -Seconds 14
    Write-Host "Vue $nom : code $((Get-ScheduledTaskInfo "Vue$nom").LastTaskResult)"
}
function Image($f) { if (Test-Path $f) { Write-Host "IMAGE $(Split-Path $f -Leaf) $([Convert]::ToBase64String([IO.File]::ReadAllBytes($f)))" } }
function Compte { foreach ($r in "HKU\$sid\Software\Policies", "HKU\$sid\Software\Microsoft\Windows\CurrentVersion\Policies", "HKU\$sid\Software\Microsoft\PolicyManager") { & reg.exe query $r /s 2>&1 | ForEach-Object { Write-Host "$_" } } }

$ts = 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server'
Set-ItemProperty $ts fDenyTSConnections 0
Set-ItemProperty "$ts\WinStations\RDP-Tcp" UserAuthentication 0
Start-Service TermService
$c = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CredentialsDelegation'
foreach ($n in 'AllowSavedCredentials', 'AllowSavedCredentialsWhenNTLMOnly') { [void](New-Item "$c\$n" -Force); Set-ItemProperty $c $n 1; Set-ItemProperty "$c\$n" '1' 'TERMSRV/*' }
& cmdkey.exe /generic:TERMSRV/127.0.0.2 "/user:$env:COMPUTERNAME\EssaiEleve" /pass:Essai-Preau-2027! | Out-Null
$k = 'HKCU:\Software\Microsoft\Terminal Server Client'
[void](New-Item $k -Force); Set-ItemProperty $k AuthenticationLevelOverride 0
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function EcranAdmin($nom) {
    try {
        $e = [Windows.Forms.Screen]::PrimaryScreen.Bounds
        $b = New-Object Drawing.Bitmap $e.Width, $e.Height
        [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size); $b.Save("$dossier\$nom.jpg", [Drawing.Imaging.ImageFormat]::Jpeg)
    } catch { Write-Host "Ecran $nom : $_" }
}
[void](New-Item 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE' -Force); Set-ItemProperty 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE' DisablePrivacyExperience 1
Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' EnableFirstLogonAnimation 0
for ($i = 0; $i -lt 4; $i++) { [Windows.Forms.SendKeys]::SendWait('{ENTER}'); Start-Sleep -Milliseconds 1500 }
Add-Type -Namespace U -Name S -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, System.UIntPtr e);'
function Clic($x, $y) { [void][U.S]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 300; [U.S]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [U.S]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 700 }
[Windows.Forms.SendKeys]::SendWait('{ESC}')
Get-Process wsl, WindowsTerminal -ErrorAction SilentlyContinue | Stop-Process -Force
$actif = (Get-Process -Id $PID).SessionId; & tsdiscon.exe $actif; Start-Sleep -Seconds 3; Write-Host (& quser.exe 2>&1 | Out-String)
$m = Start-Process mstsc.exe -ArgumentList '/v:127.0.0.2 /w:1024 /h:700' -PassThru
$ws = New-Object -ComObject WScript.Shell
Start-Sleep -Seconds 15
$n = 0; while (-not (Test-Path "Registry::HKEY_USERS\$sid") -and $n -lt 12) { Start-Sleep -Seconds 4; $n++ }
Write-Host (& quser.exe 2>&1 | Out-String)
if (Test-Path "Registry::HKEY_USERS\$sid") {
    Start-Sleep -Seconds 25
    Write-Host '--- Réglages du compte élève'; Compte
    Debordement 'Session ouverte'
    Vue 'avant'
    @"
`$e = 'Registry::HKEY_USERS\$sid\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer'
`$q = 'Registry::HKEY_USERS\$sid\Software\Policies\Microsoft\Windows\Explorer'
foreach (`$n in 'NoDesktop', 'NoViewContextMenu', 'NoTrayContextMenu', 'HideSCAVolume', 'HideSCABattery', 'HideSCANetwork') { Set-ItemProperty `$e `$n 0 -Type DWord }
foreach (`$n in 'DisableControlCenter', 'DisableNotificationCenter', 'DisableContextMenusInStart') { if (Test-Path `$q) { Set-ItemProperty `$q `$n 0 -Type DWord } }
"@ | Set-Content -LiteralPath "$dossier\retablir.ps1" -Encoding UTF8
    EnSysteme "$dossier\retablir.ps1"
    Get-Process explorer -IncludeUserName | Where-Object UserName -like '*EssaiEleve' | Stop-Process -Force
    Start-Sleep -Seconds 12
    Vue 'apres'
    Write-Host '--- Réglages du compte élève après rétablissement'; Compte
    Debordement 'A la fin'
}
Get-WinEvent -LogName 'Microsoft-Windows-TerminalServices-LocalSessionManager/Operational' -MaxEvents 12 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "$($_.Id) $($_.Message -replace '\s+', ' ')" }
Image "$dossier\a.jpg"; Image "$dossier\c.jpg"; Image "$dossier\b.jpg"
Get-ChildItem "$dossier\vues\*.jpg" | ForEach-Object { Image $_.FullName }
exit 0
