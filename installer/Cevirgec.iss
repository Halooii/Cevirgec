; Çevirgeç v3.5 — Resmi Çevrimdışı Windows 10/11 Kurulum Betiği (Inno Setup 6.7+)
; Sıfır CMD penceresi, koyu tema uyumlu arayüz, lisans kabul ekranı, tüm araçlar dahil.

#define AppName "Çevirgeç"
#define AppVersion "3.6.0"
#define AppPublisher "Ç. (Bağımsız Geliştirici)"
#define AppExeName "Cevirgec.exe"

[Setup]
AppId={{8C9E5811-CE71-4A4B-9D82-C37186EC3500}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion} (Global Win10/11)
AppPublisher={#AppPublisher}
AppComments=Windows 10 ve 11 için yerel dosya dönüştürücü, birleştirici ve stüdyo
DefaultDirName={autopf}\Cevirgec
DefaultGroupName={#AppName}
AllowNoIcons=yes
PrivilegesRequired=admin
OutputDir=..
OutputBaseFilename=Cevirgec-Kurulum
SetupIconFile=..\logo.ico
UninstallDisplayIcon={app}\logo.ico
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/normal
SolidCompression=yes
LZMAUseSeparateProcess=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=yes
CloseApplicationsFilter=Cevirgec.exe
RestartApplications=no
AppMutex=Local\CevirgecTekKopya

; Çevirgeç Gece/Mint temasıyla uyumlu yerel koyu kurulum sihirbazı
WizardStyle=modern dark
WizardImageFile=wizard_sidebar.bmp,wizard_sidebar_200.bmp
WizardImageStretch=yes
WizardImageBackColor=#0E121E
WizardSmallImageFile=wizard_header.png,wizard_header_200.png
DisableProgramGroupPage=yes
ShowLanguageDialog=auto

; Sürüm Bilgisi (Windows Özellikler > Ayrıntılar)
VersionInfoVersion=3.6.0.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription=Çevirgeç v3.6.0 Çevrimdışı Kurulum Sihirbazı (FFmpeg, ImageMagick, qpdf, yt-dlp dahil)
VersionInfoProductName={#AppName}
VersionInfoProductVersion=3.6.0
VersionInfoCopyright=Copyright (c) 2026 Ç. - MIT Lisansı

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"; LicenseFile: "KURULUM-SOZLESMESI-TR.txt"
Name: "english"; MessagesFile: "compiler:Default.isl"; LicenseFile: "KURULUM-SOZLESMESI-EN.txt"

[Messages]
turkish.FinishedLabel=Kurulum programı [name] uygulamasını bilgisayarınıza kurmayı tamamladı. Uygulama, oluşturulan kısayollardan başlatılabilir.%n%nUmarım Çevirgeç ihtiyacınızı giderir. Ç.
turkish.FinishedLabelNoIcons=Kurulum programı [name] uygulamasını bilgisayarınıza kurmayı tamamladı.%n%nUmarım Çevirgeç ihtiyacınızı giderir. Ç.
turkish.UninstalledAll=%1 bilgisayarınızdan tamamen kaldırıldı.%n%nUmarım Çevirgeç ihtiyacınızı gidermiştir, kullandığınız için teşekkür ederim. Ç.
english.FinishedLabel=Setup has finished installing [name] on your computer. The application may be launched by selecting the installed shortcuts.%n%nHope Cevirgec meets your needs. C.
english.FinishedLabelNoIcons=Setup has finished installing [name] on your computer.%n%nHope Cevirgec meets your needs. C.
english.UninstalledAll=%1 was successfully removed from your computer.%n%nHope Cevirgec met your needs, thank you for using it. C.

[CustomMessages]
turkish.TaskDesktop=Masaüstünde Çevirgeç kısayolu oluştur
english.TaskDesktop=Create a Desktop shortcut for Cevirgec
turkish.TaskAutoStart=Windows açılışında arka planda otomatik başlat
english.TaskAutoStart=Start automatically in the background with Windows
turkish.TaskGroupShortcuts=Ek kısayollar ve başlangıç seçenekleri:
english.TaskGroupShortcuts=Additional shortcuts and startup options:
turkish.GuideShortcut=Kullanım ve Kaldırma Kılavuzu
english.GuideShortcut=User & Uninstall Guide
turkish.UninstallShortcut=Çevirgeç'i Kaldır
english.UninstallShortcut=Uninstall Cevirgec
turkish.LaunchApp=Çevirgeç uygulamasını şimdi başlat
english.LaunchApp=Launch Cevirgec now
turkish.RemoveAppDataPrompt=Kişisel ayarlarınız, özel logonuz ve günlük dosyalarınız (%APPDATA%\Cevirgec) da silinsin mi?%n%n(Dönüştürdüğünüz dosyalara dokunulmaz.)
english.RemoveAppDataPrompt=Do you also want to remove your personal settings, custom logo, and log files (%APPDATA%\Cevirgec)?%n%n(Your converted files will not be touched.)
turkish.UninstallFarewell=Çevirgeç bilgisayarınızdan tamamen kaldırıldı.%n%nUmarım Çevirgeç ihtiyacınızı gidermiştir, kullandığınız için teşekkür ederim. Ç.
english.UninstallFarewell=Cevirgec was completely removed from your computer.%n%nHope Cevirgec met your needs, thank you for using it. C.

[Tasks]
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; GroupDescription: "{cm:TaskGroupShortcuts}"
Name: "autostart"; Description: "{cm:TaskAutoStart}"; GroupDescription: "{cm:TaskGroupShortcuts}"

[Files]
Source: "..\Cevirgec.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\logo.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\balon.png"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LISANS.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\UCUNCU-TARAF-LISANSLARI.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\KILAVUZ (Kurulum - Kullanim - Kaldirma).txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "KURULUM-SOZLESMESI-TR.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "KURULUM-SOZLESMESI-EN.txt"; DestDir: "{app}"; Flags: ignoreversion
; Tüm çevrimdışı araçlar (FFmpeg, ImageMagick, qpdf, yt-dlp) — sıfır indirme, sıfır CMD
Source: "..\tools\*"; DestDir: "{app}\tools"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\logo.ico"
Name: "{autoprograms}\{#AppName}\{cm:GuideShortcut}"; Filename: "{app}\KILAVUZ (Kurulum - Kullanim - Kaldirma).txt"; WorkingDir: "{app}"
Name: "{autoprograms}\{#AppName}\{cm:UninstallShortcut}"; Filename: "{uninstallexe}"; IconFilename: "{app}\logo.ico"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\logo.ico"; Tasks: desktopicon
Name: "{userstartup}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Parameters: "-arkaplan"; WorkingDir: "{app}"; IconFilename: "{app}\logo.ico"; Tasks: autostart

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallDelete]
Type: filesandordirs; Name: "{app}\tools"
Type: dirifempty; Name: "{app}"

[Code]
const
  WM_SETICON = $0080;
  ICON_SMALL = 0;
  ICON_BIG = 1;
  IMAGE_ICON = 1;
  LR_DEFAULTSIZE = $0040;
  SM_CXSMICON = 49;
  SM_CYSMICON = 50;

function GetModuleHandleW(lpModuleName: Integer): THandle;
  external 'GetModuleHandleW@kernel32.dll stdcall';
function LoadImageW(hInst: THandle; lpszName: string; uType: UINT; cxDesired, cyDesired: Integer; fuLoad: UINT): THandle;
  external 'LoadImageW@user32.dll stdcall';
function GetSystemMetrics(nIndex: Integer): Integer;
  external 'GetSystemMetrics@user32.dll stdcall';

procedure ApplyAppIconToWindow(Wnd: HWND);
var
  hMod, hBig, hSmall: THandle;
  smW, smH: Integer;
begin
  if Wnd = 0 then Exit;
  hMod := GetModuleHandleW(0);
  hBig := LoadImageW(hMod, 'MAINICON', IMAGE_ICON, 0, 0, LR_DEFAULTSIZE);
  smW := GetSystemMetrics(SM_CXSMICON);
  smH := GetSystemMetrics(SM_CYSMICON);
  if smW <= 0 then smW := 16;
  if smH <= 0 then smH := 16;
  hSmall := LoadImageW(hMod, 'MAINICON', IMAGE_ICON, smW, smH, 0);
  if hBig <> 0 then SendMessage(Wnd, WM_SETICON, ICON_BIG, hBig);
  if hSmall <> 0 then SendMessage(Wnd, WM_SETICON, ICON_SMALL, hSmall);
end;

procedure InitializeWizard();
begin
  ApplyAppIconToWindow(WizardForm.Handle);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  ApplyAppIconToWindow(WizardForm.Handle);
end;

procedure InitializeUninstallProgressForm();
begin
  ApplyAppIconToWindow(UninstallProgressForm.Handle);
end;

function HasCmdParam(const ParamName: string): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), ParamName) = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function InitializeUninstall(): Boolean;
var
  WaitCount: Integer;
