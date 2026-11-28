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
Source: "{#VoiceFolder}\ggml-base.bin"; DestDir: "{code:VoiceDirectory}"; Flags: ignoreversion
Source: "{#VoiceFolder}\vosk-model-small-ru-0.22\*"; DestDir: "{code:VoiceDirectory}\vosk-model-small-ru-0.22"; Flags: ignoreversion recursesubdirs createallsubdirs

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

var
  VoicePage: TInputDirWizardPage;
  AuraProgress: TSetupForm;
  AuraBar: TNewProgressBar;
  AuraPercent: TNewStaticText;

function VoiceDirectory(Param: String): String;
begin
  Result := VoicePage.Values[0];
  if Result = '' then Result := AddBackslash(WizardDirValue) + 'Голос';
end;

procedure InitializeWizard;
begin
  VoicePage := CreateInputDirPage(wpSelectDir, 'Модели распознавания речи',
    'Выберите папку для голосовых моделей',
    'По умолчанию модели устанавливаются в подпапку «Голос» рядом с Аурой.',
    False, '');
  VoicePage.Add('Папка голосовых моделей:');
  VoicePage.Values[0] := ExpandConstant('{param:VOICEDIR|}');
  if VoicePage.Values[0] = '' then VoicePage.Values[0] := GetPreviousData('VoiceDirectory', '');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = VoicePage.ID) and (VoicePage.Values[0] = '') then
    VoicePage.Values[0] := AddBackslash(WizardDirValue) + 'Голос';
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  if CompareText(VoiceDirectory(''), AddBackslash(WizardDirValue) + 'Голос') = 0 then
    SetPreviousData(PreviousDataKey, 'VoiceDirectory', '')
  else
    SetPreviousData(PreviousDataKey, 'VoiceDirectory', VoiceDirectory(''));
end;

procedure ShowAuraProgress;
var
  Heading, Details: TNewStaticText;
begin
  AuraProgress := CreateCustomForm(ScaleX(450), ScaleY(176), True, False);
  AuraProgress.Caption := 'Обновление Ауры';
  AuraProgress.Color := $00201B2C;
  AuraProgress.BorderStyle := bsDialog;
  AuraProgress.Position := poScreenCenter;

  Heading := TNewStaticText.Create(AuraProgress);
  Heading.Parent := AuraProgress;
  Heading.SetBounds(ScaleX(22), ScaleY(17), ScaleX(400), ScaleY(32));
  Heading.Font.Name := 'Segoe UI';
  Heading.Font.Size := 18;
  Heading.Font.Color := $00EFE7FF;
  Heading.Caption := 'Аура {#Version}';

  Details := TNewStaticText.Create(AuraProgress);
  Details.Parent := AuraProgress;
  Details.SetBounds(ScaleX(23), ScaleY(57), ScaleX(399), ScaleY(22));
  Details.Font.Name := 'Segoe UI';
  Details.Font.Color := $00E3D6F6;
  Details.Caption := 'Устанавливаем обновление. Настройки сохранятся.';

  AuraBar := TNewProgressBar.Create(AuraProgress);
  AuraBar.Parent := AuraProgress;
  AuraBar.SetBounds(ScaleX(23), ScaleY(92), ScaleX(400), ScaleY(18));
  AuraBar.Max := 100;
  AuraPercent := TNewStaticText.Create(AuraProgress);
  AuraPercent.Parent := AuraProgress;
  AuraPercent.SetBounds(ScaleX(23), ScaleY(122), ScaleX(400), ScaleY(20));
  AuraPercent.Font.Name := 'Segoe UI';
  AuraPercent.Font.Color := $00EFE7FF;
  AuraPercent.Caption := '0%';
  AuraProgress.Show;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var VoicePath: TArrayOfString;
begin
  if CurStep = ssPostInstall then
  begin
    SetArrayLength(VoicePath, 1);
    VoicePath[0] := VoiceDirectory('');
    if not SaveStringsToUTF8File(ExpandConstant('{app}\voice-folder.txt'), VoicePath, False) then
      RaiseException('Не удалось сохранить путь к голосовым моделям.');
  end;
  if not RestartAfterUpdate then exit;
  if CurStep = ssInstall then ShowAuraProgress;
  if (CurStep = ssPostInstall) and Assigned(AuraProgress) then AuraProgress.Hide;
end;

procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
begin
  if not Assigned(AuraProgress) or (MaxProgress <= 0) then exit;
  AuraBar.Position := (Int64(CurProgress) * 100) div MaxProgress;
  AuraPercent.Caption := IntToStr(AuraBar.Position) + '%';
end;
