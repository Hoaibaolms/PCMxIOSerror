# Working repository

- Work on local branch `main` in the active iPhoneMirror checkout. On this machine it is `E:/Free fire mobile/iPhoneMirror`. Run commands from the directory containing this file and `global.json`.
- Keep recent fixes and features integrated here. Before starting, inspect `git status` and recent commits. Preserve pending changes. Keep the working repository disconnected from the former GitHub upstream, including its web release and UxPlay download channels.
- Do not create another branch or linked worktree unless the user explicitly requests one. If reviewing work elsewhere, integrate the approved changes and fixes into this `main` before delivering a build.
- Build deliveries from this integrated working tree. Use `outputs/iPhoneMirror-main` as the current delivery directory and do not overwrite a running program; stop or update it only with appropriate task authorization.
- Keep settings in the three existing categories: application, projection, and reverse control. Display each setting group directly; do not add collapsible groups or hide settings behind merged groups.
- Recovery archives in `work/main-consolidation` are historical backups, not active working copies. Do not resume development there.

# Build iPhone View on Windows x64

For Viewer, PCM, and bundled Driver Installer changes, start with `scripts/build_usb_viewer.ps1`. It publishes `src/UsbViewer/iPhoneView.csproj` as self-contained Release `win-x64` and stages its native and bridge files. `build.ps1` is for the full iPhoneMirror app.

## Tools and local build inputs

| Input | What to use |
| --- | --- |
| PowerShell and Git | Use the existing shell and Git. Check `git status --short --branch` and `git log -5 --oneline` before editing. |
| .NET SDK | `global.json` selects 10.0.301 with `latestFeature` roll-forward. On this machine use `$env:USERPROFILE/dotnet10/root/dotnet.exe`. The `dotnet.exe` on PATH can be a runtime-only installation. Verify with `--version` at the repo root before installing an SDK. |
| Native USB binaries | Reuse the delivered `iPhoneMirror.Core.dll` and `iPhoneMirror.UsbConfigurationSwitch.exe` for managed-only changes when they match the source and interface being tested. The verified pair on this checkout is also in `work/usb-viewer-native-rtx`. |
| iUsbBridge and DDI | Reuse `outputs/iPhoneMirror-main/tools` for unchanged bridge code and its `ddi` subdirectory when present. The bridge must include `iUsbBridge.exe`, `iUsbBridge.runtime.json`, and `_internal` together. Use the delivered bundle as a unit since older copies may exist in `dist`. |
| Inno Setup | `scripts/prepare_inno_setup.ps1` returns `work/tools/inno-setup/ISCC.exe` and uses the repo cache and pinned manifest (6.7.3 on this checkout). Run it without `-Force` to reuse the local compiler. |

Install or bootstrap only the input missing for the build you need. The cached native and bridge inputs and Inno compiler are local artifacts. A fresh checkout may need those inputs provisioned. Restore .NET packages through the normal build and reuse the existing NuGet cache.

## Stage a build

For changes entirely in the managed app with compatible, unchanged native and bridge inputs, run this from the repo root. Keep the same PowerShell session for the installer step.

```powershell
$ErrorActionPreference = 'Stop'
$repo = (Get-Location).Path
$dotnet = Join-Path $env:USERPROFILE 'dotnet10/root/dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet -PathType Leaf)) {
    $dotnet = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source
}
& $dotnet --version
if ($LASTEXITCODE -ne 0) { throw 'The SDK selected by global.json is unavailable.' }

$delivery = Join-Path $repo 'outputs/iPhoneMirror-main'
$stage = Join-Path $repo "work/iphoneview-build-$([guid]::NewGuid().ToString('N'))"
$app = Join-Path $stage 'outputs/iPhoneMirror-main'
$bridge = Join-Path $delivery 'tools'
$ddi = Join-Path $bridge 'ddi'
$build = @{
    Dotnet = $dotnet
    OutputDirectory = $app
    NativeDirectory = $delivery
    BridgeDirectory = $bridge
}
if (Test-Path -LiteralPath $ddi -PathType Container) { $build.DdiDirectory = $ddi }
& './scripts/build_usb_viewer.ps1' @build
```