begin
  // Uygulama icindeki "Tamamen Kaldir" dugmesinden baslatildiysa Cevirgec.exe'nin kapanmasini bekle
  WaitCount := 0;
  while CheckForMutexes('Local\CevirgecTekKopya') and (WaitCount < 25) do
  begin
    Sleep(200);
    WaitCount := WaitCount + 1;
  end;
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDataDir, LocalCacheDir: string;
  PurgeData: Boolean;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    AppDataDir := ExpandConstant('{userappdata}\Cevirgec');
    LocalCacheDir := ExpandConstant('{localappdata}\Cevirgec');
    PurgeData := HasCmdParam('/PURGEDATA');

    if PurgeData then
    begin
      if DirExists(AppDataDir) then DelTree(AppDataDir, True, True, True);
      if DirExists(LocalCacheDir) then DelTree(LocalCacheDir, True, True, True);
      if not HasCmdParam('/VERYSILENT') then
        MsgBox(CustomMessage('UninstallFarewell'), mbInformation, MB_OK);
    end
    else if DirExists(AppDataDir) or DirExists(LocalCacheDir) then
    begin
      if not UninstallSilent then
      begin
        if MsgBox(CustomMessage('RemoveAppDataPrompt'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        begin
          if DirExists(AppDataDir) then DelTree(AppDataDir, True, True, True);
          if DirExists(LocalCacheDir) then DelTree(LocalCacheDir, True, True, True);
        end;
      end;
    end;
  end;
end;
