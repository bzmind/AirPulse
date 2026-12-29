#Requires -RunAsAdministrator
param([Parameter(Mandatory)][ValidateSet('Install','Remove','OnBoot','Repair','RepairOnBoot')][string]$Action)
# Adapted from AirPods Native 0.4.4. See HCI-LICENSE.txt.
# Inno can inherit PowerShell 7's module path. This Windows PowerShell
# child must use its own inbox Get-Acl, Get-FileHash and CIM modules.
$env:PSModulePath = "$PSHOME\Modules"
$ErrorActionPreference = 'Stop'
$name = 'AirPodsHci'
$root = Join-Path $env:ProgramFiles 'AirPulse Bluetooth'
$exe = Join-Path $root 'airpods-hci-service.exe'
$sc = Join-Path $env:SystemRoot 'System32\sc.exe'
$state = Join-Path $env:ProgramData 'AirPodsWin'
. (Join-Path $PSScriptRoot 'Readiness.ps1')
. (Join-Path $PSScriptRoot 'Recovery.ps1')
. (Join-Path $PSScriptRoot 'aap-proxy-common.ps1')

function Invoke-ScChecked {
    & $sc @args
    if ($LASTEXITCODE) {throw "sc.exe $args failed ($LASTEXITCODE)"}
}
function Wait-ProxyExit {
    for ($i=0; $i -lt 150; $i++) {
        if (!(Get-AirPodsHciStopHint)) { return }
        Start-Sleep -Milliseconds 100
    }
    $hint = Get-AirPodsHciStopHint
    if ($hint) { throw $hint }
}
function Restore-NativeBluetooth {
    & $exe --restore-bluetooth
    if ($LASTEXITCODE) {throw 'Could not verify native Bluetooth. Recovery files have been retained.'}
}
function Protect-ServiceState {
    # Never write through a user-owned backup or junction.
    if (!(Test-Path -LiteralPath $state)) { New-Item -ItemType Directory -Path $state | Out-Null }
    foreach ($path in @($state,"$state\bt_driver_backup.json","$state\last-service-error.txt")) {
        if ((Test-Path -LiteralPath $path) -and !(Test-TrustedPath $path)) {
            throw "Untrusted service path: $path"
        }
    }
    $acl = Get-Acl -LiteralPath $state
    $acl.SetSecurityDescriptorSddlForm('D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FRFX;;;BU)',[System.Security.AccessControl.AccessControlSections]::Access)
    Set-Acl -LiteralPath $state -AclObject $acl
}

$service = Get-Service -Name $name -ErrorAction SilentlyContinue
if ($Action -eq 'Remove') {
    if (!$service) { exit 0 }
    $config = Get-ItemProperty -LiteralPath $serviceKey
    if ($config.ImagePath -ne ('"' + $exe + '" --service')) { exit 0 }
    if ((Get-VerifiedBinary $config) -ne $exe) { throw 'Unexpected service binary.' }
    if ($service.Status -ne 'Stopped') {
        $service.Stop()
        $service.WaitForStatus('Stopped',[TimeSpan]::FromSeconds(60))
    }
    Wait-ProxyExit
    if (Test-Path -LiteralPath "$state\bt_driver_backup.json") { Restore-NativeBluetooth }
    Invoke-ScChecked delete $name
    exit 0
}

$repair = $Action -in @('Repair','RepairOnBoot')
$deferred = $Action -in @('OnBoot','RepairOnBoot')
if ($repair -ne [bool]$service) { throw 'The Bluetooth installation changed during setup.' }
if (!(Test-UsbReady)) { exit 21 }
if ($repair) {
    $status = Get-SettledStatus $service
    $config = Get-ItemProperty -LiteralPath $serviceKey
    $exe = Get-VerifiedBinary $config
    if (!$exe) { exit 24 }
    if ($status -eq 'Running') {
        if (!(Test-AutomaticRecovery $config $exe)) { Set-AutomaticRecovery $exe $false }
        exit 0
    }
    if ($status -ne 'Stopped') { exit 25 }
} elseif ($PSScriptRoot -ne $root -or !(Test-TrustedPath $root) -or !(Test-TrustedPath $exe) -or
          (Get-FileHash -LiteralPath $exe).Hash -ne $serviceHash) {
    throw 'Unexpected service directory or binary.'
}

Wait-ProxyExit
Protect-ServiceState
if (!$repair) {
    New-Service -Name $name -BinaryPathName ('"' + $exe + '" --service') -DisplayName 'AirPods Bluetooth' -StartupType Manual | Out-Null
}
try {
    Set-AutomaticRecovery $exe (!$deferred)
} catch {
    $failure = $_
    # Never race an active proxy or interrupt sound to retry setup.
    $current = Get-Service -Name $name
    if ((Get-SettledStatus $current) -eq 'Stopped') {
        Invoke-ScChecked config $name start= demand
        Wait-ProxyExit
        if (Test-Path -LiteralPath "$state\bt_driver_backup.json") { Restore-NativeBluetooth }
    }
    throw $failure
}
