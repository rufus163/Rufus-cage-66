@echo off
rem Removes everything Claude Cage has put on this PC. Lists it first, and asks once. Your own files stay as they are.
rem   remove.cmd        or, without asking:  remove.cmd -y
if not exist "%~dp0install.cmd" echo Please unpack the whole download first, then start remove.cmd from the unpacked folder.& pause & exit /b 1
call "%~dp0install.cmd" --remove %*
exit /b %ERRORLEVEL%
