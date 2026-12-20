; Inno Setup 6 script for SysLedger
; Produces SysLedger-v<AppVersion>-Setup-win-x64.exe
; Preserves user preferences (%LocalAppData%\ITDeviceReporting) and report archives across upgrades and uninstalls.

; The version is passed by build/publish.ps1 (/DMyAppVersion=...), which reads it from Directory.Build.props.
; There is intentionally no fallback here, so the installer can never be built with a stale version.
#ifndef MyAppVersion
  #error MyAppVersion is not defined. Build the installer through build/publish.ps1.
#endif

; The portable EXE to package. publish.ps1 passes /DPortableExe=<path> so CI can package an already signed EXE.
#ifndef PortableExe
  #define PortableExe "..\dist\win-x64\SysLedger.exe"
#endif

#define MyAppName "SysLedger"
#define MyAppDisplayName "SysLedger"
#define MyAppPublisher "Mustafa Gültekin"
#define MyAppURL "https://github.com/LordofWisdom/SysLedger"
#define MyAppExeName "SysLedger.exe"

[Setup]
AppId={{B9F6E2A1-4C7D-4E53-A19E-7F8D6C3A0920}
AppName={#MyAppDisplayName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppDisplayName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=SysLedger-v{#MyAppVersion}-Setup-win-x64
SetupIconFile=..\assets\icons\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppDisplayName} v{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; Request admin privileges only if the user explicitly selects system-wide installation
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppDisplayName}
VersionInfoDescription=Offline, read-only Windows 10/11 IT Device Inventory & Health Reporting Installer

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PortableExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\SECURITY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppDisplayName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppDisplayName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppDisplayName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

; User preferences (%LocalAppData%\ITDeviceReporting) and user report archives
; (%UserProfile%\Documents\IT Device Reporting\Reports) are intentionally NEVER deleted
; during upgrades or uninstallation to guarantee zero user data loss.

[InstallDelete]
; Legacy SysBrief (v0.9.0 - v0.9.2) shortcuts that would otherwise survive the rename and point to a removed SysBrief.exe
Type: files; Name: "{autodesktop}\SysBrief.lnk"
Type: filesandordirs; Name: "{autoprograms}\SysBrief"
Type: files; Name: "{app}\SysBrief.exe"

[Code]
// SysBrief v0.9.0 - v0.9.2 shared this AppId but installed "SysBrief.exe" into "{autopf}\SysBrief".
// Without migration, upgrading would reuse the old folder and leave a stale "SysBrief" Start Menu entry
// and Add/Remove Programs record. The legacy uninstaller never touches user preferences or report archives.
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B9F6E2A1-4C7D-4E53-A19E-7F8D6C3A0920}_is1';

function IsLegacySysBriefInstall(RootKey: Integer; var UninstallCmd: String): Boolean;
var
  DisplayName: String;
begin
  Result := False;
  UninstallCmd := '';
  if RegQueryStringValue(RootKey, UninstallKey, 'DisplayName', DisplayName) and
     (Pos('SYSBRIEF', Uppercase(DisplayName)) = 1) then
  begin
    if not RegQueryStringValue(RootKey, UninstallKey, 'QuietUninstallString', UninstallCmd) then
      RegQueryStringValue(RootKey, UninstallKey, 'UninstallString', UninstallCmd);
    Result := UninstallCmd <> '';
  end;
end;

function RemoveLegacySysBrief(RootKey: Integer): String;
var
  UninstallCmd, ExePath: String;
  ResultCode: Integer;
begin
  Result := '';
  if not IsLegacySysBriefInstall(RootKey, UninstallCmd) then
    exit;

  // UninstallString is a quoted path to unins000.exe; run it silently and wait.
  ExePath := RemoveQuotes(UninstallCmd);
  if Pos('" ', UninstallCmd) > 0 then
    ExePath := RemoveQuotes(Copy(UninstallCmd, 1, Pos('" ', UninstallCmd)));

  // Only ever launch a real Inno Setup uninstaller (unins*.exe) that exists on disk.
  if (Pos('UNINS', Uppercase(ExtractFileName(ExePath))) <> 1) or
     (Uppercase(ExtractFileExt(ExePath)) <> '.EXE') or not FileExists(ExePath) then
  begin
    Result := 'The previous SysBrief installation could not be removed automatically. Please uninstall "SysBrief" from Apps & Features and run this setup again.';
    exit;
  end;

  if not ShellExec('', ExePath, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := 'The previous SysBrief installation could not be removed automatically. Please uninstall "SysBrief" from Apps & Features and run this setup again.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  // Per-machine (HKLM) legacy installs: the key is admin-protected; the legacy uninstaller self-elevates if required.
  // Per-user (HKCU) legacy installs are only removed by a per-user setup: an elevated setup never executes a
  // command line read from the user-writable HKCU hive.
  Result := '';
  if not IsAdminInstallMode then
    Result := RemoveLegacySysBrief(HKEY_CURRENT_USER);
  if Result = '' then
    Result := RemoveLegacySysBrief(HKEY_LOCAL_MACHINE);
end;

procedure CurPageChanged(CurPageID: Integer);
var
  Dir: String;
begin
  // Never reuse a legacy "...\SysBrief" folder (picked up via UsePreviousAppDir) for the SysLedger install.
  if CurPageID = wpSelectDir then
  begin
    Dir := WizardForm.DirEdit.Text;
    if Uppercase(ExtractFileName(RemoveBackslashUnlessRoot(Dir))) = 'SYSBRIEF' then
      WizardForm.DirEdit.Text := AddBackslash(ExtractFileDir(RemoveBackslashUnlessRoot(Dir))) + '{#MyAppName}';
  end;
end;


procedure InitializeWizard;
var
  Dir: String;
begin
  // Silent installs skip wpSelectDir, so normalize the legacy folder up front as well.
  Dir := WizardForm.DirEdit.Text;
  if Uppercase(ExtractFileName(RemoveBackslashUnlessRoot(Dir))) = 'SYSBRIEF' then
    WizardForm.DirEdit.Text := AddBackslash(ExtractFileDir(RemoveBackslashUnlessRoot(Dir))) + '{#MyAppName}';
  if Uppercase(WizardForm.GroupEdit.Text) = 'SYSBRIEF' then
    WizardForm.GroupEdit.Text := '{#MyAppName}';
end;
