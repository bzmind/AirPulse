param([switch]$Test,[switch]$Stage,[switch]$GlassTest,[switch]$CornerTest,[switch]$HoverTest,[switch]$FrameTest)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_HOME="$PSScriptRoot\.build"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$sdk=dotnet --version
$compiler="$env:ProgramFiles\dotnet\sdk\$sdk\Roslyn\bincore\csc.dll"
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System.Runtime','System','System.Core','System.Xml','System.Xaml','System.Drawing','System.Windows.Forms','System.Runtime.Serialization','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\PresentationCore','WPF\WindowsBase','WPF\PresentationFramework' | ForEach-Object {"/r:$fw\$_.dll"}
$refs += 'Foundation','Storage','Devices','System','UI','Graphics' | ForEach-Object {"/r:$env:windir\System32\WinMetadata\Windows.$_.winmd"}
$refs+="/r:$fw\System.Numerics.Vectors.dll"
$refs+="/r:$fw\System.Numerics.dll"
$refs+="/r:$fw\System.ServiceProcess.dll"
$assets=@(Get-ChildItem src\Assets -File | ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
if(Test-Path src\Assets\App.ico){$assets+='/win32icon:src\Assets\App.ico'}
$files=Get-ChildItem src\*.cs | ForEach-Object FullName
if(!(Test-Path dist)){New-Item -ItemType Directory dist | Out-Null}
if(!(Test-Path .build)){New-Item -ItemType Directory .build | Out-Null}
if($Test){$assets+=@("/target:exe","/main:AirPulse.Test","/out:.build\AirPulse.Tests.exe","tools\Test.cs")}
# Only this optional test needs the MinGW-w64 C++ toolchain and DXGI.
if($FrameTest){
    g++ -std=c++17 -O2 -static -shared tools\FrameProbe.cpp -o .build\AirPulse.FrameProbe.dll -ldxgi -ld3d11 -ldxguid
    if($LASTEXITCODE){exit $LASTEXITCODE}
    $assets+=@("/target:exe","/main:AirPulse.FrameTest","/out:.build\AirPulse.FrameTest.exe","tools\FrameTest.cs")
}
if($Stage){
    if(!(Test-Path .build\release)){New-Item -ItemType Directory .build\release | Out-Null}
    $assets+='/out:.build\release\AirPulse.exe'
}
if($HoverTest){$assets+=@("/target:exe","/main:AirPulse.HoverTest","/out:.build\HoverTest.exe","tools\HoverTest.cs")}
if($CornerTest){$assets+=@("/main:AirPulse.CornerTest","/out:.build\CornerTest.exe","tools\CornerTest.cs")}
if($GlassTest){$assets+=@("/main:AirPulse.GlassTest","/out:.build\GlassTest.exe","tools\GlassTest.cs")}
dotnet $compiler /noconfig /nostdlib+ /nologo /target:winexe /platform:x64 /nullable:enable /optimize+ /win32manifest:src\app.manifest /out:dist\AirPulse.exe @refs @assets @files
exit $LASTEXITCODE
