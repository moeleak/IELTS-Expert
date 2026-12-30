# Installs, changes and removes the app without showing windows, and checks the result after each step.
param([Parameter(Mandatory)] [string] $Setup, [Parameter(Mandatory)] [string] $Pack)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$work = Join-Path ([IO.Path]::GetTempPath()) "setup-test"
$folder = Join-Path $env:LOCALAPPDATA 'Programs\IELTS Expert'
$exe = Join-Path $folder 'IELTSExpert.exe'
$name = Split-Path $Pack -Leaf
$installed = Join-Path $folder $name
$records = Join-Path $env:LOCALAPPDATA 'IELTSExpert'
New-Item -ItemType Directory -Force $work | Out-Null

function Invoke-Setup([string] $Step, [string] $Path = $Setup, [int] $Expected = 0, [string[]] $Options = @()) {
    $log = Join-Path $work "$Step.log"
    $process = Start-Process $Path -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log") + $Options) -PassThru -Wait
    if (($process.ExitCode -eq 0) -ne ($Expected -eq 0)) { Get-Content $log | Select-Object -Last 60; throw "${Step}: Setup ended with code $($process.ExitCode)" }
    Write-Host "${Step}: Setup ended with code $($process.ExitCode)"
}

function Assert([bool] $Condition, [string] $Message) { if (-not $Condition) { throw $Message }; Write-Host "  ok: $Message" }

# Starts the installed app and waits until a control is on the screen.
function Assert-Shows([string] $Id, [string] $Message) {
    $app = Start-Process $exe -PassThru
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $found = $null
    for ($i = 0; $i -lt 60 -and -not $found -and -not $app.HasExited; $i++) {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
        if ($app.MainWindowHandle -ne 0) { $found = [Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle).FindFirst([Windows.Automation.TreeScope]::Descendants, $condition) }
    }
    if (-not $app.HasExited) { Stop-Process $app; $app.WaitForExit() }
    Assert ($null -ne $found) $Message
}

# The parts of the offline edition, next to a copy of Setup.
function New-Offline([string] $Folder, [int] $Parts) {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    Copy-Item $Setup $Folder
    $bytes = [IO.File]::ReadAllBytes($Pack)
    $half = [int] ($bytes.Length / 2)
    [IO.File]::WriteAllBytes((Join-Path $Folder "$name.001"), $bytes[0..($half - 1)])
    if ($Parts -gt 1) { [IO.File]::WriteAllBytes((Join-Path $Folder "$name.002"), $bytes[$half..($bytes.Length - 1)]) }
    Join-Path $Folder (Split-Path $Setup -Leaf)
}

$offline = New-Offline (Join-Path $work 'offline') 2
$incomplete = New-Offline (Join-Path $work 'incomplete') 1

Invoke-Setup 'incomplete' $incomplete -Expected 1
Assert (-not (Test-Path $folder)) 'an incomplete offline edition installs nothing'

Invoke-Setup 'standard'
Assert (Test-Path $exe) 'the app is installed'
Assert (-not (Test-Path $installed)) 'the standard edition has no pack'
Assert ((Get-ItemProperty 'HKCU:\Software\Classes\IELTSExpert.Pack\shell\open\command').'(default)' -eq "`"$exe`" `"%1`"") 'packs open with the app'
Assert-Shows 'pack-file' 'the standard edition asks for a pack'

Invoke-Setup 'offline' $offline
Assert ((Get-FileHash $installed).Hash -eq (Get-FileHash $Pack).Hash) 'the parts are joined to the same pack'
Assert-Shows 'sidebar-listening' 'the offline edition opens its pack'

Invoke-Setup 'incomplete-upgrade' $incomplete -Expected 1
Assert ((Get-FileHash $installed).Hash -eq (Get-FileHash $Pack).Hash) 'an incomplete upgrade changes nothing'

Copy-Item $installed (Join-Path $folder 'IELTS-Expert-old.ieltspack')
Invoke-Setup 'offline-upgrade' $offline
Assert ((Get-ChildItem $folder -Filter *.ieltspack).Name -eq $name) 'a new pack replaces the old one'

$running = Start-Process $exe -PassThru
$null = $running.WaitForInputIdle(30000)
Start-Sleep 3
Invoke-Setup 'standard-upgrade'
Assert (Test-Path $installed) 'updating the app alone keeps the pack'
Assert $running.HasExited 'Setup closes the running app'
Assert ($running.ExitCode -eq 0) 'the app has saved everything before'

# An app-initiated upgrade ignores adjacent pack parts and remembered removal tasks.
$arguments = @('/NOCLOSEAPPLICATIONS', '/NORESTARTAPPLICATIONS', "/IELTSUPDATE=$($running.Id)", '/TASKS=removepack')
Invoke-Setup 'on-quit' $incomplete -Options $arguments
Assert ((Get-FileHash $installed).Hash -eq (Get-FileHash $Pack).Hash) 'the original offline pack survives an in-app update'
Assert (-not (Get-Process -Name IELTSExpert -ErrorAction SilentlyContinue)) 'updating on quit does not restart the app'

# The relaunched app outlives Setup, so wait for the installer process only.
$start = Start-Process $Setup -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/IELTSRESTART=1') + $arguments) -PassThru
Assert ($start.WaitForExit(120000) -and $start.ExitCode -eq 0) 'restart update completed'
for ($i = 0; $i -lt 60; $i++) {
    $restarted = Get-Process -Name IELTSExpert -ErrorAction SilentlyContinue
    if ($restarted) { break }
    Start-Sleep -Milliseconds 250
}
Assert ($null -ne $restarted) 'restart update launches the app'
Stop-Process -Id $restarted.Id
$restarted.WaitForExit()

Invoke-Setup 'switch-to-online' -Options '/TASKS=removepack'
Assert (-not (Test-Path $installed)) 'the pack can be removed'
Assert-Shows 'pack-file' 'without the pack it is the standard edition'

New-Item -ItemType Directory -Force (Join-Path $records 'Packs') | Out-Null
Set-Content (Join-Path $records 'Packs\online.ieltspack') 'pack'
Set-Content (Join-Path $records 'Records.sqlite') 'records'
Invoke-Setup 'uninstall' (Join-Path $folder 'unins000.exe')
# The uninstaller runs from a copy of itself, which deletes the folder a moment later.
for ($i = 0; $i -lt 50 -and (Test-Path $folder); $i++) { Start-Sleep -Milliseconds 200 }
Assert (-not (Test-Path $folder)) 'the app is removed'
Assert (-not (Test-Path 'HKCU:\Software\Classes\IELTSExpert.Pack')) 'the file type is removed'
Assert (-not (Test-Path (Join-Path $records 'Packs'))) 'the downloaded pack is removed'
Assert (Test-Path (Join-Path $records 'Records.sqlite')) 'the records are kept'
