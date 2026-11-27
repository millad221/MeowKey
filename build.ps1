# Builds MeowKey: runs tests, publishes the NativeAOT exe to dist/, and (with -Installer)
# compiles dist/MeowKey-Setup.exe with Inno Setup.
param([switch]$Installer)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# NativeAOT linking locates MSVC through vswhere, which is not on PATH by default.
$vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $vsInstaller) { $env:PATH = "$vsInstaller;$env:PATH" }

dotnet test tests/MeowKey.Core.Tests -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }

dotnet publish src/MeowKey -c Release -o dist --nologo
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

Get-ChildItem dist -Filter *.pdb | Remove-Item
$exe = Get-Item dist/MeowKey.exe
"Built {0} ({1:N2} MB)" -f $exe.FullName, ($exe.Length / 1MB)

if ($Installer) {
    $iscc = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup (ISCC.exe) not found. Install it from https://jrsoftware.org/isinfo.php' }
    & $iscc /Q installer/MeowKey.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
    $setup = Get-Item dist/MeowKey-Setup.exe
    "Built {0} ({1:N2} MB)" -f $setup.FullName, ($setup.Length / 1MB)
}
