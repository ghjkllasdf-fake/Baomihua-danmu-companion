procedure RemoveOwnedStartupShortcut(Name, ApplicationRoot, Arguments: String);
var Target: String; Shell, Shortcut: Variant;
begin
  if not FileExists(Name) then Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Shortcut := Shell.CreateShortcut(Name);
    Target := ExpandFileName(Shortcut.TargetPath);
    if CompareText(Target, AddBackslash(ExpandFileName(ApplicationRoot)) + 'DanmuCompanion.exe') = 0 then
      if CompareText(Shortcut.Arguments, Arguments) = 0 then
      if not DeleteFile(Name) then Log('Startup shortcut could not be removed; close the process using it and remove it manually.');
  except
    Log('Startup shortcut could not be read; the application uninstall continues.');
  end;
end;

procedure RemoveStartupShortcut(ApplicationRoot: String);
begin
  RemoveOwnedStartupShortcut(ExpandConstant('{userstartup}\爆米花弹幕伴侣.lnk'), ApplicationRoot, '');
  RemoveOwnedStartupShortcut(ExpandConstant('{userstartup}\爆米花弹幕伴侣-随爆米花启动.lnk'), ApplicationRoot, '--watch-player');
end;
