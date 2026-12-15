@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo FStrap derleme aracini hazirliyor...
echo.

where winget >nul 2>nul
if errorlevel 1 (
    echo HATA: winget bulunamadi. Windows App Installer'i kurup bu dosyayi yeniden calistirin.
    echo https://aka.ms/getwinget
    pause
    exit /b 1
)

dotnet --list-sdks 2>nul | findstr /r "^10\." >nul
if errorlevel 1 (
    echo .NET 10 SDK kuruluyor. Windows yonetici izni isteyebilir...
    winget install --id Microsoft.DotNet.SDK.10 --exact --accept-package-agreements --accept-source-agreements
    if errorlevel 1 (
        echo HATA: .NET 10 SDK kurulumu basarisiz oldu.
        pause
        exit /b 1
    )
)

set "ISCC="
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"

if not defined ISCC (
    echo Inno Setup 6 kuruluyor. Windows yonetici izni isteyebilir...
    winget install --id JRSoftware.InnoSetup --exact --accept-package-agreements --accept-source-agreements
    if errorlevel 1 (
        echo HATA: Inno Setup 6 kurulumu basarisiz oldu.
        pause
        exit /b 1
    )
)

rem Yeni kurulan .NET SDK bu oturumun PATH'inde olmayabilir.
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"
if exist "%ProgramFiles(x86)%\dotnet\dotnet.exe" set "PATH=%ProgramFiles(x86)%\dotnet;%PATH%"

echo.
echo FStrap EXE ve kurulum dosyasi uretiliyor...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (
    echo.
    echo HATA: Derleme tamamlanamadi. Yukaridaki hata mesajlarini kontrol edin.
    pause
    exit /b 1
)

echo.
echo Islem tamamlandi.
echo EXE yolu icin build.ps1 ciktilarindaki Hazir satirini kullanin. Uygulama aciksa publish-next secilir.
echo Setup: %~dp0dist\FStrap-Setup.exe
pause
exit /b 0


