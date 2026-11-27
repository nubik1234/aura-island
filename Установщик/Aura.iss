#define SourceFolder GetEnv("AURA_PUBLISH_DIR")
#define OutputFolder GetEnv("AURA_RELEASE_DIR")
#define Version GetEnv("AURA_RELEASE_VERSION")
#define VoiceFolder GetEnv("AURA_VOICE_DIR")

[Setup]
AppId={{A41E2C7B-C44F-4CD8-8FAA-1663201CC12D}
AppName=Aura
AppVersion={#Version}
AppPublisher=Aura
DefaultDirName={localappdata}\Programs\Aura
DefaultGroupName=Aura
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputFolder}
OutputBaseFilename=Aura-Setup-x64
SetupIconFile=..\src\Artwork\aura-desktop.ico
UninstallDisplayIcon={app}\Aura.exe
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
CloseApplicationsFilter=*.exe,*.dll
WizardStyle=modern

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#SourceFolder}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#VoiceFolder}\ggml-base.bin"; DestDir: "{app}\Голос"; Flags: ignoreversion
Source: "{#VoiceFolder}\vosk-model-small-ru-0.22\*"; DestDir: "{app}\Голос\vosk-model-small-ru-0.22"; Flags: ignoreversion recursesubdirs createallsubdirs

[INI]
Filename: "{app}\install.ini"; Section: "Aura"; Key: "Installed"; String: "1"; Flags: uninsdeletesection

[Icons]
Name: "{userprograms}\Aura"; Filename: "{app}\Aura.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Aura.exe"; Description: "Запустить Ауру"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Aura.exe"; Flags: nowait skipifnotsilent; Check: RestartAfterUpdate

[Code]
function RestartAfterUpdate: Boolean;
begin
  Result := ExpandConstant('{param:AURARESTART|0}') = '1';
end;
