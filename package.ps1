# Builds the release zip for GitHub: dist\FantasyManager-v<version>.zip
# Steps for a new release:
#   1. Change `Current` in Updater.cs to the new version (for example 1.1.0), then run this script.
#   2. Create a GitHub release tagged v<version> and attach the zip. The release notes become the "What is new" text in the update popup.
#      (gh release create v1.1.0 dist\FantasyManager-v1.1.0.zip --title "1.1.0" --notes-file notes.md)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$ver = [regex]::Match((Get-Content "$root\Updater.cs" -Raw), 'public const string Current = "([^"]+)"').Groups[1].Value
if (-not $ver) { throw "Could not read the version from Updater.cs" }

& powershell -NoProfile -ExecutionPolicy Bypass -File "$root\tests\run-tests.ps1" | Tee-Object -Variable testOut | Out-Null
if (-not ($testOut -match 'ALL PASSED')) { throw "Tests did not pass. Not packaging." }
Get-Process FantasyAssistant, msedgewebview2 -ErrorAction SilentlyContinue | Stop-Process -Force
& powershell -NoProfile -ExecutionPolicy Bypass -File "$root\build.ps1"
if (-not (Test-Path "$root\FantasyAssistant.exe")) { throw "Build failed." }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
$out = "$root\dist\FantasyManager-v$ver.zip"
Remove-Item $out -ErrorAction SilentlyContinue

# Only these files go into a release; the updater refuses anything else (see EntryAllowed in Updater.cs).
$rootFiles = 'FantasyAssistant.exe', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll', 'logo.ico', 'README.md', 'LICENSE'
$zip = [System.IO.Compression.ZipFile]::Open($out, 'Create')
try {
    foreach ($f in $rootFiles) {
        if (Test-Path "$root\$f") { [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, "$root\$f", $f) }
        elseif ($f -in 'FantasyAssistant.exe', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll') { throw "Missing $f" }
    }
    $uiRoot = (Resolve-Path "$root\ui").Path
    Get-ChildItem $uiRoot -Recurse -File | ForEach-Object {
        $name = 'ui/' + $_.FullName.Substring($uiRoot.Length + 1).Replace('\', '/')    # forward slashes, as the updater expects
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name)
    }
} finally { $zip.Dispose() }
"{0}  {1} MB" -f $out, [math]::Round((Get-Item $out).Length / 1MB, 1)
