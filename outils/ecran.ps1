# Lit et utilise les écrans de Préau comme le ferait un lecteur d'écran.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$script:Fenetre = $null

function Textes {
    if (-not $script:Fenetre) { return @() }
    $tout = $script:Fenetre.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    @($tout | ForEach-Object { try { $_.Current.Name } catch { } } | Where-Object { $_ })
}

function Attendre([string] $Texte, [int] $Secondes = 30) {
    $limite = (Get-Date).AddSeconds($Secondes)
    while ((Get-Date) -lt $limite) {
        $processus = Get-Process Preau -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1
        if ($processus) {
            $script:Fenetre = [Windows.Automation.AutomationElement]::FromHandle($processus.MainWindowHandle)
            if ((Textes) -contains $Texte) { Write-Host "OK  écran « $Texte »"; return }
        }
        Start-Sleep -Milliseconds 500
    }
    throw "ÉCHEC : « $Texte » n'apparaît pas. À l'écran : $((Textes) -join ' | ')"
}

function Cliquer([string] $Nom, [string] $ApresLigne) {
    $boutons = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button)
    $elements = $script:Fenetre.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    $vu = -not $ApresLigne
    foreach ($element in $elements) {
        if ($element.Current.Name -eq $ApresLigne) { $vu = $true }
        if ($vu -and $element.Current.Name -eq $Nom -and $element.Current.ControlType -eq [Windows.Automation.ControlType]::Button) {
            $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
            Write-Host "    clic sur « $Nom » $ApresLigne"
            return
        }
    }
    throw "ÉCHEC : pas de bouton « $Nom ». À l'écran : $((Textes) -join ' | ')"
}
