@echo off
rem Installs (or upgrades) Claude Cage for Windows. Everything goes into %LOCALAPPDATA%\ClaudeCage; double-click it, or run
rem   install.cmd [--proxy PORT] [--workspace FOLDER]
setlocal
set "SORRY=Claude Cage is not ready yet; see above. You can start this again at any time."
if "%~1"=="--remove" set "SORRY=Claude Cage is not removed, or not all of it; see above. You can start this again at any time."
title Claude Cage
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" echo This Windows has no .NET Framework 4.8, which is normally part of it. Turn it on in Windows Features.& goto failed
if not exist "%~dp0app\Goldcage.cs" echo Please unpack the whole download first, then start install.cmd from the unpacked folder.& goto failed

rem The C# compiler that is part of Windows turns the readable source in app\ into goldcage.exe, which does the rest
set "NEW=%TEMP%\ClaudeCage-%RANDOM%%RANDOM%"
mkdir "%NEW%" || goto failed
set "S=%~dp0app"
"%CSC%" /nologo /optimize+ /codepage:65001 /platform:anycpu /out:"%NEW%\goldcage.exe" /win32icon:"%~dp0app\cage.ico" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Management.dll ^
  "%S%\Goldcage.cs" "%S%\Lock.cs" "%S%\Sync.cs" "%S%\Direct.cs" "%S%\Rules.cs" "%S%\Disk.cs" "%S%\Reach.cs" "%S%\Photos.cs" "%S%\Guard.cs" "%S%\Engine.cs" "%S%\Relay.cs" "%S%\Tools.cs" "%S%\Native.cs" "%S%\NativeCommands.cs" "%S%\Sandbox.cs" "%S%\Doors.cs" "%S%\Network.cs" "%S%\Ports.cs" "%S%\Removal.cs" || goto failed
"%NEW%\goldcage.exe" install "%~dp0." %*
set "RC=%ERRORLEVEL%"
rmdir /s /q "%NEW%"
if not "%RC%"=="0" goto failed
if not defined GOLDCAGE_NOPAUSE pause
exit /b 0

:failed
echo.
echo %SORRY%
if not defined GOLDCAGE_NOPAUSE pause
exit /b 1
