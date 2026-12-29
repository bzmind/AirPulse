# Both setup processes use this read-only check. No AirPods connection is
# needed at install time: the service needs a paired device, even when asleep.
param([ValidateSet('Check','Probe')][string]$Mode = 'Check')
# Inno can inherit PowerShell 7's module path. This Windows PowerShell
# child must use its own inbox Get-Acl, Get-FileHash and CIM modules.
if ($MyInvocation.InvocationName -ne '.') { $env:PSModulePath = "$PSHOME\Modules" }
$ErrorActionPreference = 'Stop'
$serviceKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\AirPodsHci'
$serviceHash = '69F5BA0CBB40B911B8A83F9A13060D488BF6C86468FB76ED2CED8A30ED104F7F'

function Test-TrustedPath([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
    $owner = (Get-Acl -LiteralPath $Path).GetOwner([Security.Principal.SecurityIdentifier]).Value
    return $owner -in @('S-1-5-18','S-1-5-32-544')
}

function Get-VerifiedBinary($Config) {
    if ($Config.Type -ne 16 -or $Config.ObjectName -ne 'LocalSystem') { return }
    foreach ($folder in 'AirPulse Bluetooth','AirPodsWin') {
        $dir = Join-Path $env:ProgramFiles $folder
        $file = Join-Path $dir 'airpods-hci-service.exe'
        if ($Config.ImagePath -ne ('"' + $file + '" --service')) { continue }
        if ((Test-Path -LiteralPath $file -PathType Leaf) -and (Test-TrustedPath $dir) -and
            (Test-TrustedPath $file) -and (Get-FileHash -LiteralPath $file).Hash -eq $serviceHash) {
            return $file
        }
    }
}

function Test-UsbReady {
    return (Test-Path -LiteralPath "$env:ProgramFiles\USBip\usbip.exe" -PathType Leaf) -and
           (Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Services\usbip2_ude')
}

function Test-AutomaticRecovery($Config, [string]$Binary) {
    if ($Config.Start -ne 2 -or $Config.DelayedAutoStart -eq 1 -or
        $Config.FailureActionsOnNonCrashFailures -ne 1 -or
        $Config.FailureCommand -ne ('"' + $Binary + '" --restore-bluetooth')) { return $false }
    # SCM stores a 20-byte header followed by SC_ACTION pairs (type, delay).
    # Two bounded restarts, then return control of the adapter to Windows.
    $bytes = $Config.FailureActions
    if ($bytes.Length -ne 44) { return $false }
    $expected = @(600,0,0,3,20,1,15000,1,45000,3,4000)
    for ($i=0; $i -lt $expected.Count; $i++) {
        if ([BitConverter]::ToUInt32($bytes,4*$i) -ne $expected[$i]) { return $false }
    }
    return $true
}

function Get-SettledStatus($Service) {
    # AirPodsHci reports StartPending while Windows enumerates the adapter.
    # Don't issue a second start or run the adapter probe during a handover.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($Service.Status -in @('StartPending','StopPending')) {
        if ($watch.Elapsed.TotalSeconds -ge 110) { throw 'Bluetooth initialization timed out.' }
        Start-Sleep -Milliseconds 200
        $Service.Refresh()
    }
    return [string]$Service.Status
}

function Test-PairedAirPods([string[]]$StatusLines) {
    # Match the pinned service's product record, independent of the user's
    # display name and the current Connected flag. Don't log device names.
    return [bool]($StatusLines -match '^\s*Product ID\s*:\s*0x[0-9a-f]{4}\s*\|\s*AAP Server SDP:')
}

function Test-FeedStatus([string]$Line) {
    if (!$Line -or $Line.Length -gt 4096) { return $false }
    try { $reply = ConvertFrom-Json -InputObject $Line -ErrorAction Stop }
    catch { return $false }
    # A closed case is fine. A running service without a usable AAP channel
    # is not. Do not change the provider's safety settings.
    return $reply.type -eq 'status' -and $reply.aap_connected -is [bool] -and
           $reply.safe_mode -is [bool] -and !$reply.safe_mode
}

function Test-BatteryFeed {
    # Verify access as the actual desktop user. The service sends its status
    # immediately on attach. Never write to the pipe or wait for a battery.
    for ($attempt=0; $attempt -lt 3; $attempt++) {
        $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'airpods-aap-v1',
            [IO.Pipes.PipeDirection]::InOut, [IO.Pipes.PipeOptions]::Asynchronous,
            [Security.Principal.TokenImpersonationLevel]::Anonymous)
        try {
            $pipe.Connect(1000)
            $reader = [IO.StreamReader]::new($pipe)
            $line = $reader.ReadLineAsync()
            if ($line.Wait(1200) -and (Test-FeedStatus $line.Result)) { return $true }
        } catch [UnauthorizedAccessException] { return $false }
        catch { } # The pipe can be recreated just as a login finishes.
        finally { $pipe.Dispose() }
    }
    return $false
}

function Get-SetupStatus([bool]$Probe) {
    if (Test-Path -LiteralPath $serviceKey) {
        $status = Get-SettledStatus (Get-Service -Name AirPodsHci)
        $config = Get-ItemProperty -LiteralPath $serviceKey
        $binary = Get-VerifiedBinary $config
        if (!$binary) { return 24 }
        if ($status -eq 'Running') {
            if (!(Test-UsbReady)) { return 21 }
            if (Test-AutomaticRecovery $config $binary) {
                if (!$Probe -and !(Test-BatteryFeed)) { return 26 }
                return 0
            }
            if ($Probe) { return 0 } # Only startup policy needs repair.
            return 10
        }
        if ($status -ne 'Stopped') { return 25 }
    }
    if (!$Probe) { return 10 }
    $probeFile = Join-Path $PSScriptRoot 'adapter-check.exe'
    if ((Get-FileHash -LiteralPath $probeFile).Hash -ne $serviceHash) { return 24 }
    & $probeFile --check-adapter | Out-Null
    if ($LASTEXITCODE -in @(20,22)) { return 20 }
    if ($LASTEXITCODE) { return 10 }
    $lines = & $probeFile --status
    if ($LASTEXITCODE) { return 10 }
    if (!(Test-PairedAirPods $lines)) { return 23 }
    return 0
}

if ($MyInvocation.InvocationName -ne '.') {
    try { exit (Get-SetupStatus ($Mode -eq 'Probe')) }
    catch { exit 25 }
}
