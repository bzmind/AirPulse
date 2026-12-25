[Setup]
AppId=AirPulseHci
AppName=AirPulse Bluetooth
AppVersion=0.4.4
DefaultDirName={commonpf64}\AirPulse Bluetooth
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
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
Source: "..\.build\setup\airpods-hci-service.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "service.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "aap-proxy-common.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "*-LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Code]
var Outcome: Integer;
const ServiceKey = 'SYSTEM\CurrentControlSet\Services\AirPodsHci';

function ServiceAction(Action: String): Boolean;
var StatusCode: Integer;
begin
  StatusCode := -1;
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "' +
    ExpandConstant('{app}\service.ps1') + '" -Action ' + Action,
    ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, StatusCode) and (StatusCode = 0);
  Log('Service action ' + Action + ' returned ' + IntToStr(StatusCode));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{commonpf64}\AirPulse Bluetooth')) <> 0 then
    Result := 'Use the default protected Program Files directory.'
  else if RegKeyExists(HKLM64, ServiceKey) then
    Result := 'An AirPodsHci service is already registered. Its files will not be replaced.';
end;

function ServiceExists(): Boolean;
begin
  Result := RegKeyExists(HKLM64, ServiceKey);
end;

function CheckRadio(): Integer;
begin
  if not Exec(ExpandConstant('{app}\airpods-hci-service.exe'), '--check-adapter',
     ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Result) then Result := -1;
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
     '/SILENT /NORESTART /RESTARTEXITCODE=3010 /NORESTARTAPPLICATIONS',
     ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, Result) then Result := -1;
end;

#include "Flow.iss"

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step = ssPostInstall then Outcome := ConfigureBluetooth();
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := Outcome;
end;

function InitializeUninstall(): Boolean;
begin
  Result := not RegKeyExists(HKLM64, ServiceKey) or ServiceAction('Remove');
  if not Result then
    SuppressibleMsgBox('Bluetooth recovery could not be verified. Service files have been kept. Restart and try uninstalling again.', mbError, MB_OK, IDOK);
end;
