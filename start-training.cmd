@echo off
rem Double-click this file to start training + TensorBoard without touching the
rem PowerShell execution policy. Extra arguments are forwarded to train.ps1.
setlocal
pushd "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0train.ps1" -Dashboard %*
popd
pause
