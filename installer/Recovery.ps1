# Called only by the elevated installer. ServiceTests supplies a simulated
# controller and captures SCM operations without modifying the machine.
function Set-AutomaticRecovery([string]$Binary, [bool]$StartNow) {
    # The service owns the radio. On launches and shutdowns the desktop app
    # only attaches to its pipe. SCM handles boot and bounded failure recovery.
    Invoke-ScChecked config $name start= auto
    Invoke-ScChecked failure $name reset= 600 actions= restart/15000/restart/45000/run/4000 command= ('\"' + $Binary + '\" --restore-bluetooth')
    if ($StartNow) {
        # Allow only setup to handle rollback during the initial handover.
        Invoke-ScChecked failureflag $name 0
        $controller = Get-Service -Name $name
        $status = Get-SettledStatus $controller
        if ($status -eq 'Stopped') {
            $controller.Start()
            $controller.Refresh()
            $status = Get-SettledStatus $controller
        }
        if ($status -ne 'Running') { throw 'Bluetooth did not finish starting.' }
    }
    # Includes initialization failures reported to SCM, not just crashes.
    Invoke-ScChecked failureflag $name 1
    if (!(Test-AutomaticRecovery (Get-ItemProperty -LiteralPath $serviceKey) $Binary)) {
        throw 'Could not verify automatic startup and recovery.'
    }
}
