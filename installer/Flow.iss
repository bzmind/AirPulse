// The only policy for installation, shared with the dry-run test wizard.
// 0 = success, 10 = incomplete, 12 = reboot, 20 = unsupported, 21 = partial USBip.
function ConfigureBluetooth(): Integer;
var Code: Integer;
    Action: String;
begin
  Result := 10;
  if ServiceExists() then exit;
  Code := CheckRadio();
  Log('Adapter check returned ' + IntToStr(Code));
  if Code <> 0 then begin
    if (Code = 20) or (Code = 22) then Result := 20;
    exit;
  end;
  Action := 'Install';
  if not HasUsbCli() and not HasUsbDriver() then begin
    Code := InstallUsb();
    Log('USBip returned ' + IntToStr(Code));
    if Code = 3010 then Action := 'OnBoot'
    else if Code <> 0 then exit;
  end;
  if not HasUsbCli() or not HasUsbDriver() then begin
    Result := 21; exit;
  end;
  if ServiceExists() or not ServiceAction(Action) then exit;
  if Action = 'OnBoot' then Result := 12 else Result := 0;
end;
