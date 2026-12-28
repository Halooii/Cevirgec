@echo off
chcp 65001 >nul
setlocal
echo ====================================================================
echo   Cevirgec - Tam Temizleme ve Kaldirma Araci
echo ====================================================================
echo.
echo Bu arac bilgisayara kurulmus TUM Cevirgec kalintilarini temizler:
echo   - Calisan Cevirgec uygulamasini kapatir
echo   - Kurulu program klasorunu (%LOCALAPPDATA%\Programs\Cevirgec)
echo     icindeki logolar (logo.ico, balon.png) dahil tamamen siler
echo   - Ayarlari, loglari, eklenen fontlari (%APPDATA%\Cevirgec) siler
echo   - Gecici dosyalari (%TEMP%\cevirgec_*) siler
echo   - Masaustu, Baslat Menusu, Gonder (SendTo) ve Baslangic kisayollarini siler
echo   - Windows Program Ekle/Kaldir ve Kayit Defteri kayitlarini siler
echo.
echo NOT: Sizin kaynak/kurulum arsivlerinize ve donusturdugunuz dosyalara DOKUNULMAZ.
echo.
set /p ONAY="Tum kurulu Cevirgec kalintilari silinsin mi? [E/H]: "
if /i not "%ONAY%"=="E" (
    echo Iptal edildi.
    pause
    exit /b 0
)

echo.
echo [1/6] Calisan Cevirgec kapatiliyor...
taskkill /IM Cevirgec.exe /T /F >nul 2>&1

echo [2/6] Kisayollar siliniyor...
del /f /q "%USERPROFILE%\Desktop\Cevirgec.lnk" >nul 2>&1
del /f /q "%USERPROFILE%\Desktop\Çevirgeç.lnk" >nul 2>&1
del /f /q "%PUBLIC%\Desktop\Cevirgec.lnk" >nul 2>&1
del /f /q "%PUBLIC%\Desktop\Çevirgeç.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\SendTo\Cevirgec.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\SendTo\Çevirgeç.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Cevirgec.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Çevirgeç.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Cevirgec.lnk" >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Çevirgeç.lnk" >nul 2>&1
if exist "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Cevirgec" rmdir /s /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Cevirgec" >nul 2>&1

echo [3/6] Kurulu uygulama klasorleri ve logolar siliniyor...
if exist "%LOCALAPPDATA%\Programs\Cevirgec" rmdir /s /q "%LOCALAPPDATA%\Programs\Cevirgec" >nul 2>&1

echo [4/6] Ayarlar, fontlar ve gunlukler siliniyor...
if exist "%APPDATA%\Cevirgec" rmdir /s /q "%APPDATA%\Cevirgec" >nul 2>&1
if exist "%LOCALAPPDATA%\Cevirgec" rmdir /s /q "%LOCALAPPDATA%\Cevirgec" >nul 2>&1

echo [5/6] Gecici dosyalar temizleniyor...
del /f /q "%TEMP%\cevirgec_*" >nul 2>&1
for /d %%D in ("%TEMP%\cevirgec_*") do rmdir /s /q "%%D" >nul 2>&1

echo [6/6] Kayit Defteri kayitlari siliniyor...
reg delete "HKCU\Software\Cevirgec" /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Cevirgec" /f >nul 2>&1

echo.
set /p ARAC_SIL="ImageMagick, FFmpeg, Python 3.12 ve rembg de kaldirilsin mi? (Baska programlar kullaniyorsa H deyin) [E/H]: "
if /i "%ARAC_SIL%"=="E" (
    echo Ucuncu taraf araclar kaldiriliyor...
    if exist "%LOCALAPPDATA%\Programs\Python\Python312\python.exe" (
        "%LOCALAPPDATA%\Programs\Python\Python312\python.exe" -m pip uninstall -y rembg
    )
    if exist "%USERPROFILE%\.u2net" rmdir /s /q "%USERPROFILE%\.u2net" >nul 2>&1
    winget uninstall -e --id Python.Python.3.12 --silent >nul 2>&1
    if exist "%LOCALAPPDATA%\Programs\Python\Python312" rmdir /s /q "%LOCALAPPDATA%\Programs\Python\Python312" >nul 2>&1
    winget uninstall -e --id ImageMagick.ImageMagick --silent >nul 2>&1
    winget uninstall -e --id Gyan.FFmpeg --silent >nul 2>&1
)

echo.
echo ====================================================================
echo   Temizlik tamamlandi. Bilgisayarda Cevirgec kalintisi kalmadi.
echo   Umarim Cevirgec ihtiyacinizi gidermistir, kullandiginiz icin tesekkur ederim. C.
echo ====================================================================
pause
exit /b 0
