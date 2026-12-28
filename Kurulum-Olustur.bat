@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

echo [1/2] Cevirgec.exe derleniyor...
call "%~dp0derle.bat"
if errorlevel 1 (
    echo Derleme basarisiz oldu.
    pause
    exit /b 1
)

set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
    echo Inno Setup 6 bulunamadi. Kurmak icin: winget install -e --id JRSoftware.InnoSetup
    pause
    exit /b 1
)

echo [2/2] Cevirgec-Kurulum.exe (Cevrimdisi Kurulum Sihirbazi) paketleniyor...
"%ISCC%" "%~dp0installer\Cevirgec.iss"
if errorlevel 1 (
    echo Kurulum paketi olusturulamadi.
    pause
    exit /b 1
)

echo.
echo Hazir: Cevirgec-Kurulum.exe
exit /b 0
