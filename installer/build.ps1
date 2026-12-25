param(
    [string]$Compiler = 'ISCC.exe',
    [string]$Service = "$env:ProgramFiles\AirPodsWin\airpods-hci-service.exe",
    [string]$Usbip = "$PSScriptRoot\..\.build\setup\USBip-0.9.8.1-x64.exe"
)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$dir=New-Item .build/setup -ItemType Directory -Force
function Stage-ReleaseFile([string]$File,[string]$Name,[string]$Hash) {
    if((Get-FileHash -LiteralPath $File).Hash -ne $Hash){throw "Unexpected file: $Name"}
    $target=Join-Path $dir $Name
    if((Resolve-Path -LiteralPath $File).Path -ne $target){Copy-Item -LiteralPath $File -Destination $target -Force}
}
Stage-ReleaseFile $Service 'airpods-hci-service.exe' '69F5BA0CBB40B911B8A83F9A13060D488BF6C86468FB76ED2CED8A30ED104F7F'
Stage-ReleaseFile $Usbip 'USBip-0.9.8.1-x64.exe' '38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A'
if((Get-AuthenticodeSignature $Usbip).Status -ne 'Valid'){throw 'Invalid USBip signature'}
if(!(Test-Path dist/AirPulse.exe)){& .\build.ps1; if($LASTEXITCODE){throw 'App compilation failed'}}
foreach($project in 'Bluetooth','AirPulse'){
    & $Compiler -q "installer\$project.iss"
    if($LASTEXITCODE){throw "$project compilation failed"}
}
Get-FileHash dist/AirPulse-Setup.exe
