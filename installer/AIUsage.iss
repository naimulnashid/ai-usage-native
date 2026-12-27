; The release's setup.exe: a per-user install of the published app, with no
; admin rights. Built by scripts\Package-Release.ps1, which passes the version
; and the publish folder:
;
;   ISCC.exe /DAppVersion=0.6.1 /DSourceDir=<publish folder> /O<out dir> installer\AIUsage.iss
;
; It installs where scripts\Install.ps1 does (%LOCALAPPDATA%\Programs\AI Usage),
; so either can replace the other: each removes the other's Installed apps
; entry. An update that fails or is cancelled puts the version installed before
; back, as the script's does. Like the script, it never touches the data folder
; (%LOCALAPPDATA%\AI Usage Native), and closes a running copy by the path it
; runs from, never by name.
;
; Keep this file ASCII: ISCC reads a BOM-less script as ANSI.

#ifndef AppVersion
  #error Pass /DAppVersion=<version>
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<publish folder>
#endif
; Test-Setup.ps1 builds a stand-in under another name, which shares nothing
; with the real app. Never pass these for a release.
#ifndef AppId
  #define AppId "AIUsage"
#endif
#ifndef AppName
  #define AppName "AI Usage"
#endif

[Setup]
; Never change AppId: it names the Installed apps entry (AIUsage_is1) that
; upgrades find and replace.
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Naimul Nashid
AppPublisherURL=https://github.com/naimulnashid/ai-usage-native
AppSupportURL=https://github.com/naimulnashid/ai-usage-native/issues
AppUpdatesURL=https://github.com/naimulnashid/ai-usage-native/releases/latest
VersionInfoVersion={#AppVersion}
VersionInfoDescription=AI Usage setup
PrivilegesRequired=lowest
; {autopf} is %LOCALAPPDATA%\Programs for a per-user install. Fixed, because
; start at login and scripts\Install.ps1 both expect the app there.
DefaultDirName={autopf}\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 version 2004: the app's TargetPlatformMinVersion.
MinVersion=10.0.19041
; PrepareToInstall closes the running copy itself; Restart Manager would ask
; the user to close a tray process that has no window to close.
CloseApplications=no
SetupIconFile=..\src\UsageApp\Assets\app.ico
UninstallDisplayIcon={app}\AIUsage.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
OutputBaseFilename={#AppId}-{#AppVersion}-win-x64-setup

[Tasks]
Name: desktopicon; Description: "Create a &desktop shortcut"; Flags: unchecked

[UninstallDelete]
; Inno removes only folders it created; after an upgrade from scripts\Install.ps1
; the folder predates it and would be left behind, empty.
Type: dirifempty; Name: "{app}"
; What an update that was cut off leaves beside it.
Type: filesandordirs; Name: "{app}.old"
Type: filesandordirs; Name: "{app}.new"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifdef FailMidway
; Not there when the setup runs, so it fails with the files above in place.
Source: "{src}\missing.txt"; DestDir: "{app}"; Flags: external
#endif

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\AIUsage.exe"; WorkingDir: "{app}"; Comment: "Claude Code and Codex usage, cost and runtime"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\AIUsage.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AIUsage.exe"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
const
  ScriptUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#AppId}';
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunValue = '{#AppName}';

var
  App, Old: String;
  MovedAside, WasRunning, Installed: Boolean;

{ Closes the copy running from this install, by its path: a copy from the zip
  or a demo run elsewhere keeps running. Says whether there was one. }
function CloseRunningCopy(): Boolean;
var
  Exe: String;
  ResultCode: Integer;
begin
  Exe := ExpandConstant('{app}\AIUsage.exe');
  StringChangeEx(Exe, '''', '''''', True);
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "$p = @(Get-Process AIUsage -ErrorAction SilentlyContinue | ' +
    'Where-Object { $_.Path -ieq ''' + Exe + ''' }); $p | ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit(5000) | Out-Null }; exit $p.Count"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode > 0);
end;

{ A program that has just ended, or a scanner, can hold a folder a moment longer. }
function MoveFolder(const Source, Dest: String): Boolean;
var
  Tries: Integer;
begin
  Result := RenameFile(Source, Dest);
  for Tries := 1 to 20 do begin
    if Result then Exit;
    Sleep(300);
    Result := RenameFile(Source, Dest);
  end;
end;

procedure StartAgain();
var
  ResultCode: Integer;
begin
  if WasRunning then
    Exec(App + '\AIUsage.exe', '--tray', App, SW_SHOWNORMAL, ewNoWait, ResultCode);
end;

{ The installed version is moved aside, not overwritten: the new one starts from
  an empty folder, and DeinitializeSetup puts the old one back if it fails. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  App := ExpandConstant('{app}');
  Old := App + '.old';
  WasRunning := CloseRunningCopy();
  if DirExists(Old) then begin
    { An update was cut off. Each installer writes one of these last, so without
      them the installed folder is half-made and the whole version is the old one. }
    if FileExists(App + '\unins000.dat') or FileExists(App + '\Uninstall.ps1') then
      DelTree(Old, True, True, True)
    else begin
      DelTree(App, True, True, True);
      MoveFolder(Old, App);
    end;
  end;
  if DirExists(App) then begin
    MovedAside := MoveFolder(App, Old);
    if not MovedAside then begin
      StartAgain();
      Result := 'A file in ' + App + ' is in use, so nothing was changed. Close what is using it and run this setup again.';
    end;
  end;
end;

{ Runs last, after Setup has removed what a failed or cancelled install copied. }
procedure DeinitializeSetup();
begin
  if MovedAside and not Installed then begin
    DelTree(App, True, True, True);
    if MoveFolder(Old, App) then StartAgain();
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  { A copy installed by scripts\Install.ps1 had an entry of its own; this
    install has replaced its files, so the entry would only uninstall ours. }
  if CurStep = ssPostInstall then begin
    Installed := True;
    if MovedAside then DelTree(Old, True, True, True);
    if RegKeyExists(HKCU, ScriptUninstallKey) then
      RegDeleteKeyIncludingSubkeys(HKCU, ScriptUninstallKey);
  end;
end;

function InitializeUninstall(): Boolean;
begin
  CloseRunningCopy();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  { Start at login is the app's own setting; remove it only when it points
    at this install. }
  if (CurUninstallStep = usPostUninstall) and RegQueryStringValue(HKCU, RunKey, RunValue, Command)
    and (Pos(Lowercase(ExpandConstant('{app}\AIUsage.exe')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKCU, RunKey, RunValue);
end;
