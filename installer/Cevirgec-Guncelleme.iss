; Çevirgeç — Hızlı Güncelleme Paketi (~1.5 MB) (Inno Setup 6.7+)
; Mevcut kurulumun üzerine (tools/ klasörünü tekrar indirmeden) yalnızca Cevirgec.exe,
; logo, lisans ve kılavuzu saniyeler içinde günceller; tüm kullanıcı ayarları korunur.

#define AppName "Çevirgeç"
#define AppVersion "3.6.0"
#define AppPublisher "Ç. (Bağımsız Geliştirici)"
#define AppExeName "Cevirgec.exe"

[Setup]
AppId={{8C9E5811-CE71-4A4B-9D82-C37186EC3500}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion} (Hızlı Güncelleme)
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\Cevirgec
DefaultGroupName={#AppName}
AllowNoIcons=yes
PrivilegesRequired=admin
OutputDir=..
OutputBaseFilename=Cevirgec-Guncelleme
SetupIconFile=..\logo.ico
UninstallDisplayIcon={app}\logo.ico
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/normal
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=yes
CloseApplicationsFilter=Cevirgec.exe
RestartApplications=no
AppMutex=Local\CevirgecTekKopya

WizardStyle=modern dark
WizardImageFile=wizard_sidebar.bmp,wizard_sidebar_200.bmp
WizardImageStretch=yes
WizardImageBackColor=#0E121E
WizardSmallImageFile=wizard_header.png,wizard_header_200.png
DisableProgramGroupPage=yes
DisableDirPage=auto
ShowLanguageDialog=auto

VersionInfoVersion=3.6.0.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription=Çevirgeç v3.6.0 Hızlı Güncelleme Paketi
VersionInfoProductName={#AppName}
VersionInfoProductVersion=3.6.0
VersionInfoCopyright=Copyright (c) 2026 Ç. - MIT Lisansı

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
turkish.FinishedLabel=[name] başarıyla güncellendi. Tüm ayarlarınız ve araçlarınız korundu.%n%nUmarım Çevirgeç ihtiyacınızı giderir. Ç.
turkish.FinishedLabelNoIcons=[name] başarıyla güncellendi. Tüm ayarlarınız ve araçlarınız korundu.%n%nUmarım Çevirgeç ihtiyacınızı giderir. Ç.
english.FinishedLabel=[name] has been updated successfully. All your settings and tools were preserved.%n%nHope Cevirgec meets your needs. C.
english.FinishedLabelNoIcons=[name] has been updated successfully. All your settings and tools were preserved.%n%nHope Cevirgec meets your needs. C.

[CustomMessages]
turkish.LaunchApp=Çevirgeç uygulamasını şimdi başlat
english.LaunchApp=Launch Cevirgec now

[Files]
Source: "..\Cevirgec.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\logo.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\balon.png"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LISANS.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\UCUNCU-TARAF-LISANSLARI.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\KILAVUZ (Kurulum - Kullanim - Kaldirma).txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "KURULUM-SOZLESMESI-TR.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "KURULUM-SOZLESMESI-EN.txt"; DestDir: "{app}"; Flags: ignoreversion

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall runasoriginaluser; Check: ShouldAutoLaunch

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

function InitializeSetup(): Boolean;
var
  WaitCount: Integer;
begin
  // Uygulama ici otomatik guncellemeden baslatildiysa Cevirgec.exe'nin kapanmasini bekle
  WaitCount := 0;
  while CheckForMutexes('Local\CevirgecTekKopya') and (WaitCount < 30) do
  begin
    Sleep(200);
    WaitCount := WaitCount + 1;
  end;
  Result := True;
end;

procedure InitializeWizard();
begin
  ApplyAppIconToWindow(WizardForm.Handle);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  ApplyAppIconToWindow(WizardForm.Handle);
end;

function ShouldAutoLaunch: Boolean;
var
  I: Integer;
begin
  Result := True;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), '/VERYSILENT') = 0 then
    begin
      Result := False;
      Exit;
    end;
  end;
end;
