#define MyAppName "iFate"
#define MyAppPublisher "ProjectX"
#define InstallerExeName "iFate.Installer.exe"

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

#ifndef MyAppVersionInfo
  #define MyAppVersionInfo "0.0.0.0"
#endif

#ifndef InstallerExePath
  #define InstallerExePath AddBackslash(SourcePath) + "bin\\Release\\net10.0-windows\\win-x64\\publish\\" + InstallerExeName
#endif

#ifndef OutputDir
  #define OutputDir AddBackslash(SourcePath) + "dist"
#endif

[Setup]
AppId={{E9F5AD26-449F-4D27-9E66-8A6EE9423E31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersionInfo}
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersionInfo}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
CreateAppDir=no
Uninstallable=no
CreateUninstallRegKey=no
OutputDir={#OutputDir}
OutputBaseFilename=iFate-Setup-{#MyAppVersion}
SetupLogging=yes
UsePreviousLanguage=no
CloseApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel2=This bootstrapper launches the embedded iFate installer, which detects XIVLauncher/Dalamud automatically and registers iFate as a dev plugin.

[Files]
Source: "{#InstallerExePath}"; Flags: dontcopy

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  Parameters: string;
  ResultCode: Integer;
begin
  if CurStep <> ssPostInstall then
    Exit;

  Parameters := '';
  if WizardSilent then
    Parameters := '--no-ui';

  ExtractTemporaryFile('{#InstallerExeName}');
  if not Exec(ExpandConstant('{tmp}\\{#InstallerExeName}'), Parameters, '', SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) then
  begin
    MsgBox('Failed to launch the embedded iFate installer.', mbCriticalError, MB_OK);
    Abort;
  end;

  if ResultCode <> 0 then
  begin
    MsgBox(Format('The embedded iFate installer exited with code %d.', [ResultCode]), mbCriticalError, MB_OK);
    Abort;
  end;
end;
