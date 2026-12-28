@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   Cevirgec v3.5 - Windows 10 / LTSC ve Windows 11 Kurulumu
echo ============================================================
echo.

call "%~dp0derle.bat"
if errorlevel 1 (
    echo Derleme basarisiz oldu.
    pause
    exit /b 1
)

set "INSTALL=%LOCALAPPDATA%\Programs\Cevirgec"
if not exist "%INSTALL%" mkdir "%INSTALL%"

echo [1/3] Uygulama dosyalari kopyalaniyor: %INSTALL%
taskkill /F /IM Cevirgec.exe >nul 2>&1
copy /Y "Cevirgec.exe" "%INSTALL%\" >nul
copy /Y "logo.ico" "%INSTALL%\" >nul
copy /Y "balon.png" "%INSTALL%\" >nul
copy /Y "Araclari-Kur.cmd" "%INSTALL%\" >nul
copy /Y "Tamamen-Kaldir.cmd" "%INSTALL%\" >nul
copy /Y "LISANS.txt" "%INSTALL%\" >nul
copy /Y "UCUNCU-TARAF-LISANSLARI.txt" "%INSTALL%\" >nul
copy /Y "KILAVUZ (Kurulum - Kullanim - Kaldirma).txt" "%INSTALL%\" >nul

echo [2/3] Araclar kontrol ediliyor (ImageMagick, FFmpeg, qpdf, yt-dlp)...
call "%INSTALL%\Araclari-Kur.cmd" /NOPAUSE
if errorlevel 1 (
    echo UYARI: Bazi araclar indirilemedi. Daha sonra Araclari-Kur.cmd dosyasini tekrar calistirabilirsiniz.
)

echo [3/3] Masaustu ve Baslat Menusu kisayollari olusturuluyor...
set "CEVIRGEC_INSTALL=%INSTALL%"
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$inst=$env:CEVIRGEC_INSTALL; $name=([char]0x00C7)+'evirge'+([char]0x00E7); $desc=$name+' v3.5 - Dosya D'+([char]0x00F6)+'n'+([char]0x00FC)+([char]0x015F)+'t'+([char]0x00FC)+'r'+([char]0x00FC)+'c'+([char]0x00FC); $w=New-Object -ComObject WScript.Shell; $d=$w.CreateShortcut([Environment]::GetFolderPath('Desktop')+'\'+$name+'.lnk'); $d.TargetPath=Join-Path $inst 'Cevirgec.exe'; $d.WorkingDirectory=$inst; $d.IconLocation=(Join-Path $inst 'logo.ico')+',0'; $d.Description=$desc; $d.Save(); $s=$w.CreateShortcut((Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs')+'\'+$name+'.lnk'); $s.TargetPath=Join-Path $inst 'Cevirgec.exe'; $s.WorkingDirectory=$inst; $s.IconLocation=(Join-Path $inst 'logo.ico')+',0'; $s.Description=$desc; $s.Save()"
if errorlevel 1 (
    echo UYARI: Kisayollar olusturulamadi.
)

echo.
echo Kurulum tamamlandi! Masaustundeki "Cevirgec" kisayolundan calistirabilirsiniz.
pause
exit /b 0
