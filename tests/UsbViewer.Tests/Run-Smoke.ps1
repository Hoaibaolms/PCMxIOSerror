param(
    [string]$Dotnet = 'dotnet',
    [string]$NativeDirectory = 'outputs/iPhoneMirror-main'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location -LiteralPath $root
try {
    $native = (Resolve-Path -LiteralPath $NativeDirectory).Path
    $testOutput = 'tests/UsbViewer.Tests/bin/Release/net10.0-windows10.0.19041.0'
    & $Dotnet build 'tests/UsbViewer.Tests' -c Release
    if ($LASTEXITCODE) { throw 'Viewer test build failed.' }
    & $Dotnet (Join-Path $testOutput 'iPhoneView.Tests.dll') $native
    if ($LASTEXITCODE) { throw 'Viewer smoke test failed.' }
}
finally {
    Pop-Location
}
