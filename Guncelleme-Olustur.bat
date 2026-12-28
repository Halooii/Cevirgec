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
    echo Inno Setup 6 bulunamadi.
    pause
    exit /b 1
)

echo [2/2] Cevirgec-Guncelleme.exe (~1.5 MB hizli guncelleme paketi) olusturuluyor...
"%ISCC%" "%~dp0installer\Cevirgec-Guncelleme.iss"
if errorlevel 1 (
    echo Guncelleme paketi olusturulamadi.
    pause
    exit /b 1
)

echo.
echo Hazir: Cevirgec-Guncelleme.exe
echo GitHub Releases sayfasina (https://github.com/Halooii/Cevirgec/releases) yukleyebilirsiniz.
exit /b 0
