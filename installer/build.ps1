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
function Assert-InstallerArchitecture([string]$Path) {
    # An x86 installer redirects Windows PowerShell and service paths to WOW64,
    # even with 64-bit install mode. Check both executable headers before release.
    $file = [IO.BinaryReader]::new([IO.File]::OpenRead((Resolve-Path $Path).Path))
    try {
        $file.BaseStream.Position = 0x3c
        $file.BaseStream.Position = $file.ReadInt32()
        if ($file.ReadUInt32() -ne 0x4550 -or $file.ReadUInt16() -ne 0x8664) {
            throw "Expected a native x64 installer: $Path"
        }
    } finally { $file.Dispose() }
}
foreach($project in 'Bluetooth','AirPulse'){
    & $Compiler -q "installer\$project.iss"
    if($LASTEXITCODE){throw "$project compilation failed"}
}
Assert-InstallerArchitecture '.build\setup\AirPulse-Bluetooth.exe'
Assert-InstallerArchitecture 'dist\AirPulse-Setup.exe'
Get-FileHash dist/AirPulse-Setup.exe
