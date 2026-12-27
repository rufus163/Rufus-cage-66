@echo off
rem Builds Claude Check.exe with the C# compiler that is part of Windows: build.cmd [FOLDER], or double-click it
setlocal
set "TO=%~1"
if "%TO%"=="" set "TO=%~dp0."
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%NET%\csc.exe" set "NET=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%NET%\csc.exe" echo This Windows has no .NET Framework 4.8, which is normally part of it. Turn it on in Windows Features.& goto failed
if not exist "%~dp0Program.cs" echo Please unpack the whole download first, then start build.cmd from the unpacked folder.& goto failed
if not exist "%TO%" mkdir "%TO%"
"%NET%\csc.exe" /nologo /optimize+ /target:winexe /codepage:65001 /platform:anycpu /out:"%TO%\Claude Check.exe" /win32icon:"%~dp0icon.ico" /win32manifest:"%~dp0app.manifest" /resource:"%~dp0icon.ico",icon.ico /lib:"%NET%\WPF" ^
  /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll "%~dp0*.cs" || goto failed
echo Made "%TO%\Claude Check.exe"
if "%~1"=="" start "" "%TO%\Claude Check.exe"
exit /b 0

:failed
echo.
echo Claude Check was not built; see above.
if "%~1"=="" pause
exit /b 1
