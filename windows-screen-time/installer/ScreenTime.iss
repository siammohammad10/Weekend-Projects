; Installer for Windows Screen Time, built by CI with Inno Setup 6.
; It installs for the current user only, so it needs no administrator rights.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef OutDir
  #define OutDir "..\out"
#endif

[Setup]
AppId={{7C1B5E2A-4E7B-4B7E-9B1E-5C2D9A61F0A3}
AppName=Windows Screen Time
AppVersion={#AppVersion}
AppVerName=Windows Screen Time {#AppVersion}
AppPublisher=Mohammad Siam
AppPublisherURL=https://github.com/siammohammad10/Weekend-Projects/tree/main/windows-screen-time
DefaultDirName={localappdata}\Programs\Windows Screen Time
DefaultGroupName=Windows Screen Time
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WindowsScreenTime-{#AppVersion}-Setup
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\ScreenTime.exe
UninstallDisplayName=Windows Screen Time
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=force
RestartApplications=no

[Files]
Source: "{#OutDir}\ScreenTime.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#OutDir}\ScreenTime.Tracker.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\extension\*"; DestDir: "{app}\extension"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\Windows Screen Time"; Filename: "{app}\ScreenTime.exe"; Comment: "See your screen time"

[Registry]
; Start the tracker when you sign in. The app's settings can turn this off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WindowsScreenTime"; ValueData: """{app}\ScreenTime.Tracker.exe"""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\ScreenTime.Tracker.exe"; Flags: nowait runasoriginaluser
Filename: "{app}\ScreenTime.exe"; Description: "Open Windows Screen Time"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Registry]
; The browser extension starts the tracker to report sites. The tracker also writes these itself.
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\com.siammohammad10.screentime"; ValueType: string; ValueName: ""; ValueData: "{app}\com.siammohammad10.screentime.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\com.siammohammad10.screentime"; ValueType: string; ValueName: ""; ValueData: "{app}\com.siammohammad10.screentime.json"; Flags: uninsdeletekey

[UninstallDelete]
Type: files; Name: "{app}\com.siammohammad10.screentime.json"

[UninstallRun]
Filename: "{app}\ScreenTime.Tracker.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated; RunOnceId: "QuitTracker"
Filename: "{sys}\timeout.exe"; Parameters: "/t 2 /nobreak"; Flags: runhidden; RunOnceId: "WaitTracker"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM ScreenTime.Tracker.exe /F"; Flags: runhidden; RunOnceId: "StopTracker"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM ScreenTime.exe /F"; Flags: runhidden; RunOnceId: "StopDashboard"

[Code]
// Stop a running tracker before files are replaced during an update.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  // Let a running tracker save what it counted, then make sure it has stopped.
  if FileExists(ExpandConstant('{app}\ScreenTime.Tracker.exe')) then
  begin
    Exec(ExpandConstant('{app}\ScreenTime.Tracker.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM ScreenTime.Tracker.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM ScreenTime.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
