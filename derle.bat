@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework 4.x derleyicisi bulunamadi: %CSC%
    pause
    exit /b 1
)

echo Cevirgec.exe (Global Win10/11) derleniyor...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /utf8output ^
  /win32icon:"logo.ico" /win32manifest:"app.manifest" /out:"Cevirgec.exe" ^
  /resource:"logo.ico",logo.ico ^
  /resource:"balon.png",balon.png ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll ^
  /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll ^
  /r:System.Xml.dll /r:Microsoft.CSharp.dll /r:System.Runtime.WindowsRuntime.dll ^
  AssemblyInfo.cs NativeMethods.cs Localization.cs AppSettings.cs DarkTheme.cs ConversionEngine.cs PdfOcrEngine.cs OnboardingForm.cs BalloonForm.cs MergeForm.cs CropForm.cs MediaPptxDialog.cs AiImageChecker.cs SettingsForm.cs StudioForm.cs YouTubePanel.cs MainForm.cs Program.cs
if errorlevel 1 (
    echo Derleme basarisiz.
    exit /b 1
)

echo Hazir: Cevirgec.exe (Global Win10/11)
exit /b 0
