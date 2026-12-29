[Setup]
AppId=AirPulseDesktop
AppName=AirPulse
AppVersion=1.24.0
DisableReadyPage=no
DefaultDirName={localappdata}\Programs\AirPulse
DisableDirPage=yes
DisableProgramGroupPage=yes
; An x86 helper launches WOW64 PowerShell and resolves the wrong Program Files.
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
PrivilegesRequired=lowest
SetupMutex=AirPulseSetup
OutputDir=..\dist
OutputBaseFilename=AirPulse-Setup
WizardStyle=modern
SetupIconFile=..\src\Assets\App.ico
UninstallDisplayIcon={app}\AirPulse.exe
RestartApplications=no
CloseApplications=yes
CloseApplicationsFilter=AirPulse.exe
AppSupportURL=https://github.com/bzmind/AirPulse

[Files]
Source: "..\dist\AirPulse.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Credits.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "Readiness.ps1"; Flags: dontcopy
Source: "..\.build\setup\AirPulse-Bluetooth.exe"; Flags: dontcopy nocompression

[Icons]
Name: "{autoprograms}\AirPulse"; Filename: "{app}\AirPulse.exe"

[Run]
Filename: "{app}\AirPulse.exe"; Description: "Launch AirPulse"; Flags: nowait postinstall skipifsilent; Check: CanLaunch

[Code]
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
    'Pair your AirPods in Windows first. Setup will install or repair Bluetooth support if needed. Approve the administrator prompt if shown.' +
    NewLine + NewLine + 'Driver changes can temporarily disconnect Bluetooth devices. Use a wired keyboard or mouse if needed.';
end;

function CheckService(): Integer;
begin
  if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "' +
      ExpandConstant('{tmp}\Readiness.ps1') + '" -Mode Check',
      ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, Result) then Result := 25;
  Log('Read-only Bluetooth check returned ' + IntToStr(Result));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if PendingBoot then exit;
  ExtractTemporaryFile('Readiness.ps1');
  Code := CheckService();
  if Code = 0 then begin
    Log('Reusing the running, automatic Bluetooth service.');
    exit;
  end;
  if Code = 10 then begin
    ExtractTemporaryFile('AirPulse-Bluetooth.exe');
    if not ShellExec('runas', ExpandConstant('{tmp}\AirPulse-Bluetooth.exe'),
        '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then begin
      Result := 'Approve the administrator prompt to set up Bluetooth, then retry.';
      exit;
    end;
    Log('Bluetooth setup returned ' + IntToStr(Code));
    if Code = 0 then Code := CheckService();
  end;
  case Code of
    0: Result := '';
    12: PendingBoot := True;
    20: Result := 'Enable Bluetooth or connect a compatible USB Bluetooth adapter, then retry.';
    21: Result := 'The USB Bluetooth driver installation is incomplete. Restart Windows and run setup again.';
    23: Result := 'Pair your AirPods in Windows Settings > Bluetooth & devices, then retry.';
    24: Result := 'An incompatible Bluetooth installation was found. Setup left it unchanged. See the setup details on GitHub.';
    26: Result := 'The battery connection is unavailable. Check that Bluetooth is enabled, then retry. If necessary, restart Windows and run setup again.';
    25: Result := 'Windows could not verify Bluetooth readiness. Let Bluetooth finish starting, then retry.';
  else
    Result := 'AirPulse could not finish Bluetooth setup. Check that your AirPods are paired and Bluetooth is enabled, then retry.';
  end;
end;

procedure CurPageChanged(Page: Integer);
begin
  if Page = wpFinished then begin
    if PendingBoot then WizardForm.FinishedLabel.Caption := 'Restart Windows to finish setup, then open AirPulse from Start.'
    else WizardForm.FinishedLabel.Caption := 'AirPulse is ready. Connect your AirPods to see battery readings.';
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
