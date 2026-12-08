# Starts an ML-Agents training run and waits for Unity.
#
# Usage (from the Unity project root):
#   .\train.ps1
#   .\train.ps1 -Dashboard                 (also opens TensorBoard in a second window)
#   .\train.ps1 -RunId hazard_snake_v2
#   .\train.ps1 -Curriculum
#   .\train.ps1 -Resume -RunId hazard_snake_v1
#
# Run this FIRST, then press Play in Unity. The trainer prints
# "Start training by pressing the Play button in the Unity Editor" when it is ready.
#
# If PowerShell refuses to run this file ("running scripts is disabled"), start it with:
#   powershell -ExecutionPolicy Bypass -File .\train.ps1 -Dashboard

[CmdletBinding()]
param(
    [string]$RunId = "hazard_snake_v1",
    [string]$Config = "",
    [switch]$Curriculum,
    [switch]$Resume,
    [switch]$ForceThis,
    [switch]$Dashboard
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
Set-Location $projectRoot

# Standard virtualenv or the portable Python installed in .python310, whichever exists.
$mlagentsLearn = $null
if (Test-Path ".venv\Scripts\mlagents-learn.exe") {
    $mlagentsLearn = Join-Path $projectRoot ".venv\Scripts\mlagents-learn.exe"
}
elseif (Test-Path ".python310\Scripts\mlagents-learn.exe") {
    $mlagentsLearn = Join-Path $projectRoot ".python310\Scripts\mlagents-learn.exe"
}

if (-not $mlagentsLearn) {
    Write-Host ""
    Write-Host "The Python training environment does not exist yet." -ForegroundColor Yellow
    Write-Host "Run this first (needs Python 3.10.x, see README section 5):"
    Write-Host "  .\setup-training-env.ps1"
    Write-Host ""
    exit 1
}

if ([string]::IsNullOrWhiteSpace($Config)) {
    if ($Curriculum) {
        $Config = "Assets/Training/snake_config_curriculum.yaml"
    }
    else {
        $Config = "Assets/Training/snake_config.yaml"
    }
}

if (-not (Test-Path $Config)) {
    throw "Config file not found: $Config"
}

Write-Host "Config : $Config"
Write-Host "Run id : $RunId"
Write-Host "Output : $projectRoot\results"
Write-Host ""

if ($Dashboard) {
    $dashboardScript = Join-Path $projectRoot "tensorboard.ps1"
    if (Test-Path $dashboardScript) {
        Write-Host "Starting TensorBoard in a separate window ..."
        Start-Process -FilePath "powershell.exe" `
            -ArgumentList "-NoExit -ExecutionPolicy Bypass -File `"$dashboardScript`""
        Start-Sleep -Seconds 3
        Write-Host "Graphs: http://localhost:6006  (open that URL in your browser; first points appear after ~10k steps)"
    }
    else {
        Write-Host "tensorboard.ps1 not found, skipping the dashboard." -ForegroundColor Yellow
    }
    Write-Host ""
}

Write-Host "Waiting for the Unity Editor to connect ..."
Write-Host "Now open Assets/Scenes/SnakeTraining.unity in Unity and press Play."
Write-Host ""

$arguments = @($Config, "--run-id=$RunId", "--results-dir=results")

if ($Resume) {
    $arguments += "--resume"
    Write-Host "Resuming the latest checkpoint of this run id."
}
elseif ($ForceThis) {
    $arguments += "--force"
}

& $mlagentsLearn @arguments
exit $LASTEXITCODE
