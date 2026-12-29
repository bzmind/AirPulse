// Shared with the dry-run installer. Probe and check prerequisites before
// copying service files. Never take ownership of a pre-existing installation.
var RepairExisting, OnBoot: Boolean;

function PrepareBluetooth(): Integer;
var Code: Integer;
begin
  OnBoot := False;
  RepairExisting := ServiceExists();
  Result := ProbeBluetooth();
  Log('Bluetooth preflight returned ' + IntToStr(Result));
  if Result <> 0 then exit;
  if RepairExisting <> ServiceExists() then begin Result := 25; exit; end;
  if not HasUsbCli() or not HasUsbDriver() then begin
    Code := InstallUsb();
    Log('USBip returned ' + IntToStr(Code));
    if Code = 3010 then OnBoot := True
    else if Code <> 0 then begin Result := 21; exit; end;
  end;
  if not HasUsbCli() or not HasUsbDriver() then Result := 21;
  if RepairExisting <> ServiceExists() then Result := 25;
end;

function ConfigureBluetooth(): Integer;
var Action: String;
begin
  Result := 25;
  if RepairExisting <> ServiceExists() then exit;
  if RepairExisting then begin
    if OnBoot then Action := 'RepairOnBoot' else Action := 'Repair';
  end else begin
    if OnBoot then Action := 'OnBoot' else Action := 'Install';
  end;
  Result := ServiceAction(Action);
  if (Result = 0) and OnBoot then Result := 12;
end;
