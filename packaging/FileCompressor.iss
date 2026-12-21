#ifndef PayloadDir
  #error PayloadDir must point to a staged build.
#endif
#ifndef ProductVersion
  #error ProductVersion must match the application.
#endif
#ifndef TargetArch
  #error TargetArch must match the staged binaries.
#endif

[Setup]
AppId=nevvaura.FileCompressor
AppMutex=Local\nevvaura.FileCompressor.Running
AppName=FileCompressor
AppVersion={#ProductVersion}
VersionInfoVersion={#ProductVersion}.0
AppPublisher=nevvaura
AppPublisherURL=https://github.com/nevvaura/FileCompressor
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=yes
UsePreviousLanguage=no
DefaultDirName={code:InstallationDirectory}
ExtraDiskSpaceRequired={#ExternalBytes}
DisableDirPage=auto
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
MinVersion=10.0.22000
UseSetupLdr=x64
#if TargetArch == "x64"
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
#elif TargetArch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
  #error Unsupported Windows architecture.
#endif
SetupIconFile=Assets\App.ico
UninstallDisplayIcon={app}\FileCompressor.exe
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
WizardStyle=modern dynamic windows11
WizardSmallImageFile=Assets\Logo.png
WizardSmallImageFileDynamicDark=Assets\Logo.png
Compression=lzma2/max
SolidCompression=yes
OutputBaseFilename=FileCompressor-{#ProductVersion}-win-{#TargetArch}-setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Messages]
english.SetupWindowTitle=FileCompressor Setup
russian.SetupWindowTitle=РЈСЃС‚Р°РЅРѕРІРєР° FileCompressor
english.FinishedHeadingLabel=Installation complete
russian.FinishedHeadingLabel=РЈСЃС‚Р°РЅРѕРІРєР° Р·Р°РІРµСЂС€РµРЅР°
english.FinishedLabelNoIcons=FileCompressor is available in the Start menu.
russian.FinishedLabelNoIcons=FileCompressor РґРѕСЃС‚СѓРїРµРЅ РІ РјРµРЅСЋ В«РџСѓСЃРєВ».
english.SelectDirDesc=Choose where to install the application.
russian.SelectDirDesc=Р’С‹Р±РµСЂРёС‚Рµ РїР°РїРєСѓ РґР»СЏ СѓСЃС‚Р°РЅРѕРІРєРё.
english.SelectDirLabel3=Setup downloads FFmpeg and qpdf unless their archives are next to Setup.%n%nInstallation folder:
russian.SelectDirLabel3=РЈСЃС‚Р°РЅРѕРІС‰РёРє СЃРєР°С‡Р°РµС‚ FFmpeg Рё qpdf, РµСЃР»Рё РёС… Р°СЂС…РёРІРѕРІ РЅРµС‚ СЂСЏРґРѕРј СЃ РЅРёРј.%n%nРџР°РїРєР° СѓСЃС‚Р°РЅРѕРІРєРё:
english.SelectDirBrowseLabel=
russian.SelectDirBrowseLabel=
english.InstallingLabel=
russian.InstallingLabel=
english.ExitSetupMessage=Exit Setup?
russian.ExitSetupMessage=РџСЂРµСЂРІР°С‚СЊ СѓСЃС‚Р°РЅРѕРІРєСѓ?

[CustomMessages]
english.WindowsRequired=FileCompressor requires Windows 11.
russian.WindowsRequired=Р”Р»СЏ FileCompressor С‚СЂРµР±СѓРµС‚СЃСЏ Windows 11.
english.Registering=Registering Explorer commandsвЂ¦
russian.Registering=Р РµРіРёСЃС‚СЂР°С†РёСЏ РєРѕРјР°РЅРґ РџСЂРѕРІРѕРґРЅРёРєР°вЂ¦
english.RegistrationFailed=Windows could not register the FileCompressor commands. See the Setup log for details.
russian.RegistrationFailed=Windows РЅРµ СѓРґР°Р»РѕСЃСЊ Р·Р°СЂРµРіРёСЃС‚СЂРёСЂРѕРІР°С‚СЊ РєРѕРјР°РЅРґС‹ FileCompressor. РџРѕРґСЂРѕР±РЅРѕСЃС‚Рё РµСЃС‚СЊ РІ Р¶СѓСЂРЅР°Р»Рµ СѓСЃС‚Р°РЅРѕРІРєРё.
english.Incomplete=Installation incomplete
russian.Incomplete=РЈСЃС‚Р°РЅРѕРІРєР° РЅРµ Р·Р°РІРµСЂС€РµРЅР°
english.UnregistrationFailed=Windows could not remove the FileCompressor commands. Close Explorer windows and try again.
russian.UnregistrationFailed=Windows РЅРµ СѓРґР°Р»РѕСЃСЊ СѓРґР°Р»РёС‚СЊ РєРѕРјР°РЅРґС‹ FileCompressor. Р—Р°РєСЂРѕР№С‚Рµ РѕРєРЅР° РџСЂРѕРІРѕРґРЅРёРєР° Рё РїРѕРІС‚РѕСЂРёС‚Рµ РїРѕРїС‹С‚РєСѓ.
english.KeepLocation=An existing installation was found. Use its folder to update FileCompressor:%n%n%1
russian.KeepLocation=Р”Р»СЏ РѕР±РЅРѕРІР»РµРЅРёСЏ FileCompressor РёСЃРїРѕР»СЊР·СѓР№С‚Рµ РїР°РїРєСѓ С‚РµРєСѓС‰РµР№ СѓСЃС‚Р°РЅРѕРІРєРё:%n%n%1
english.PreparingTools=Checking FFmpeg and qpdfвЂ¦
russian.PreparingTools=РџСЂРѕРІРµСЂРєР° FFmpeg Рё qpdfвЂ¦
english.Fetching=Downloading and verifying %1вЂ¦
russian.Fetching=Р—Р°РіСЂСѓР·РєР° Рё РїСЂРѕРІРµСЂРєР° %1вЂ¦
english.ToolsFailed=Could not prepare FFmpeg or qpdf. Check your connection or place the correct archives next to Setup. See the Setup log for details.
russian.ToolsFailed=РќРµ СѓРґР°Р»РѕСЃСЊ РїРѕРґРіРѕС‚РѕРІРёС‚СЊ FFmpeg РёР»Рё qpdf. РџСЂРѕРІРµСЂСЊС‚Рµ РїРѕРґРєР»СЋС‡РµРЅРёРµ Рє СЃРµС‚Рё РёР»Рё РїРѕРјРµСЃС‚РёС‚Рµ РїРѕРґС…РѕРґСЏС‰РёРµ Р°СЂС…РёРІС‹ СЂСЏРґРѕРј СЃ СѓСЃС‚Р°РЅРѕРІС‰РёРєРѕРј. РџРѕРґСЂРѕР±РЅРѕСЃС‚Рё РµСЃС‚СЊ РІ Р¶СѓСЂРЅР°Р»Рµ СѓСЃС‚Р°РЅРѕРІРєРё.

[Files]
Source: "InstallTools.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "dependencies.json"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#PayloadDir}\licenses\payload.sha256.json"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#PayloadDir}\tools\7zip\7z.exe"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#PayloadDir}\FileCompressor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\FileCompressor.Shell.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\tools\7zip\7z.exe"; DestDir: "{app}\tools\7zip"; Flags: ignoreversion
Source: "{tmp}\ffmpeg\*"; DestDir: "{app}\tools\ffmpeg"; Flags: external ignoreversion
Source: "{tmp}\qpdf\*"; DestDir: "{app}\tools\qpdf"; Flags: external ignoreversion
Source: "{#PayloadDir}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "{#PayloadDir}\integration\*"; DestDir: "{app}\integration"; Excludes: "Register.ps1"; Flags: ignoreversion recursesubdirs
Source: "{#PayloadDir}\integration\Register.ps1"; DestDir: "{app}\integration"; Flags: ignoreversion; AfterInstall: RegisterCommands
Source: "LegacyWorker.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "LegacyPayload.sha256.json"; DestDir: "{tmp}"; Flags: dontcopy

[Dirs]
Name: "{app}"
Name: "{app}\tools"
Name: "{app}\licenses"

[Icons]
Name: "{userprograms}\FileCompressor"; Filename: "{app}\FileCompressor.exe"; WorkingDir: "{app}"

#if TargetArch == "x64"
; An older development AppId may have created these directories. Inno only
; records folders it created itself. Never remove nonempty folders.
[UninstallDelete]
Type: dirifempty; Name: "{app}\integration\identity\Assets"
Type: dirifempty; Name: "{app}\integration\identity"
Type: dirifempty; Name: "{app}\integration"
Type: dirifempty; Name: "{app}\tools\ffmpeg"
Type: dirifempty; Name: "{app}\tools\qpdf"
Type: dirifempty; Name: "{app}\tools\7zip"
Type: dirifempty; Name: "{app}\tools"
Type: dirifempty; Name: "{app}\licenses"
Type: dirifempty; Name: "{app}"
#endif

[Code]
const
  PolicyKey = 'Software\Microsoft\PowerShell\1\ShellIds\Microsoft.PowerShell';
  UninstallRoot = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\';
  CurrentKey = 'nevvaura.FileCompressor_is1';
  AppSuffix = '.FileCompressor_is1';
var
  ExistingPath: String;
  LegacyInstall: Boolean;
  RegistrationFailed: Boolean;
  ToolsPage: TOutputMarqueeProgressWizardPage;

function InitializeSetup: Boolean;
var
  Windows: TWindowsVersion;
begin
  GetWindowsVersionEx(Windows);
  Result := Windows.ProductType = VER_NT_WORKSTATION;
  if not Result then begin
    SuppressibleMsgBox(CustomMessage('WindowsRequired'), mbError, MB_OK, IDOK);
    Exit;
  end;
  RegQueryStringValue(HKCU, 'Software\FileCompressor', 'InstallPath', ExistingPath);
  LegacyInstall := (ExistingPath <> '') and RegKeyExists(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\FileCompressor');
end;

function InstallationDirectory(Param: String): String;
begin
  if ExistingPath <> '' then Result := ExistingPath
  else Result := ExpandConstant('{localappdata}\Programs\FileCompressor');
end;

procedure InitializeWizard;
begin
  WizardForm.FilenameLabel.Visible := False;
  ToolsPage := CreateOutputMarqueeProgressPage(SetupMessage(msgWizardPreparing), '');
end;

procedure ToolLog(const S: String; const Error, FirstLine: Boolean);
begin
  Log(S);
  if S = 'FETCH_FFMPEG' then
    ToolsPage.SetText(FmtMessage(CustomMessage('Fetching'), ['FFmpeg']), '')
  else if S = 'FETCH_QPDF' then
    ToolsPage.SetText(FmtMessage(CustomMessage('Fetching'), ['qpdf']), '');
end;

function PowerShellOptions: String;
var
  Policy: String;
begin
  Result := '-NoLogo -NoProfile -NonInteractive ';
  { Respect explicit policies. For an unconfigured Windows PowerShell host,
    scope RemoteSigned to the setup child process. Group Policy takes priority. }
  if (GetEnv('PSExecutionPolicyPreference') = '') and
     not RegQueryStringValue(HKCU64, PolicyKey, 'ExecutionPolicy', Policy) and
     not RegQueryStringValue(HKLM64, PolicyKey, 'ExecutionPolicy', Policy) then
    Result := Result + '-ExecutionPolicy RemoteSigned ';
  Result := Result + '-File ';
end;

function PrepareTools: Boolean;
var
  Status: Integer;
  Args, Shell: String;
begin
  ToolsPage.SetText(CustomMessage('PreparingTools'), '');
  ToolsPage.Show;
  try
    ToolsPage.Animate;
    ExtractTemporaryFile('InstallTools.ps1');
    ExtractTemporaryFile('dependencies.json');
    ExtractTemporaryFile('payload.sha256.json');
    ExtractTemporaryFile('7z.exe');
    Shell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
    Args := PowerShellOptions +
      AddQuotes(ExpandConstant('{tmp}\InstallTools.ps1')) +
      ' -InstallPath ' + AddQuotes(ExpandConstant('{app}')) +
      ' -SourceDir ' + AddQuotes(ExpandConstant('{src}\.')) + ' -Arch {#TargetArch}';
    Result := ExecAndLogOutput(Shell, Args, ExpandConstant('{tmp}'), SW_HIDE,
      ewWaitUntilTerminated, Status, @ToolLog) and (Status = 0);
  finally
    ToolsPage.Hide;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if (ExistingPath <> '') and
     (CompareText(RemoveBackslashUnlessRoot(ExpandConstant('{app}')), ExistingPath) <> 0) then
    Result := FmtMessage(CustomMessage('KeepLocation'), [ExistingPath]);
  if Result = '' then
    if not PrepareTools then Result := CustomMessage('ToolsFailed');
end;

function RunIntegration(const ScriptFile, Extra: String): Boolean;
var
  Status: Integer;
  Args, Shell: String;
begin
  Shell := ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe');
  Args := PowerShellOptions +
    AddQuotes(ScriptFile) + ' -InstallPath ' + AddQuotes(ExpandConstant('{app}')) + Extra;
  Result := ExecAndLogOutput(Shell, Args, ExpandConstant('{app}'), SW_HIDE,
    ewWaitUntilTerminated, Status, nil) and (Status = 0);
end;

procedure RegisterCommands;
var
  Lang: String;
begin
  if ActiveLanguage = 'russian' then Lang := 'ru' else Lang := 'en';
  WizardForm.StatusLabel.Caption := CustomMessage('Registering');
  RegistrationFailed := not RunIntegration(ExpandConstant('{app}\integration\Register.ps1'), ' -InitialLanguage ' + Lang);
  if RegistrationFailed then Log(CustomMessage('RegistrationFailed'));
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectDir then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
  if (CurPageID = wpFinished) and RegistrationFailed then begin
    WizardForm.FinishedHeadingLabel.Caption := CustomMessage('Incomplete');
    WizardForm.FinishedLabel.Caption := CustomMessage('RegistrationFailed');
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if RegistrationFailed then Result := 10;
end;

{ A changed AppId gives Inno a separate uninstall log. Retire the former
  development entry only if both installers own this exact installation. }
procedure RetirePreviousEntry;
var
  Names, Children: TArrayOfString;
  I: Integer;
  Key, Folder, Command, OldExe, NewExe, DuplicateLicense: String;
begin
  if ExistingPath = '' then Exit;
  OldExe := AddBackslash(ExistingPath) + 'unins000.exe';
  NewExe := ExpandConstant('{uninstallexe}');
  if (CompareText(NewExe, OldExe) = 0) or not FileExists(NewExe) or
     not RegKeyExists(HKCU, UninstallRoot + CurrentKey) or
     not RegGetSubkeyNames(HKCU, RemoveBackslash(UninstallRoot), Names) then Exit;
  for I := 0 to GetArrayLength(Names) - 1 do begin
    if (CompareText(Names[I], CurrentKey) = 0) or
       (CompareText(Copy(Names[I], Length(Names[I]) - Length(AppSuffix) + 1,
         Length(AppSuffix)), AppSuffix) <> 0) then Continue;
    Key := UninstallRoot + Names[I];
    if RegQueryStringValue(HKCU, Key, 'InstallLocation', Folder) and
       (CompareText(RemoveBackslashUnlessRoot(Folder), ExistingPath) = 0) and
       RegQueryStringValue(HKCU, Key, 'UninstallString', Command) and
       (CompareText(RemoveQuotes(Command), OldExe) = 0) and
       RegGetSubkeyNames(HKCU, Key, Children) and (GetArrayLength(Children) = 0) and
       RegDeleteKeyIncludingSubkeys(HKCU, Key) then begin
      Log('Retiring superseded development uninstaller');
      DeleteFile(OldExe);
      DeleteFile(ChangeFileExt(OldExe, '.dat'));
      DuplicateLicense := ExpandConstant('{app}\licenses\GCC-GPLv3.txt');
      if FileExists(DuplicateLicense) and
         (CompareText(GetSHA256OfFile(DuplicateLicense),
           '8ceb4b9ee5adedde47b31e975c1d90c73ad27b6b165a1dcd80c7c545eb65b903') = 0) then
        DeleteFile(DuplicateLicense);
      Exit;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  CleanupScript: String;
begin
  if CurStep <> ssPostInstall then Exit;
  if not RegistrationFailed then RetirePreviousEntry;
  if LegacyInstall and not RegistrationFailed then begin
    ExtractTemporaryFile('LegacyWorker.ps1');
    ExtractTemporaryFile('LegacyPayload.sha256.json');
    CleanupScript := ExpandConstant('{tmp}\LegacyWorker.ps1');
    if RunIntegration(CleanupScript, '') then
      RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FileCompressor');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usUninstall then Exit;
  if not RunIntegration(ExpandConstant('{app}\integration\Unregister.ps1'), '') then
    RaiseException(CustomMessage('UnregistrationFailed'));
end;
