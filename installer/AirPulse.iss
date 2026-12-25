[Setup]
AppId=AirPulseDesktop
AppName=AirPulse
AppVersion=1.21.0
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

[Tasks]
Name: "battery"; Description: "Enable precise battery readings (AAP)"; GroupDescription: "Bluetooth"; Flags: checkedonce; Check: OfferService

[Files]
Source: "..\dist\AirPulse.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "Credits.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\.build\setup\AirPulse-Bluetooth.exe"; Flags: dontcopy nocompression

[Icons]
Name: "{autoprograms}\AirPulse"; Filename: "{app}\AirPulse.exe"

[Run]
Filename: "{app}\AirPulse.exe"; Description: "Launch AirPulse"; Flags: nowait postinstall skipifsilent

[Code]
const Key = 'SYSTEM\CurrentControlSet\Services\AirPodsHci';
var Detail: String;
    Outcome: Integer;

function OfferService(): Boolean;
begin
  Result := not RegKeyExists(HKLM64, Key);
end;

function InitializeSetup(): Boolean;
var Net: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Net) and (Net >= 528040);
  if not Result then SuppressibleMsgBox('Install .NET Framework 4.8 or later first.', mbError, MB_OK, IDOK);
end;

procedure InitializeWizard();
begin
  WizardForm.SelectTasksLabel.Caption := 'Pair your AirPods first. AAP installs a Bluetooth service and usbip-win2 with administrator approval. Changing the adapter driver can briefly disconnect all Bluetooth devices. Clear the box for BLE only.';
  WizardForm.SelectTasksLabel.AutoSize := False;
  WizardForm.SelectTasksLabel.Height := ScaleY(74);
  WizardForm.TasksList.Top := WizardForm.SelectTasksLabel.Top + ScaleY(82);
  WizardForm.TasksList.Height := WizardForm.SelectTasksPage.Height - WizardForm.TasksList.Top - ScaleY(8);
end;

procedure CurStepChanged(Step: TSetupStep);
var Code: Integer;
begin
  if Step <> ssPostInstall then exit;
  if not OfferService() then begin
    Detail := 'AirPulse will use your existing AirPodsHci service when running. No Bluetooth drivers were changed.';
    Log(Detail); exit;
  end;
  if not WizardIsTaskSelected('battery') then begin
    Detail := 'AirPulse will use Bluetooth LE. Rerun setup to add AAP.';
    Log(Detail); exit;
  end;
  ExtractTemporaryFile('AirPulse-Bluetooth.exe');
  if not ShellExec('runas', ExpandConstant('{tmp}\AirPulse-Bluetooth.exe'),
      '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, Code) then Code := 10;
  Outcome := Code;
  case Code of
    0: Detail := 'AirPodsHci started. Connect your AirPods to receive AAP readings.';
    12: Detail := 'Restart Windows to finish USBip setup and start AirPodsHci. AirPulse uses BLE until then.';
    20: Detail := 'No compatible USB Bluetooth adapter was detected. AirPulse will use BLE. Enable Bluetooth and rerun setup to retry.';
    21: Detail := 'USBip needs repair. AirPulse will use BLE until both its driver and command-line tool are installed.';
  else
    Detail := 'AirPulse is installed, but AAP setup did not complete. Check AirPods Bluetooth in Services. AirPulse can still use BLE.';
  end;
  Log(Detail);
end;

procedure CurPageChanged(Page: Integer);
begin
  if Page = wpFinished then WizardForm.FinishedLabel.Caption := Detail;
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := Outcome;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Command: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','AirPulse',Command)
    and (CompareText(Command,ExpandConstant('"{app}\AirPulse.exe" --startup')) = 0) then
      RegDeleteValue(HKCU,'Software\Microsoft\Windows\CurrentVersion\Run','AirPulse');
end;
