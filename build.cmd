@echo off
rem Builds Shoreglass.exe with the C# compiler that ships with Windows. Nothing to install.
setlocal
cd /d "%~dp0src"
set F=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319
set M=%SystemRoot%\System32\WinMetadata
set OUT=%~1
if "%OUT%"=="" set OUT=%~dp0Shoreglass.exe
"%F%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /warnaserror- /nowarn:0649 /win32manifest:app.manifest /win32icon:shoreglass.ico /out:"%OUT%" ^
 /r:System.dll /r:System.Core.dll /r:System.Management.dll /r:System.Xaml.dll /r:"%F%\System.Runtime.dll" /r:"%F%\System.Runtime.WindowsRuntime.dll" /r:"%F%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
 /r:"%M%\Windows.Foundation.winmd" /r:"%M%\Windows.Media.winmd" /r:"%M%\Windows.Devices.winmd" /r:"%M%\Windows.Storage.winmd" /r:"%M%\Windows.Graphics.winmd" /r:"%M%\Windows.Globalization.winmd" ^
 /r:"%F%\WPF\WindowsBase.dll" /r:"%F%\WPF\PresentationCore.dll" /r:"%F%\WPF\PresentationFramework.dll" *.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo OK: %OUT%
