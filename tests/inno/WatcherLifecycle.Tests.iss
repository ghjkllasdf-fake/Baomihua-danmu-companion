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
  ReportPath, Marker, Shortcut, Command: String;
  Shell, Link: Variant;
  Handle, MainHandle: LongWord;
  Attempt: Integer;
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
  MainHandle := CreateMutexW(0, 0, MainMutexName);
  CheckCase('main-running-blocks-stop', StopPlayerLaunchWatcher <> '');
  if MainHandle <> 0 then CloseHandle(MainHandle);
  CheckCase('no-watcher-stop-is-noop', StopPlayerLaunchWatcher = '');

  Marker := ExpandConstant('{tmp}\watcher-marker.txt');
  Shortcut := ExpandConstant(WatcherShortcutPath);
  Command := ExpandConstant('{sys}\cmd.exe');
  DeleteFile(Marker);
  DeleteFile(Shortcut);
  Shell := CreateOleObject('WScript.Shell');
  Link := Shell.CreateShortcut(Shortcut);
  Link.TargetPath := Command;
  Link.Arguments := '/c echo marker> "' + Marker + '"';
  Link.WorkingDirectory := ExpandConstant('{tmp}');
  Link.Save;
  WatcherWasRunning := True;
  WatcherRestarted := False;
  CheckCase('restart-launch', RestartPlayerLaunchWatcher);
  for Attempt := 1 to 25 do
  begin
    if FileExists(Marker) then Break;
    SleepMs(200);
  end;
  CheckCase('restart-marker', FileExists(Marker));
  WatcherWasRunning := False;
  DeleteFile(Shortcut);
  DeleteFile(Marker);
  SaveStringToFile(ReportPath, Results, False);
  Result := False;
end;
