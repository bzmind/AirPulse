#define ServiceDir "{commonpf64}\AirPulse Bluetooth"
[Setup]
AppId=AirPulseHci
AppName=AirPulse Bluetooth
AppVersion=0.4.4
CreateAppDir=no
Uninstallable=InstallingService
UninstallFilesDir={#ServiceDir}
DisableProgramGroupPage=yes
; An x86 helper launches WOW64 PowerShell and resolves the wrong Program Files.
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
PrivilegesRequired=admin
SetupMutex=AirPodsNativeSetup
OutputDir=..\.build\setup
OutputBaseFilename=AirPulse-Bluetooth
CloseApplications=no
RestartApplications=no
Compression=lzma2
SolidCompression=no
WizardStyle=modern
UninstallDisplayName=AirPulse Bluetooth (AirPodsHci)
SetupIconFile=..\src\Assets\App.ico

[Files]
Source: "..\.build\setup\USBip-0.9.8.1-x64.exe"; Flags: dontcopy nocompression
Source: "..\.build\setup\airpods-hci-service.exe"; DestName: "adapter-check.exe"; Flags: dontcopy
Source: "service.ps1"; DestName: "repair.ps1"; Flags: dontcopy
Source: "Readiness.ps1"; Flags: dontcopy
Source: "Recovery.ps1"; Flags: dontcopy
Source: "aap-proxy-common.ps1"; Flags: dontcopy
Source: "..\.build\setup\airpods-hci-service.exe"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService
Source: "service.ps1"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService
Source: "Readiness.ps1"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService
Source: "Recovery.ps1"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService
Source: "aap-proxy-common.ps1"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService
Source: "*-LICENSE.txt"; DestDir: "{#ServiceDir}"; Flags: ignoreversion; Check: InstallingService

[Code]
const ServiceKey = 'SYSTEM\CurrentControlSet\Services\AirPodsHci';
var Outcome: Integer;
    InstallFiles: Boolean;

function InstallingService(): Boolean;
begin
  Result := InstallFiles;
end;

function RunScript(Path, Params: String): Integer;
begin
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "' +
    ExpandConstant(Path) + '" ' + Params, ExpandConstant('{sys}'), SW_HIDE,
    ewWaitUntilTerminated, Result) then Result := 10;
end;

function ServiceAction(Action: String): Integer;
begin
  if (Action = 'Repair') or (Action = 'RepairOnBoot') then begin
    // Only scripts from this elevated package run. No files or uninstall
    // registration are written over AirPods Native or an existing service.
    ExtractTemporaryFile('repair.ps1');
    ExtractTemporaryFile('Recovery.ps1');
    ExtractTemporaryFile('aap-proxy-common.ps1');
    Result := RunScript('{tmp}\repair.ps1', '-Action ' + Action);
  end else Result := RunScript('{#ServiceDir}\service.ps1', '-Action ' + Action);
  Log('Service action ' + Action + ' returned ' + IntToStr(Result));
end;

function ServiceExists(): Boolean;
begin
  Result := RegKeyExists(HKLM64, ServiceKey);
end;

function ProbeBluetooth(): Integer;
begin
  ExtractTemporaryFile('Readiness.ps1');
  ExtractTemporaryFile('adapter-check.exe');
  Result := RunScript('{tmp}\Readiness.ps1', '-Mode Probe');
end;

function HasUsbCli(): Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\USBip\usbip.exe'));
end;

function HasUsbDriver(): Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\usbip2_ude');
end;

function InstallUsb(): Integer;
begin
  ExtractTemporaryFile('USBip-0.9.8.1-x64.exe');
  if not Exec(ExpandConstant('{tmp}\USBip-0.9.8.1-x64.exe'),
     '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTEXITCODE=3010 /NORESTARTAPPLICATIONS',
     ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Result) then Result := 21;
end;

#include "Flow.iss"

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  Outcome := PrepareBluetooth();
  InstallFiles := (Outcome = 0) and not RepairExisting;
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if (Step = ssPostInstall) and (Outcome = 0) then Outcome := ConfigureBluetooth();
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := Outcome;
end;

function InitializeUninstall(): Boolean;
begin
  Result := not RegKeyExists(HKLM64, ServiceKey) or (ServiceAction('Remove') = 0);
  if not Result then
    SuppressibleMsgBox('Bluetooth recovery could not be verified. Service files have been kept. Restart and try uninstalling again.', mbError, MB_OK, IDOK);
end;
