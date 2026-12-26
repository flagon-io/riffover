; Riffover installer (Inno Setup 6). Built by .github/workflows/dev-build.yml from the Godot export in
; build\Riffover; run by hand with:
;   iscc /DAppVersion=0.1.0 /DBuild=0 /DSourceDir=..\..\build\Riffover /DOutputDir=..\..\build tools\installer\riffover.iss
;
; Per-user install (no admin prompt) to %LOCALAPPDATA%\Programs\Riffover. The game updates itself by
; running a newer copy of this installer with /SILENT; the [Run] entry below starts it again
; afterwards. Songs, scores and settings live in %APPDATA%\Riffover and are left
; alone by installs, updates and uninstalls.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Build
  #define Build "0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\build\Riffover"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\build"
#endif

[Setup]
; Never change AppId: it's how updates find the existing install.
AppId={{F40AF209-916A-4835-B06B-FAD0635E835B}
AppName=Riffover
AppVersion={#AppVersion}-dev.{#Build}
AppVerName=Riffover pre-alpha build #{#Build}
AppPublisher=Flagon, Inc.
AppPublisherURL=https://www.riffover.com
AppSupportURL=https://github.com/flagon-io/riffover/issues
AppUpdatesURL=https://www.riffover.com/download
VersionInfoVersion={#AppVersion}.{#Build}
DefaultDirName={localappdata}\Programs\Riffover
DefaultGroupName=Riffover
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=RiffoverSetup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
InfoBeforeFile=dev-build-notice.txt
UninstallDisplayIcon={app}\Riffover.exe
SetupIconFile=..\..\game\icon.ico
UninstallDisplayName=Riffover (pre-alpha)
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; Updates replace the whole game folder, so files a newer build dropped don't linger.
Type: filesandordirs; Name: "{app}\data_Riffover_windows_x86_64"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; riffover:// links ("Open in Riffover" on www.riffover.com/explore) start the game with the link as
; its argument. Per-user, like the install. The game re-registers itself at startup if these go missing or
; point at another copy (game/src/Platform/UrlProtocol.cs); uninstalling removes them.
Root: HKCU; Subkey: "Software\Classes\riffover"; ValueType: string; ValueName: ""; ValueData: "URL:Riffover"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\riffover"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\riffover\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\Riffover.exe"",0"
Root: HKCU; Subkey: "Software\Classes\riffover\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\Riffover.exe"" ""%1"""

[Icons]
Name: "{group}\Riffover"; Filename: "{app}\Riffover.exe"
Name: "{group}\Uninstall Riffover"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Riffover"; Filename: "{app}\Riffover.exe"; Tasks: desktopicon

[Run]
; Interactive installs offer to launch; silent updates (from inside the game) always relaunch.
Filename: "{app}\Riffover.exe"; Description: "{cm:LaunchProgram,Riffover}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Riffover.exe"; StatusMsg: "Starting Riffover..."; Flags: nowait; Check: WizardSilent; AfterInstall: WaitForGame

[Code]
{ Updates: this window stays, saying Riffover is starting, until the game's own window is up. Windows scans the new build
  the first time it runs, which can take a while with nothing to see. }
procedure WaitForGame;
var
  Tries: Integer;
begin
  Tries := 0;
  while (FindWindowByWindowName('Riffover') = 0) and (Tries < 300) do
  begin
    Sleep(100);
    Tries := Tries + 1;
  end;
end;
