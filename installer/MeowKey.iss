; MeowKey installer (Inno Setup 7). Per-user install: no admin rights or UAC prompt needed.
; Build with:  ./build.ps1 -Installer

#define AppName "MeowKey"
#define AppVersion "1.1.0"
#define AppExe "MeowKey.exe"

[Setup]
AppId={{D6A61E14-8EE0-40F9-BE1C-98B682F8AED7}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=MeowKey-Setup
SetupIconFile=..\assets\meowkey.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
ShowLanguageDialog=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fa"; MessagesFile: "Persian.isl"

[CustomMessages]
fa.DesktopIcon=ساخت میانبر روی دسکتاپ
en.DesktopIcon=Create a desktop shortcut
fa.Autostart=اجرای گربه همراه ویندوز
en.Autostart=Start MeowKey with Windows
fa.Launch=اجرای میوکی
en.Launch=Launch MeowKey
fa.SettingsLink=تنظیمات میوکی
en.SettingsLink=MeowKey settings
fa.RemoveData=تنظیمات، آمار و گربه‌های ذخیره‌شده هم حذف شوند؟
en.RemoveData=Also remove your settings, stats and saved cats?

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "{cm:Autostart}"

[Files]
Source: "..\dist\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autoprograms}\{cm:SettingsLink}"; Filename: "{app}\{#AppExe}"; Parameters: "--settings"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Start with Windows (the app's own setting reads and writes the same value).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MeowKey"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: autostart
; Language chosen in the installer becomes the app's first-run language.
Root: HKCU; Subkey: "Software\MeowKey"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent
; An in-app update installs silently, then starts the cat again.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "KillMeowKey"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /F /TN MeowKey"; Flags: runhidden; RunOnceId: "DeleteTask"

[Code]
// Close a running cat before files are replaced.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{userappdata}\MeowKey'), True, True, True);
end;
