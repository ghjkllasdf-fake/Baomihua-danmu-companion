{ The "start with BaoMiHua" helper is a hidden DanmuCompanion.exe --watch-player
  process. It keeps its executable mapped, so Inno's DeleteFile fails with code 5
  when only the main companion was closed. Stop it before replacing files and
  restart it through the user's existing startup shortcut afterwards. }

#ifdef WatcherLifecycleTest
const
  WatcherMutexName = 'Local\InnoWatcherLifecycleTest';
  WatcherImageName = 'WatcherProbe.exe';
  WatcherShortcutPath = '{tmp}\watcher-test.lnk';
  WatcherExecutable = '{tmp}\WatcherProbe.exe';
  MainMutexName = 'Local\InnoWatcherLifecycleTest.Main';
#else
const
  WatcherMutexName = 'Local\BaomihuaDanmuCompanion.PlayerLaunch';
  WatcherImageName = 'DanmuCompanion.exe';
  WatcherShortcutPath = '{userstartup}\爆米花弹幕伴侣-随爆米花启动.lnk';
  WatcherExecutable = '{app}\DanmuCompanion.exe';
  MainMutexName = 'Local\BaomihuaDanmuCompanion';
#endif

const
  SYNCHRONIZE = $00100000;

function OpenMutexW(dwDesiredAccess, bInheritHandle: LongWord; lpName: String): LongWord;
  external 'OpenMutexW@kernel32.dll stdcall';
function CloseHandle(hObject: LongWord): LongWord;
  external 'CloseHandle@kernel32.dll stdcall';
procedure SleepMs(dwMilliseconds: LongWord);
  external 'Sleep@kernel32.dll stdcall';

var
  WatcherWasRunning: Boolean;
  WatcherRestarted: Boolean;

function PlayerLaunchMutexHeld: Boolean;
var
  Handle: LongWord;
begin
  Handle := OpenMutexW(SYNCHRONIZE, 0, WatcherMutexName);
  Result := Handle <> 0;
  if Result then CloseHandle(Handle);
end;

function CompanionNotRunning: Boolean;
var
  Handle: LongWord;
begin
  Handle := OpenMutexW(SYNCHRONIZE, 0, MainMutexName);
  Result := Handle = 0;
  if Handle <> 0 then CloseHandle(Handle);
end;

function StopPlayerLaunchWatcher: String;
var
  Attempt, ExitCode: Integer;
begin
  Result := '';
  if not CompanionNotRunning then
  begin
    WatcherWasRunning := False;
    Result := '检测到伴侣主程序仍在运行，更新未开始。请先从托盘退出伴侣，然后重试。';
    Exit;
  end;
  if not PlayerLaunchMutexHeld then Exit;
  WatcherWasRunning := True;
  Log('Stopping the player-launch watcher before replacing application files.');
  if not Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ' + WatcherImageName, '',
    SW_HIDE, ewWaitUntilTerminated, ExitCode) then
    Log('taskkill could not be started.')
  else
    Log('taskkill exit code: ' + IntToStr(ExitCode));
  for Attempt := 1 to 25 do
  begin
    if not PlayerLaunchMutexHeld then Break;
    SleepMs(200);
  end;
  if PlayerLaunchMutexHeld then
  begin
    WatcherWasRunning := False;
    Result := '无法停止后台守护进程，更新未开始。请在“任务管理器 → 详细信息”中结束命令行含 --watch-player 的 DanmuCompanion.exe，或先在伴侣“更多设置”中关闭“随爆米花自动启动”，然后重试。';
    Log('The player-launch watcher is still running after taskkill.');
  end;
end;

function RestartPlayerLaunchWatcher: Boolean;
var
  Shortcut: String;
  ExitCode, Attempt: Integer;
begin
  Result := False;
  if not WatcherWasRunning then Exit;
  if WatcherRestarted then begin Result := True; Exit; end;
  if PlayerLaunchMutexHeld then
  begin
    WatcherRestarted := True;
    Result := True;
    Exit;
  end;
  Shortcut := ExpandConstant(WatcherShortcutPath);
  if not FileExists(Shortcut) then
  begin
    WatcherWasRunning := False;
    Log('The player-launch startup shortcut is missing; the watcher cannot be restarted.');
    Exit;
  end;
  Result := ShellExec('open', Shortcut, '', '', SW_HIDE, ewNoWait, ExitCode);
  if Result then
  begin
    for Attempt := 1 to 15 do
    begin
      if PlayerLaunchMutexHeld then Break;
      SleepMs(200);
    end;
    if not PlayerLaunchMutexHeld then Log('The restarted watcher has not acquired its mutex yet.');
  end;
  WatcherRestarted := Result;
  if Result then Log('Restarted the player-launch watcher.')
  else Log('Could not restart the player-launch watcher.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then RestartPlayerLaunchWatcher;
end;

procedure DeinitializeSetup;
begin
  if WatcherWasRunning and not WatcherRestarted then RestartPlayerLaunchWatcher;
end;
