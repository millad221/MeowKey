; MeowKey installer (Inno Setup 7). Per-user install: no admin rights or UAC prompt needed.
; Build with:  ./build.ps1 -Installer

#define AppName "MeowKey"
#define AppVersion "1.6.0"
#define AppExe "MeowKey.exe"

[Setup]
AppId={{D6A61E14-8EE0-40F9-BE1C-98B682F8AED7}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
AppPublisherURL=https://github.com/millad221/MeowKey
AppSupportURL=https://github.com/millad221/MeowKey/issues
AppUpdatesURL=https://github.com/millad221/MeowKey/releases
AppCopyright=Copyright (C) 2026 MeowKey contributors. Free software under the GPL-3.0.
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppName}
VersionInfoDescription={#AppName} Setup
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
VersionInfoCopyright=Copyright (C) 2026 MeowKey contributors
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
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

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
es.DesktopIcon=Crear un acceso directo en el escritorio
es.Autostart=Iniciar MeowKey con Windows
es.Launch=Abrir MeowKey
es.SettingsLink=Ajustes de MeowKey
es.RemoveData=¿Eliminar también tus ajustes, estadísticas y gatos guardados?
fr.DesktopIcon=Créer un raccourci sur le bureau
fr.Autostart=Démarrer MeowKey avec Windows
fr.Launch=Lancer MeowKey
fr.SettingsLink=Réglages de MeowKey
fr.RemoveData=Supprimer aussi vos réglages, statistiques et chats enregistrés ?
de.DesktopIcon=Desktop-Verknüpfung erstellen
de.Autostart=MeowKey mit Windows starten
de.Launch=MeowKey starten
de.SettingsLink=MeowKey-Einstellungen
de.RemoveData=Auch Einstellungen, Statistik und gespeicherte Katzen entfernen?
pt.DesktopIcon=Criar um atalho na área de trabalho
pt.Autostart=Iniciar o MeowKey com o Windows
pt.Launch=Abrir o MeowKey
pt.SettingsLink=Configurações do MeowKey
pt.RemoveData=Remover também suas configurações, estatísticas e gatos salvos?
ru.DesktopIcon=Создать ярлык на рабочем столе
ru.Autostart=Запускать MeowKey вместе с Windows
ru.Launch=Запустить MeowKey
ru.SettingsLink=Настройки MeowKey
ru.RemoveData=Удалить также настройки, статистику и сохранённых котов?
tr.DesktopIcon=Masaüstü kısayolu oluştur
tr.Autostart=MeowKey'i Windows ile başlat
tr.Launch=MeowKey'i başlat
tr.SettingsLink=MeowKey ayarları
tr.RemoveData=Ayarlarınız, istatistikleriniz ve kayıtlı kedileriniz de silinsin mi?
ar.DesktopIcon=إنشاء اختصار على سطح المكتب
ar.Autostart=تشغيل MeowKey مع ويندوز
ar.Launch=تشغيل MeowKey
ar.SettingsLink=إعدادات MeowKey
ar.RemoveData=هل تريد أيضًا حذف إعداداتك وإحصاءاتك وقططك المحفوظة؟
zh.DesktopIcon=创建桌面快捷方式
zh.Autostart=开机时启动 MeowKey
zh.Launch=启动 MeowKey
zh.SettingsLink=MeowKey 设置
zh.RemoveData=同时删除你的设置、统计和已保存的猫咪吗？
ja.DesktopIcon=デスクトップにショートカットを作成
ja.Autostart=Windows と一緒に MeowKey を起動
ja.Launch=MeowKey を起動
ja.SettingsLink=MeowKey の設定
ja.RemoveData=設定・統計・保存したねこも削除しますか？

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
