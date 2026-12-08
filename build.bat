@echo off
cd /d "%~dp0"
set FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set WINMD=C:\Windows\System32\WinMetadata

"%FX%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ ^
    /win32icon:"src\app.ico" ^
    /out:"ScreenTranslate.exe" ^
    /r:"%FX%\System.Runtime.dll" ^
    /r:"%FX%\System.Runtime.WindowsRuntime.dll" ^
    /r:"%FX%\System.Drawing.dll" ^
    /r:"%FX%\System.Windows.Forms.dll" ^
    /r:"%FX%\System.Web.Extensions.dll" ^
    /r:"%WINMD%\Windows.Foundation.winmd" ^
    /r:"%WINMD%\Windows.Storage.winmd" ^
    /r:"%WINMD%\Windows.Graphics.winmd" ^
    /r:"%WINMD%\Windows.Media.winmd" ^
    /r:"%WINMD%\Windows.Globalization.winmd" ^
    src\Config.cs src\Win32.cs src\OcrService.cs src\GoogleTranslator.cs ^
    src\ImageTranslatorRenderer.cs src\CaptureOverlay.cs src\OverlayTranslateForm.cs ^
    src\ResultForm.cs src\SettingsForm.cs src\TrayApp.cs src\Program.cs

if %errorlevel% neq 0 (
    echo Build failed!
    exit /b %errorlevel%
)
echo Build succeeded!