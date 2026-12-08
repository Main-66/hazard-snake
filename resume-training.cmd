@echo off
rem Double-click this file to resume the latest checkpoint of the default run
rem (hazard_snake_v1) and keep training up to max_steps in the config.
rem Extra arguments are forwarded to train.ps1, e.g. -RunId another_run.
setlocal
pushd "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0train.ps1" -Resume -Dashboard %*
popd
pause
