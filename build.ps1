param([switch]$Test)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if($Test){
    & .\compile.ps1 -Test
    if($LASTEXITCODE){exit $LASTEXITCODE}
    & .\.build\AirPulse.Tests.exe
    exit $LASTEXITCODE
}
& .\compile.ps1
exit $LASTEXITCODE
