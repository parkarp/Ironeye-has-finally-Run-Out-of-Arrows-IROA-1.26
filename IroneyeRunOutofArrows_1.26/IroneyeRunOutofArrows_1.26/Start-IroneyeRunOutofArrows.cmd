@echo off
setlocal
pushd "%~dp0" || exit /b 1
"me3\bin\me3.exe" launch --game nightreign --profile "IroneyeRunOutofArrows.me3" --online false
set "IRONEYE_EXIT_CODE=%errorlevel%"
popd
if not "%IRONEYE_EXIT_CODE%"=="0" pause
exit /b %IRONEYE_EXIT_CODE%
