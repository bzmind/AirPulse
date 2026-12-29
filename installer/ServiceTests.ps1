# No elevation or Pester required. These stand-ins never contact SCM.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Readiness.ps1')
. (Join-Path $PSScriptRoot 'Recovery.ps1')
$name = 'AirPodsHci'
$binary = 'C:\Program Files\AirPulse Bluetooth\airpods-hci-service.exe'
$checks = 0
function Assert-Case($Success, [string]$Label) {
    if (!$Success) { throw "FAILED $Label" }
    $script:checks++
    Write-Output "PASS $Label"
}
function New-TestConfig {
    [pscustomobject]@{
        Start = 2; DelayedAutoStart = 0; FailureActionsOnNonCrashFailures = 1
        ImagePath = '"' + $binary + '" --service'; Type = 16; ObjectName = 'LocalSystem'
        FailureCommand = '"' + $binary + '" --restore-bluetooth'
        FailureActions = [byte[]]@(600,0,0,3,20,1,15000,1,45000,3,4000 |
            ForEach-Object { [BitConverter]::GetBytes([int]$_) })
    }
}
function New-TestController($Status) {
    $controller = [pscustomobject]@{Status=$Status; Starts=0; Refreshes=0; Final='Running'}
    $controller | Add-Member ScriptMethod Start {
        if ($this.Status -ne 'Stopped') { throw 'Duplicate start' }
        $this.Starts++
        $this.Status = 'StartPending'
    }
    $controller | Add-Member ScriptMethod Refresh {
        $this.Refreshes++
        $this.Status = $this.Final
    }
    return $controller
}

# Exercise the actual validators before stubbing out binary verification.
$cfg = New-TestConfig
Assert-Case (Test-AutomaticRecovery $cfg $binary) 'SCM recovery record'
$cfg.FailureActions = $null
Assert-Case (!(Test-AutomaticRecovery $cfg $binary)) 'Missing recovery actions'
$cfg = New-TestConfig
$cfg.FailureActions[28] = 0
Assert-Case (!(Test-AutomaticRecovery $cfg $binary)) 'Missing second retry'
$cfg = New-TestConfig
$cfg.FailureCommand = 'other'
Assert-Case (!(Test-AutomaticRecovery $cfg $binary)) 'Unexpected recovery command'
$cfg.ImagePath = '"C:\unknown\airpods-hci-service.exe" --service'
Assert-Case (!(Get-VerifiedBinary $cfg)) 'Unknown service path rejected'
Assert-Case (Test-PairedAirPods @('  Product ID     : 0x2027 | AAP Server SDP: true | Connected: false')) 'Pairing accepted with lid closed'
Assert-Case (!(Test-PairedAirPods @('  Paired AirPods : NOT FOUND'))) 'No pairing rejected'
Assert-Case (!(Test-PairedAirPods @('  Paired AirPods : Product ID : 0x2027 | AAP Server SDP: true'))) 'Display name cannot mimic product record'

Assert-Case (Test-FeedStatus '{"type":"status","aap_connected":false,"safe_mode":false}') 'Sleeping earbuds do not block setup'
Assert-Case (Test-FeedStatus '{"type":"status","aap_connected":true,"safe_mode":false}') 'Connected earbuds accepted'
Assert-Case (!(Test-FeedStatus '{"type":"status","aap_connected":true,"safe_mode":true}')) 'Safe mode is respected'
Assert-Case (!(Test-FeedStatus 'not-json')) 'Malformed status rejected'
Assert-Case (!(Test-FeedStatus '{"type":"status"}')) 'Incomplete status rejected'
function Test-BatteryFeed { return $accessible }
$accessible = $true
function Test-Path { return $registered }
function Get-Service { return $controller }
function Get-ItemProperty { return $cfg }
function Get-VerifiedBinary { if ($trusted) { return $binary } }
function Test-UsbReady { return $usb }
function Invoke-ScChecked { [void]$commands.Add(($args -join ' ')) }
$commands = [Collections.Generic.List[string]]::new()
$cfg = New-TestConfig
$controller = New-TestController 'Running'
$registered = $false
$usb = $true
$trusted = $true
Assert-Case ((Get-SetupStatus $false) -eq 10) 'Missing service requests setup'
$registered = $true
Assert-Case ((Get-SetupStatus $false) -eq 0 -and !$commands.Count) 'Healthy installation needs no elevation'
$accessible = $false
Assert-Case ((Get-SetupStatus $false) -eq 26 -and !$commands.Count) 'Running service without working IPC is not reported as ready'
$accessible = $true
$controller = New-TestController 'StartPending'
Assert-Case ((Get-SetupStatus $false) -eq 0 -and $controller.Refreshes -eq 1 -and !$controller.Starts) 'Boot already in progress finishes without a second start'
$trusted = $false
Assert-Case ((Get-SetupStatus $true) -eq 24) 'Unrecognized service never modified'
$trusted = $true
$usb = $false
Assert-Case ((Get-SetupStatus $true) -eq 21) 'No driver change while proxy is live'
$usb = $true
foreach ($field in 'Start','DelayedAutoStart','FailureActionsOnNonCrashFailures') {
    $cfg = New-TestConfig
    $cfg.$field = @{Start=3;DelayedAutoStart=1;FailureActionsOnNonCrashFailures=0}[$field]
    Assert-Case ((Get-SetupStatus $false) -eq 10 -and (Get-SetupStatus $true) -eq 0) "Repair startup policy $field"
}
$cfg = New-TestConfig
$controller = New-TestController 'Stopped'
Assert-Case ((Get-SetupStatus $false) -eq 10) 'Stopped service requests setup'
Set-AutomaticRecovery $binary $true
Assert-Case ($controller.Starts -eq 1 -and $controller.Status -eq 'Running') 'Start stopped proxy once'
Assert-Case ($commands.Count -eq 4 -and $commands[0] -eq 'config AirPodsHci start= auto' -and
    $commands[1].Contains('restart/15000/restart/45000/run/4000') -and
    $commands[2] -eq 'failureflag AirPodsHci 0' -and $commands[3] -eq 'failureflag AirPodsHci 1') 'Bounded retry and startup error recovery'
$commands.Clear()
$controller = New-TestController 'Running'
Set-AutomaticRecovery $binary $false
Assert-Case (!$controller.Starts -and !$controller.Refreshes -and $commands.Count -eq 3) 'Auto-start repair leaves active audio alone'
$commands.Clear()
$controller = New-TestController 'Stopped'
Set-AutomaticRecovery $binary $false
Assert-Case (!$controller.Starts -and $commands[-1] -eq 'failureflag AirPodsHci 1') 'USBip reboot defers proxy but arms recovery'
$controller.Final = 'Stopped'
$failed = $false
try { Set-AutomaticRecovery $binary $true } catch { $failed = $true }
Assert-Case ($failed -and $controller.Starts -eq 1) 'Failed startup is never reported as ready'
Write-Output "$checks policy checks passed"
