@echo off
setlocal EnableExtensions DisableDelayedExpansion
if /i "%~1"=="rebuild" goto build
python -B -X utf8 "%~dp0tool\quality\release.py" launch
if errorlevel 1 goto failed
exit /b 0

:build
powershell.exe -NoLogo -NoProfile -Command "$id = 'Candidate-' + [guid]::NewGuid().ToString('N'); & '%~dp0tool\Build-Expedition.ps1' -Folder $id"
if errorlevel 1 goto failed
echo Candidate built. Run L4 before switching releases.
exit /b 0

:failed
echo Launch stopped. Check package integrity or use the verified rollback.
pause
exit /b 1
