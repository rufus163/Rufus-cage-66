@echo off
rem Builds Claude Guard.exe with the C# compiler that is part of Windows: build.cmd [FOLDER], or double-click it
setlocal
set "TO=%~1"
if "%TO%"=="" set "TO=%~dp0."
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%NET%\csc.exe" set "NET=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%NET%\csc.exe" echo This Windows has no .NET Framework 4.8, which is normally part of it. Turn it on in Windows Features.& goto failed
if not exist "%~dp0..\..\claude-check\windows\Look.cs" echo Please unpack the whole download first, then start build.cmd from the unpacked folder.& goto failed
set "CHECK=%~dp0..\..\claude-check\windows"
if not exist "%TO%" mkdir "%TO%"
"%NET%\csc.exe" /nologo /optimize+ /target:winexe /codepage:65001 /platform:x64 /out:"%TO%\Claude Guard.exe" /win32icon:"%~dp0icon.ico" /win32manifest:"%~dp0app.manifest" /resource:"%~dp0icon.ico",icon.ico /resource:"%~dp0localhost.js",localhost.js /resource:"%~dp0zone.sh",zone.sh /resource:"%~dp0sitecustomize.py",sitecustomize.py /lib:"%NET%\WPF" ^
  /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Management.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.ServiceProcess.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:UIAutomationTypes.dll /r:UIAutomationClient.dll ^
  "%~dp0*.cs" "%CHECK%\Answers.cs" "%CHECK%\Facts.cs" "%CHECK%\Judge.cs" "%CHECK%\Net.cs" "%CHECK%\Pc.cs" "%CHECK%\ClaudeHere.cs" "%CHECK%\Gather.cs" "%CHECK%\Look.cs" || goto failed
echo Made "%TO%\Claude Guard.exe"
if "%~1"=="" start "" "%TO%\Claude Guard.exe"
exit /b 0

:failed
echo.
echo Claude Guard was not built; see above.
if "%~1"=="" pause
exit /b 1
