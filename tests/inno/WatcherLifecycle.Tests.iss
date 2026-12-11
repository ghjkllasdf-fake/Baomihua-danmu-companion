[Setup]
AppId=DanmuWatcherLifecycleTests
AppName=Danmu watcher lifecycle tests
AppVersion=1.0
CreateAppDir=no
CreateUninstallRegKey=no
Uninstallable=no
PrivilegesRequired=lowest
OutputDir={#ReleaseDir}
OutputBaseFilename=WatcherLifecycle.Tests
Compression=none

[Code]
#define WatcherLifecycleTest
#include "..\..\installer\WatcherLifecycle.iss"

function CreateMutexW(lpMutexAttributes, bInitialOwner: LongWord; lpName: String): LongWord;
  external 'CreateMutexW@kernel32.dll stdcall';

var
  Results: String;

procedure CheckCase(Name: String; Passed: Boolean);
begin
  if Passed then Results := Results + Name + '=pass' + #13#10
  else Results := Results + Name + '=FAIL' + #13#10;
end;

function InitializeSetup: Boolean;
var
  ReportPath: String;
  Handle: LongWord;
begin
  ReportPath := ExpandConstant('{param:REPORT|}');
  if ReportPath = '' then RaiseException('Missing isolated report path.');
  Results := '';
  CheckCase('no-watcher-mutex', not PlayerLaunchMutexHeld);
  Handle := CreateMutexW(0, 0, WatcherMutexName);
  CheckCase('create-watcher-mutex', Handle <> 0);
  CheckCase('detect-watcher-mutex', PlayerLaunchMutexHeld);
  if Handle <> 0 then CloseHandle(Handle);
  CheckCase('released-watcher-mutex', not PlayerLaunchMutexHeld);
  SaveStringToFile(ReportPath, Results, False);
  Result := False;
end;
