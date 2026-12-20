@echo off
setlocal
pushd "%~dp0"
powershell.exe -NoProfile -File ".\Install.ps1"
set "result=%errorlevel%"
popd
if not "%result%"=="0" (
    echo ZENARA setup did not complete. Review the message above and the README.
    pause
)
exit /b %result%
