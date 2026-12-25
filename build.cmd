@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Microsoft .NET Framework 4.x compiler not found.
    goto fail
)
if not exist dist mkdir dist
"%CSC%" /nologo /codepage:65001 /target:winexe /win32icon:BlueClip.ico /resource:BlueClip.ico,BlueClip.ico /out:dist\BlueClip.exe Program.cs Audio.cs
if errorlevel 1 goto fail
echo Built dist\BlueClip.exe
if /i not "%~1"=="--quiet" start "" explorer.exe /select,"%CD%\dist\BlueClip.exe"
popd
exit /b 0
:fail
echo Build failed. Extract the full ZIP and close any running copy from dist.
if /i not "%~1"=="--quiet" pause
popd
exit /b 1
