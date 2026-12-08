# Creates (or repairs) the Python training environment for the Hazard Snake ML-Agents project.
#
# Usage (from the Unity project root, in PowerShell):
#   .\setup-training-env.ps1
#
# Two modes are supported:
#   * Standard: installs a .venv from Python 3.10.x via the 'py' launcher.
#   * Portable: if a .python310 folder already exists in this project (portable CPython 3.10
#     installed without touching the system), that interpreter is used directly.
#
# ML-Agents 1.1.0 only supports Python 3.10.1 - 3.10.12. The first run downloads roughly 1 GB
# (PyTorch is most of it).

[CmdletBinding()]
param(
    [string]$PythonVersion = "3.10",
    [string]$MLAgentsVersion = "1.1.0",
    [string]$TorchVersion = "2.1.1"
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
Set-Location $projectRoot

Write-Host "=== Hazard Snake: Python training environment ===" -ForegroundColor Cyan
Write-Host "Project root: $projectRoot"

$portablePython = Join-Path $projectRoot ".python310\python.exe"
$venvPython = $null
$isPortable = $false

if (Test-Path $portablePython) {
    Write-Host "Using the portable Python in .python310 ..."
    & $portablePython --version
    $venvPython = $portablePython
    $isPortable = $true
}
else {
    $pyLauncher = Get-Command py -ErrorAction SilentlyContinue
    if (-not $pyLauncher) {
        Write-Host ""
        Write-Host "The 'py' launcher was not found." -ForegroundColor Yellow
        Write-Host "Install Python 3.10.12 from https://www.python.org/downloads/release/python-31012/"
        Write-Host "(keep the 'py launcher' option ticked) and re-run this script."
        exit 1
    }

    Write-Host "Looking for Python $PythonVersion ..."
    & py "-$PythonVersion" -c "import sys; print(sys.version)"
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "Python $PythonVersion is not installed." -ForegroundColor Yellow
        Write-Host "Install Python 3.10.12 from https://www.python.org/downloads/release/python-31012/"
        Write-Host "(keep the 'py launcher' option ticked) and re-run this script."
        exit 1
    }

    $versionText = (& py "-$PythonVersion" -c "import sys; print('%d.%d.%d' % sys.version_info[:3])").Trim()
    $versionParts = $versionText.Split('.')
    $tooNew = ([int]$versionParts[0] -ne 3) -or ([int]$versionParts[1] -ne 10) -or ([int]$versionParts[2] -gt 12)
    if ($tooNew) {
        Write-Host ""
        Write-Host "Python $versionText is not supported by ML-Agents $MLAgentsVersion." -ForegroundColor Yellow
        Write-Host "It needs Python 3.10.1 - 3.10.12 (3.10.12 recommended)."
        Write-Host "Install 3.10.12 from https://www.python.org/downloads/release/python-31012/ and re-run."
        exit 1
    }

    if (-not (Test-Path ".venv\Scripts\python.exe")) {
        Write-Host "Creating virtual environment in .venv ..."
        & py "-$PythonVersion" -m venv .venv
        if ($LASTEXITCODE -ne 0) {
            throw "Could not create the virtual environment."
        }
    }

    $venvPython = Join-Path $projectRoot ".venv\Scripts\python.exe"
}

$tmp = Join-Path $projectRoot ".tmp"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$env:TEMP = $tmp
$env:TMP = $tmp
$env:PIP_NO_CACHE_DIR = "1"

if (-not $isPortable) {
    Write-Host "Upgrading pip / setuptools / wheel ..."
    & $venvPython -m pip install --upgrade pip setuptools wheel
    if ($LASTEXITCODE -ne 0) {
        throw "pip upgrade failed."
    }
}

# mlagents 1.1.0 pins pypiwin32==223, which pulls pywin32==223. That pywin32 build has no
# Python 3.10 wheel and its source build needs Visual Studio, so pip would fail here.
# The meta-package is trivial and nothing in ML-Agents imports win32, so install the shim
# without its dependency and put a working pywin32 next to it.
Write-Host "Working around the legacy pywin32 pin ..."
& $venvPython -m pip install --no-warn-script-location --no-deps "pypiwin32==223"
if ($LASTEXITCODE -ne 0) {
    throw "Could not install the pypiwin32 shim."
}
& $venvPython -m pip install --no-warn-script-location "pywin32==306"
if ($LASTEXITCODE -ne 0) {
    throw "Could not install pywin32 306."
}

Write-Host "Installing PyTorch $TorchVersion (CPU build, the largest download) ..."
& $venvPython -m pip install --no-warn-script-location "torch==$TorchVersion"
if ($LASTEXITCODE -ne 0) {
    throw "PyTorch installation failed."
}

Write-Host "Installing TensorBoard ..."
& $venvPython -m pip install --no-warn-script-location "tensorboard==2.16.2"
if ($LASTEXITCODE -ne 0) {
    throw "TensorBoard installation failed."
}

Write-Host "Installing mlagents==$MLAgentsVersion ..."
& $venvPython -m pip install --no-warn-script-location "mlagents==$MLAgentsVersion"
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "The install failed above. Common causes:" -ForegroundColor Yellow
    Write-Host "  * Python is not 3.10.1-3.10.12 (see the version printed at the top)."
    Write-Host "  * No internet access, or a proxy blocking pypi.org / files.pythonhosted.org."
    Write-Host "  * A Visual Studio build tool is required for a source package (unlikely on 3.10)."
    exit 1
}

Write-Host ""
Write-Host "Verifying imports ..."
& $venvPython -c "import torch, tensorboard, mlagents; print('torch', torch.__version__, '| mlagents OK')"

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "Next steps:"
Write-Host "  1. Unity: open Assets/Scenes/SnakeTraining.unity."
Write-Host "  2. Terminal: .\train.ps1 -Dashboard"
Write-Host "  3. Unity: press Play when the trainer says it is waiting."
Write-Host "  4. Browser: http://localhost:6006 for the graphs."
Write-Host ""
Write-Host "GPU note: this installs the CPU build of PyTorch. With an NVIDIA GPU you can replace it with"
Write-Host "  .\.python310\python.exe -m pip install --index-url https://download.pytorch.org/whl/cu121 torch==$TorchVersion"
