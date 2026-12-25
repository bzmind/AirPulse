[Setup]
AppId=AirPulseDesktop
AppName=AirPulse
AppVersion=1.22.0
DisableReadyPage=no
DefaultDirName={localappdata}\Programs\AirPulse
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
PrivilegesRequired=lowest
SetupMutex=AirPulseSetup
OutputDir=..\dist
OutputBaseFilename=AirPulse-Setup
WizardStyle=modern
SetupIconFile=..\src\Assets\App.ico
UninstallDisplayIcon={app}\AirPulse.exe
RestartApplications=no
CloseApplications=no
AppSupportURL=https://github.com/bzmind/AirPulse

[Files]
Source: "..\dist\AirPulse.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Credits.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\.build\setup\AirPulse-Bluetooth.exe"; Flags: dontcopy nocompression

[Icons]
Name: "{autoprograms}\AirPulse"; Filename: "{app}\AirPulse.exe"

[Run]
Filename: "{app}\AirPulse.exe"; Description: "Launch AirPulse"; Flags: nowait postinstall skipifsilent; Check: CanLaunch

[Code]
const Key = 'SYSTEM\CurrentControlSet\Services\AirPodsHci';
var PendingBoot: Boolean;

function CanLaunch(): Boolean;
begin
  Result := not PendingBoot;
end;

function InitializeSetup(): Boolean;
var Net: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Net) and (Net >= 528040);
  if not Result then SuppressibleMsgBox('Install .NET Framework 4.8 or later first.', mbError, MB_OK, IDOK);
end;

function UpdateReadyMemo(Space, NewLine, UserInfo, DirInfo, TypeInfo,
  ComponentsInfo, GroupInfo, TasksInfo: String): String;
begin
  Result := 'AirPulse requires the AirPods Bluetooth service (AAP).' + NewLine + NewLine +
    'Pair your AirPods first. Setup reuses a running service or installs AirPodsHci and usbip-win2 with administrator approval.' +
    NewLine + NewLine + 'Driver changes can temporarily disconnect Bluetooth devices. Use a wired keyboard or mouse if needed.';
end;

function CheckService(): String;
var Code: Integer;
begin
  Result := 'AirPods Bluetooth is not running. Start AirPodsHci in Windows Services or repair the service, then retry.';
  if not FileExists(ExpandConstant('{commonpf64}\USBip\usbip.exe')) or
    not RegKeyExists(HKLM64,'SYSTEM\CurrentControlSet\Services\usbip2_ude') then begin
    Result := 'The USBip driver or application is missing. Repair USBip and retry.';
    exit;
  end;
  if Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "if ((Get-Service -Name AirPodsHci -ErrorAction Stop).Status -eq ''Running'') { exit 0 }; exit 1"',
    ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    Result := '';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if PendingBoot then exit;
  if RegKeyExists(HKLM64, Key) then begin
    Log('Checking existing AirPodsHci without changing drivers.');
    Result := CheckService();
    exit;
  end;
  ExtractTemporaryFile('AirPulse-Bluetooth.exe');
  if not ShellExec('runas', ExpandConstant('{tmp}\AirPulse-Bluetooth.exe'),
      '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, Code) then Code := 10;
  case Code of
    0: Result := CheckService();
    12: PendingBoot := True;
    20: Result := 'No compatible USB Bluetooth adapter detected. Enable Bluetooth or connect a supported adapter and retry.';
    21: Result := 'USBip needs repair. Both the driver and command-line tool are required.';
  else
    Result := 'AAP setup did not complete. Approve the administrator prompt and check AirPods Bluetooth in Services before retrying.';
  end;
  Log('Bluetooth setup returned ' + IntToStr(Code) + ' ' + Result);
end;

procedure CurPageChanged(Page: Integer);
begin
  if Page = wpFinished then begin
    if PendingBoot then WizardForm.FinishedLabel.Caption := 'Restart Windows to start AirPodsHci, then open AirPulse from Start.'
    else WizardForm.FinishedLabel.Caption := 'AirPulse is ready. Connect your AirPods to receive AAP battery readings.';
  end;
end;

function GetCustomSetupExitCode(): Integer;
begin
  if PendingBoot then Result := 3010 else Result := 0;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Command: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','AirPulse',Command)
    and (CompareText(Command,ExpandConstant('"{app}\AirPulse.exe" --startup')) = 0) then
      RegDeleteValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','AirPulse');
end;
