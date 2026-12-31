# Lit et utilise les écrans de Préau comme le ferait un lecteur d'écran.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$script:Fenetre = $null

function Textes {
    if (-not $script:Fenetre) { return @() }
    # Un écran qui change pendant la lecture la fait échouer : le tour suivant le relira.
    try { $tout = $script:Fenetre.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) }
    catch { return @() }
    @($tout | ForEach-Object { try { $_.Current.Name } catch { } } | Where-Object { $_ })
}

function Attendre([string] $Texte, [int] $Secondes = 30) {
    $limite = (Get-Date).AddSeconds($Secondes)
    while ((Get-Date) -lt $limite) {
        # Gestion et le retrait peuvent être ouverts en même temps.
        foreach ($processus in @(Get-Process Preau -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0)) {
            try { $script:Fenetre = [Windows.Automation.AutomationElement]::FromHandle($processus.MainWindowHandle) }
            catch { continue } # La fenêtre vient de se fermer.
            if ((Textes) -contains $Texte) { Write-Host "OK  écran « $Texte »"; return }
        }
        Start-Sleep -Milliseconds 500
    }
    throw "ÉCHEC : « $Texte » n'apparaît pas. À l'écran : $((Textes) -join ' | ')"
}

function Cliquer([string] $Nom) {
    $bouton = [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Nom))
    $element = $script:Fenetre.FindFirst([Windows.Automation.TreeScope]::Descendants, $bouton)
    if (-not $element) { throw "ÉCHEC : pas de bouton « $Nom ». À l'écran : $((Textes) -join ' | ')" }
    $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Write-Host "    clic sur « $Nom »"
}

function Decocher([string] $Nom) {
    $case = [Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::CheckBox),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Nom))
    $element = $script:Fenetre.FindFirst([Windows.Automation.TreeScope]::Descendants, $case)
    if (-not $element) { throw "ÉCHEC : pas de case « $Nom ». À l'écran : $((Textes) -join ' | ')" }
    $etat = $element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if ($etat.Current.ToggleState -eq 'On') { $etat.Toggle() }
    Write-Host "    « $Nom » décoché"
}
