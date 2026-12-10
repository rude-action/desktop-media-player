@echo off
setlocal
rem build.cmd - Build DvdPlayer.exe with the in-box C# compiler.
cd /d "%~dp0"

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo csc.exe not found. Check .NET Framework installation.
    exit /b 1
)

if not exist "bin\vlc\libvlc.dll" (
    echo VLC runtime missing. Running setup-vlc.ps1 first...
    powershell -NoProfile -ExecutionPolicy Bypass -File setup-vlc.ps1
    if errorlevel 1 exit /b 1
)

if not exist bin mkdir bin

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
    /out:bin\DvdPlayer.exe ^
    /win32manifest:app.manifest ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    Program.cs NativeMethods.cs LibVlc.cs CdMetadata.cs MainForm.cs

if errorlevel 1 (
    echo Build failed.
    exit /b 1
)

echo Build OK: bin\DvdPlayer.exe
bin\DvdPlayer.exe
endlocal
