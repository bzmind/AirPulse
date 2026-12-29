[Setup]
AppName=AirPulse installer checks
AppVersion=1
PrivilegesRequired=lowest
CreateAppDir=no
Uninstallable=no
OutputDir=..\.build\setup
OutputBaseFilename=FlowTests

[Code]
var Existing, Cli, Driver, Incomplete, Race: Boolean;
    Preflight, UsbResult, StartResult, Calls, Failures: Integer;
    LastAction: String;
function ServiceExists(): Boolean;
begin Result := Existing; end;
function ProbeBluetooth(): Integer;
begin Result := Preflight; end;
function HasUsbCli(): Boolean;
begin Result := Cli; end;
function HasUsbDriver(): Boolean;
begin Result := Driver; end;
function InstallUsb(): Integer;
begin
  Calls := Calls + 1;
  if not Incomplete then begin Cli := True; Driver := True; end;
  Result := UsbResult;
end;
function ServiceAction(Action: String): Integer;
begin LastAction := Action; Result := StartResult; end;

#include "Flow.iss"

procedure RunCase(Name: String; Present, HaveCli, HaveDriver: Boolean;
   Check, Usb, Start, Expected, Count: Integer; Mode: String);
var Actual: Integer;
begin
  Existing := Present; Cli := HaveCli; Driver := HaveDriver;
  Preflight := Check; UsbResult := Usb; StartResult := Start; Calls := 0; LastAction := '';
  Actual := PrepareBluetooth();
  if Race then Existing := not Existing;
  if Actual = 0 then Actual := ConfigureBluetooth();
  if (Actual <> Expected) or (Calls <> Count) or (LastAction <> Mode) then begin
    Failures := Failures + 1; Log('FAILED ' + Name + ' result=' + IntToStr(Actual) + ' action=' + LastAction);
  end else Log('PASS ' + Name);
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step <> ssPostInstall then exit;
  RunCase('clean',False,False,False,0,0,0,0,1,'Install');
  RunCase('deferred start',False,False,False,0,3010,0,12,1,'OnBoot');
  RunCase('unsupported or missing adapter',False,False,False,20,0,0,20,0,'');
  RunCase('pair before drivers',False,False,False,23,0,0,23,0,'');
  RunCase('unverified service',True,False,False,24,0,0,24,0,'');
  RunCase('busy service',True,False,False,25,0,0,25,0,'');
  RunCase('incomplete live service',True,True,False,21,0,0,21,0,'');
  RunCase('stopped service',True,True,True,0,0,0,0,0,'Repair');
  RunCase('repair on reboot',True,False,False,0,3010,0,12,1,'RepairOnBoot');
  RunCase('reuse USBip',False,True,True,0,0,0,0,0,'Install');
  RunCase('repair driver',False,True,False,0,0,0,0,1,'Install');
  RunCase('repair CLI',False,False,True,0,0,0,0,1,'Install');
  RunCase('USBip failed',False,False,False,0,5,0,21,1,'');
  RunCase('service failed',False,True,True,0,0,1,1,0,'Install');
  RunCase('repair failed',True,True,True,0,0,1,1,0,'Repair');
  Incomplete := True;
  RunCase('USBip files still missing',False,False,True,0,0,0,21,1,'');
  Incomplete := False; Race := True;
  RunCase('service appeared',False,True,True,0,0,0,25,0,'');
  RunCase('service disappeared',True,True,True,0,0,0,25,0,'');
end;

function GetCustomSetupExitCode(): Integer;
begin Result := Failures; end;