- **Native code or interface changed, or no verified binaries.** Omit `NativeDirectory` to build both CMake targets from source. The default `windows-x64` preset requires CMake 4.2+, Visual Studio 2026 with the Desktop development with C++ workload, and a Windows SDK. The output is `build/native/src/Core/Release`. The existing Ninja alternative is in [docs/USB_VIEWER.vi.md](docs/USB_VIEWER.vi.md#build-từ-mã-nguồn).
- **Bridge code, contract, or recipe changed, or no verified bridge.** Omit `BridgeDirectory` and set `Python` to the full path of a Python 3.13 x64 executable. The script stages the sources from `tools/` and runs the pinned Python/PyInstaller recipe in `scripts/usb-bridge-recipe/`. It uses `work/usb-touch-bridge-python` by default and writes the bundle to `dist/usb-viewer-bridge`. If that venv was built with a different interpreter, set `BridgeEnvironment` to a fresh repo-local venv path. Changing `Python` alone leaves an existing venv in use.
- **DDI files missing.** The build can run without a bundled DDI. For a delivery that needs it, pass a verified existing DDI directory or use `scripts/prepare_ddi.py` to prepare `tools/ddi`. The build validates DDI content against `config/ddi-bundles.json` when present.

## Validate and package

- Use `& './tests/UsbViewer.Tests/Run-Smoke.ps1' -Dotnet $dotnet -NativeDirectory $app` for the Viewer smoke test on an interactive Windows desktop. It uses a test bridge fixture. Add `-LookPacingOnly` for targeted PCM timing and motion checks without opening the Viewer window. Run builds and tests sequentially because they share `bin` and `obj`. If the test build reports `CS2012` on `iPhoneMirror.Driver.dll`, retry with `$env:BuildInParallel = 'false'` in that shell.
- Run the staged `tools/iUsbBridge.exe --check-runtime` and expect exit code 0 and JSON with `"runtime": "ready"`. Use tests for the changed component. For changes to actual projection, USB drivers, or touch, report any physical iPhone checks that still need a device.
- Compile the installer from the same staged files. `iPhoneView.iss` resolves the app and icon relative to itself, so copy the recipe and icon into the matching layout under `$stage`.

```powershell
$stageInstaller = Join-Path $stage 'installer'
$stageAssets = Join-Path $stage 'src/UsbViewer/Assets'
New-Item -ItemType Directory -Path $stageInstaller,$stageAssets -Force | Out-Null
Copy-Item -LiteralPath 'installer/iPhoneView.iss' -Destination $stageInstaller
Copy-Item -LiteralPath 'src/UsbViewer/Assets/iPhoneView.ico' -Destination $stageAssets
$iscc = & './scripts/prepare_inno_setup.ps1'
& $iscc '/Q' (Join-Path $stageInstaller 'iPhoneView.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$setup = Join-Path $stage 'outputs/iPhoneView-Setup-x64.exe'
$appVersion = ([string](Get-Item -LiteralPath (Join-Path $app 'iPhoneView.exe')).VersionInfo.FileVersion).Trim()
$setupVersion = ([string](Get-Item -LiteralPath $setup).VersionInfo.FileVersion).Trim()
if (!$appVersion -or $setupVersion -ne $appVersion) { throw 'App and installer versions differ.' }
Get-FileHash -LiteralPath $setup
```

# Keep only the latest iPhone View build and installer

- iPhone View (`src/UsbViewer/iPhoneView.csproj`) is the delivery app. Preserve its tracked source, tests, native USB capture code, shared input services, iUsbBridge sources, and build scripts when cleaning `outputs` or changing the separate full iPhoneMirror app.
- After any code update to iPhone View or a new delivery build, publish the latest verified build directly to `outputs/iPhoneMirror-main`. Keep `iPhoneView.exe` and its dependencies at that level, and keep `outputs/iPhoneView.lnk` pointing to that executable.
- Stage temporary builds outside `outputs`. If the current delivery is running, keep the staged build outside `outputs` until the delivery can be safely updated.
- If PCM (`iPhoneView.exe` / `iUsbBridge.exe`) is running when ready to publish or overwrite the delivery, stop before touching the live delivery and offer the user 2 options, waiting for their choice before proceeding: (1) the user closes the app manually, or (2) the agent closes the running app automatically and then continues publishing.
- Check `Get-Process iPhoneView,iUsbBridge -ErrorAction SilentlyContinue | Select-Object Id,Path` for processes under the delivery directory. When publishing, keep a rollback copy of the previous app directory and setup under `work/`. Replace the whole app folder and installer from the same stage so obsolete DLLs cannot carry over. Restore both from the rollback copy if publish verification fails.
- Build a matching installer from the latest verified app files using `installer/iPhoneView.iss`. Stage and verify the installer outside `outputs`, then publish it as `outputs/iPhoneView-Setup-x64.exe` and remove superseded iPhone View setup executables from `outputs`. If the new installer fails verification, retain the last working installer.
- Verify that the replacement is complete before removing superseded build files and folders from `outputs`. Before finishing a successful delivery, verify that `outputs` contains exactly one iPhone View build and one matching setup executable, and that the shortcut opens the latest executable. If the app replacement fails verification, retain the last working build.

# iUsbBridge synchronization

- Whenever iUsbBridge is modified while working in iPhoneMirror, synchronize the relevant changes back to the standalone iUsbBridge checkout on branch `main` and commit them there as part of the same task. Its previous location was `C:/Users/Ray/Documents/iUsbBridge`. If that checkout is unavailable, report the pending sync and continue the local build using the recipe in this repo.
- Include affected bridge source and helper modules, protocol/contracts, packaging, tests, and documentation. Map iPhoneMirror's `tools/` sources to iUsbBridge's `src/` and keep the standalone project usable.
- Inspect the iUsbBridge repository status and recent commits, fetch `origin` when available, and preserve unrelated pending changes before synchronizing. Run validation appropriate to the changes before committing, and report the resulting commit.
- Keep iUsbBridge `main` on the maintained Python implementation. The Rust implementation belongs on `codex/rust-backend`; do not replace Python `main` with it.
