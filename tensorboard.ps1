# Opens TensorBoard for the training results produced by train.ps1.
#
# Usage:
#   .\tensorboard.ps1
#
# Then open http://localhost:6006 in your browser.
#
# If PowerShell refuses to run this file ("running scripts is disabled"), start it with:
#   powershell -ExecutionPolicy Bypass -File .\tensorboard.ps1

[CmdletBinding()]
param(
    [int]$Port = 6006
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
Set-Location $projectRoot

$tensorboardExe = $null
if (Test-Path ".venv\Scripts\tensorboard.exe") {
    $tensorboardExe = Join-Path $projectRoot ".venv\Scripts\tensorboard.exe"
}
elseif (Test-Path ".python310\Scripts\tensorboard.exe") {
    $tensorboardExe = Join-Path $projectRoot ".python310\Scripts\tensorboard.exe"
}

if (-not $tensorboardExe) {
    throw "TensorBoard not found. Run .\setup-training-env.ps1 first."
}

if (-not (Test-Path "results")) {
    New-Item -ItemType Directory -Path "results" | Out-Null
}

Write-Host "TensorBoard: http://localhost:$Port"
Write-Host "Watching   : $projectRoot\results"
Write-Host "Press Ctrl+C to stop."
Write-Host ""

& $tensorboardExe --logdir results --port $Port
