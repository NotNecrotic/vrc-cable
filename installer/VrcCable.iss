; Builds the VRC Cable installer. See "Making the installer" in the README.
; Publish the app to publish\app first.

#define AppName "VRC Cable"
#define AppExe "VrcCable.exe"
#define PublishDir "..\publish\app"
#define VerMajor
#define VerMinor
#define VerPatch
#define VerBuild
#expr GetVersionComponents(PublishDir + "\" + AppExe, VerMajor, VerMinor, VerPatch, VerBuild)
#define AppVersion Str(VerMajor) + "." + Str(VerMinor) + "." + Str(VerPatch)

[Setup]
AppId={{6F1D8A52-3C4B-4E7A-9B1E-5C2D7A9F0B13}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installs for the current user, so no admin prompt is needed.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; Asks the user to close VRC Cable if it's running.
AppMutex=Local\VrcCable.SingleInstance
SetupIconFile=..\src\VrcCable\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\publish\installer
OutputBaseFilename=VrcCable-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\src\VrcCable\Assets\Fonts\OFL.txt"; DestDir: "{app}"; DestName: "NotoSans-License.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
