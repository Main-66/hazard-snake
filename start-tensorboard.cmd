@echo off
rem Double-click this file to open TensorBoard for the results in .\results.
setlocal
pushd "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tensorboard.ps1" %*
popd
pause
