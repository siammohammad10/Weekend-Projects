; Installer for Hearth, built by CI with Inno Setup 6.
; It installs for the current user only, so it needs no administrator rights.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef OutDir
  #define OutDir "..\out"
#endif
; The extension's IDs in the Chrome Web Store and Edge Add-ons (from extension\store.json). CI passes them in.
#ifndef ChromeId
  #define ChromeId ""
#endif
#ifndef EdgeId
  #define EdgeId ""
#endif
#define HasStoreIds (ChromeId != "" || EdgeId != "")

[Setup]
AppId={{7C1B5E2A-4E7B-4B7E-9B1E-5C2D9A61F0A3}
AppName=Hearth
AppVersion={#AppVersion}
AppVerName=Hearth {#AppVersion}
AppPublisher=Mohammad Siam
AppPublisherURL=https://github.com/siammohammad10/Weekend-Projects/tree/main/hearth
DefaultDirName={localappdata}\Programs\Hearth
DefaultGroupName=Hearth
DisableProgramGroupPage=yes
DisableDirPage=yes
; Versions before 0.7 installed to "Windows Screen Time"; always use the new folder.
UsePreviousAppDir=no
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=Hearth-{#AppVersion}-Setup
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\Hearth.exe
UninstallDisplayName=Hearth
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=force
RestartApplications=no

#if HasStoreIds
[Tasks]
Name: "browserext"; Description: "Add the website extension to Chrome and Edge for everyone on this PC (asks for administrator permission once). Each browser then asks you to turn it on."
#endif

[Files]
Source: "{#OutDir}\Hearth.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#OutDir}\Hearth.Tracker.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\extension\*"; DestDir: "{app}\extension"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\Hearth"; Filename: "{app}\Hearth.exe"; Comment: "See your screen time"

[InstallDelete]
; What the app left behind when it was called Windows Screen Time.
Type: filesandordirs; Name: "{localappdata}\Programs\Windows Screen Time"
Type: files; Name: "{userprograms}\Windows Screen Time.lnk"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "WindowsScreenTime"; Flags: deletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\com.siammohammad10.screentime"; Flags: deletekey dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\com.siammohammad10.screentime"; Flags: deletekey dontcreatekey
; Start the tracker when you sign in. The app's settings can turn this off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Hearth"; ValueData: """{app}\Hearth.Tracker.exe"""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Hearth.Tracker.exe"; Flags: nowait runasoriginaluser
Filename: "{app}\Hearth.exe"; Description: "Open Hearth"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Registry]
; The browser extension starts the tracker to report sites. The tracker also writes these itself.
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\com.siammohammad10.hearth"; ValueType: string; ValueName: ""; ValueData: "{localappdata}\Hearth\com.siammohammad10.hearth.json"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\com.siammohammad10.hearth"; ValueType: string; ValueName: ""; ValueData: "{localappdata}\Hearth\com.siammohammad10.hearth.json"; Flags: uninsdeletekey
; Offer the extension from its store to each browser, for this user. The browser asks once before turning it on.
#if ChromeId != ""
Root: HKCU; Subkey: "Software\Google\Chrome\Extensions\{#ChromeId}"; ValueType: string; ValueName: "update_url"; ValueData: "https://clients2.google.com/service/update2/crx"; Flags: uninsdeletekey
#endif
#if EdgeId != ""
Root: HKCU; Subkey: "Software\Microsoft\Edge\Extensions\{#EdgeId}"; ValueType: string; ValueName: "update_url"; ValueData: "https://edge.microsoft.com/extensionwebstorebase/v1/crx"; Flags: uninsdeletekey
#endif

[UninstallRun]
Filename: "{app}\Hearth.Tracker.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated; RunOnceId: "QuitTracker"
Filename: "{sys}\timeout.exe"; Parameters: "/t 2 /nobreak"; Flags: runhidden; RunOnceId: "WaitTracker"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Hearth.Tracker.exe /F"; Flags: runhidden; RunOnceId: "StopTracker"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Hearth.exe /F"; Flags: runhidden; RunOnceId: "StopDashboard"

[Code]
#if HasStoreIds
// Chrome and Edge read store extensions to offer from this part of the registry, which needs administrator rights.
// The tracker also adds them for the current user without asking; this covers every user and is the documented place.
// The entries go in a .reg file that one elevated "reg import" applies, so Windows asks only once. Chrome and Edge
// read the 32-bit view of the key (Wow6432Node on 64-bit Windows), and /reg:32 writes there whichever reg.exe runs.
procedure ApplyMachineKeys(Add: Boolean);
var
  Reg, Path: String;
  Code: Integer;
begin
  // REGEDIT4 is the header for a plain (not UTF-16) .reg file, which is what SaveStringToFile writes.
  Reg := 'REGEDIT4' + #13#10 + #13#10;
#if ChromeId != ""
  if Add then
    Reg := Reg + '[HKEY_LOCAL_MACHINE\SOFTWARE\Google\Chrome\Extensions\{#ChromeId}]' + #13#10 + '"update_url"="https://clients2.google.com/service/update2/crx"' + #13#10 + #13#10
  else
    Reg := Reg + '[-HKEY_LOCAL_MACHINE\SOFTWARE\Google\Chrome\Extensions\{#ChromeId}]' + #13#10 + #13#10;
#endif
#if EdgeId != ""
  if Add then
    Reg := Reg + '[HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Edge\Extensions\{#EdgeId}]' + #13#10 + '"update_url"="https://edge.microsoft.com/extensionwebstorebase/v1/crx"' + #13#10 + #13#10
  else
    Reg := Reg + '[-HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Edge\Extensions\{#EdgeId}]' + #13#10 + #13#10;
#endif
  Path := ExpandConstant('{tmp}\hearth-browsers.reg');
  if not SaveStringToFile(Path, Reg, False) then
    Log('Could not write ' + Path)
  else if ShellExec('runas', ExpandConstant('{sys}\reg.exe'), 'import "' + Path + '" /reg:32', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Log('reg import finished with code ' + IntToStr(Code))
  else
    Log('reg import did not start: ' + SysErrorMessage(Code));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('browserext') then ApplyMachineKeys(True)
    else Log('Not adding the browser entries for everyone: the task is off');
  end;
end;

function HasMachineKeys(): Boolean;
begin
  Result := False;
#if ChromeId != ""
  Result := Result or RegKeyExists(HKLM32, 'SOFTWARE\Google\Chrome\Extensions\{#ChromeId}');
#endif
#if EdgeId != ""
  Result := Result or RegKeyExists(HKLM32, 'SOFTWARE\Microsoft\Edge\Extensions\{#EdgeId}');
#endif
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and HasMachineKeys() then ApplyMachineKeys(False);
end;
#endif

// Stop a running tracker before files are replaced during an update.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  // An open browser would start the tracker again for the extension while its file is being replaced.
  // Take the browsers' entries away for a moment; Setup writes them again below.
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Google\Chrome\NativeMessagingHosts\com.siammohammad10.hearth');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Edge\NativeMessagingHosts\com.siammohammad10.hearth');
  // Let a running tracker save what it counted, then make sure it has stopped.
  if FileExists(ExpandConstant('{app}\Hearth.Tracker.exe')) then
  begin
    Exec(ExpandConstant('{app}\Hearth.Tracker.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
  // Versions before 0.7 were called Windows Screen Time; let that tracker save and stop too.
  if FileExists(ExpandConstant('{localappdata}\Programs\Windows Screen Time\ScreenTime.Tracker.exe')) then
  begin
    Exec(ExpandConstant('{localappdata}\Programs\Windows Screen Time\ScreenTime.Tracker.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM ScreenTime.Tracker.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM ScreenTime.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Hearth.Tracker.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Hearth.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
