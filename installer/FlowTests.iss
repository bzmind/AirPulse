[Setup]
AppName=AirPulse installer checks
AppVersion=1
PrivilegesRequired=lowest
CreateAppDir=no
Uninstallable=no
OutputDir=..\.build\setup
OutputBaseFilename=FlowTests

[Code]
var Existing, Cli, Driver, FailStart: Boolean;
    Adapter, UsbResult, Calls, Failures: Integer;
    LastAction: String;
function ServiceExists(): Boolean;
begin Result := Existing; end;
function CheckRadio(): Integer;
begin Result := Adapter; end;
function HasUsbCli(): Boolean;
begin Result := Cli; end;
function HasUsbDriver(): Boolean;
begin Result := Driver; end;
function InstallUsb(): Integer;
begin
  Calls := Calls + 1;
  Cli := True; Driver := True;
  Result := UsbResult;
end;
function ServiceAction(Action: String): Boolean;
begin LastAction := Action; Result := not FailStart; end;

#include "Flow.iss"

procedure RunCase(Name: String; Present, HaveCli, HaveDriver, Fail: Boolean;
   Check, Usb, Expected, Count: Integer; Mode: String);
var Actual: Integer;
begin
  Existing := Present; Cli := HaveCli; Driver := HaveDriver; FailStart := Fail;
  Adapter := Check; UsbResult := Usb; Calls := 0; LastAction := '';
  Actual := ConfigureBluetooth();
  if (Actual <> Expected) or (Calls <> Count) or (LastAction <> Mode) then begin
    Failures := Failures + 1; Log('FAILED ' + Name);
  end else Log('PASS ' + Name);
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  if Step <> ssPostInstall then exit;
  RunCase('clean',False,False,False,False,0,0,0,1,'Install');
  RunCase('deferred start',False,False,False,False,0,3010,12,1,'OnBoot');
  RunCase('unsupported adapter',False,False,False,False,20,0,20,0,'');
  RunCase('no adapter',False,False,False,False,22,0,20,0,'');
  RunCase('service already exists',True,False,False,False,0,0,10,0,'');
  RunCase('reuse USBip',False,True,True,False,0,0,0,0,'Install');
  RunCase('incomplete driver',False,True,False,False,0,0,21,0,'');
  RunCase('missing CLI',False,False,True,False,0,0,21,0,'');
  RunCase('USBip failed',False,False,False,False,0,5,10,1,'');
  RunCase('service failed',False,True,True,True,0,0,10,0,'Install');
end;

function GetCustomSetupExitCode(): Integer;
begin Result := Failures; end;
