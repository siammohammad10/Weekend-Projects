# Builds the .msix package from the published programs in ../out, and signs it.
#   ./build-msix.ps1 -Version 0.4.0 -Pfx cert.pfx -PfxPassword secret -Publisher "CN=Mohammad Siam"
# It also copies the Windows App SDK runtime packages the widget needs next to the .msix.
#
#   ./build-msix.ps1 -Version 1.0.0 -Store
# builds the package for the Microsoft Store instead: with the name and publisher the Store gave the app, and not signed,
# because the Store signs it. The Store also brings the runtime along by itself. Microsoft didn't approve the capability
# that lets browsers see the extension's host, so this package leaves out everything about websites.
param(
  [Parameter(Mandatory)] [string] $Version,
  [string] $Pfx,
  [string] $PfxPassword,
  [string] $Publisher = 'CN=Mohammad Siam',
  [string] $Out = '../dist',
  [switch] $Store
)
$ErrorActionPreference = 'Stop'
$name = 'MohammadSiam.Hearth'; $displayName = 'Hearth'
if ($Store) {
  # From Partner Center -> Hearth Screen Time -> Product identity.
  $name = 'MohammadSiam.HearthScreenTime'; $displayName = 'Hearth Screen Time'
  $Publisher = 'CN=839440AF-844A-4A45-B113-3ABF39036085'
  if ($Version -like '0.*') { throw "The Store doesn't take versions that start with 0" }
  # The Store wants a new number for every package, even when the app's own version stays the same. Raise this for another
  # package of the same version, and set it back to 0 for a new version: 1.0.0 becomes 1.0.1, and 1.0.1 becomes 1.0.10.
  $storeBuild = 1
  $n = $Version.Split('.')
  $Version = "$($n[0]).$($n[1]).$([int]$n[2] * 10 + $storeBuild)"
} elseif (-not $Pfx) { throw 'Give a certificate with -Pfx, or use -Store' }
$here = $PSScriptRoot
$root = Split-Path $here
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path

# The Windows App SDK runtime packages come with its NuGet package.
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$runtime = Get-ChildItem $nuget -Recurse -Filter 'Microsoft.WindowsAppRuntime.*.msix' |
  Where-Object { $_.FullName -match 'win10-x64' } | Sort-Object FullName
if (-not $runtime) { throw "Couldn't find the Windows App SDK runtime packages under $nuget" }
$framework = $runtime | Where-Object { $_.Name -match '^Microsoft\.WindowsAppRuntime\.\d+\.\d+(-[a-z0-9.]+)?\.msix$' } | Select-Object -Last 1
if (-not $framework) { throw "Couldn't find the framework package among: $($runtime.Name -join ', ')" }

# Read the framework's identity from its own manifest.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($framework.FullName)
$reader = [IO.StreamReader]::new(($zip.Entries | Where-Object FullName -eq 'AppxManifest.xml').Open())
[xml] $fm = $reader.ReadToEnd(); $reader.Close(); $zip.Dispose()
$warName = $fm.Package.Identity.Name; $warVersion = $fm.Package.Identity.Version; $warPublisher = $fm.Package.Identity.Publisher
"Windows App SDK framework: $warName $warVersion"

# Lay out the package.
$layout = Join-Path ([IO.Path]::GetTempPath()) "hearth-msix-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $layout | Out-Null
Copy-Item (Join-Path $root 'out/Hearth.exe'), (Join-Path $root 'out/Hearth.Tracker.exe') $layout
if (-not $Store) { Copy-Item (Join-Path $root 'extension') (Join-Path $layout 'extension') -Recurse }
Copy-Item (Join-Path $here 'Assets') (Join-Path $layout 'Assets') -Recurse
Copy-Item (Join-Path $here 'Public') (Join-Path $layout 'Public') -Recurse
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $layout 'LICENSE.txt')
$clsid = (Select-String -Path (Join-Path $root 'src/Hearth.App/Widgets.cs') -Pattern 'ClassId = "([0-9A-F-]+)"').Matches[0].Groups[1].Value
$manifest = (Get-Content (Join-Path $here 'AppxManifest.xml') -Raw).
  Replace('{NAME}', $name).Replace('{DISPLAY_NAME}', $displayName).Replace('{PUBLISHER}', $Publisher).Replace('{VERSION}', "$Version.0").
  Replace('{WAR_NAME}', $warName).Replace('{WAR_VERSION}', $warVersion).Replace('{WAR_PUBLISHER}', $warPublisher).
  Replace('{WIDGET_CLSID}', $clsid)
if ($Store) { $manifest = $manifest -replace '(?s)<!--not in the Store-->.*?<!--/not in the Store-->', '' }
Set-Content -Path (Join-Path $layout 'AppxManifest.xml') -Value $manifest -Encoding utf8

# Pack and sign with the Windows SDK tools.
$kit = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory | Where-Object Name -match '^10\.' | Sort-Object Name | Select-Object -Last 1
$makeappx = Join-Path $kit.FullName 'x64\makeappx.exe'
$signtool = Join-Path $kit.FullName 'x64\signtool.exe'
$msix = Join-Path $Out $(if ($Store) { "Hearth-Screen-Time-$Version-Store.msix" } else { "Hearth-$Version.msix" })
& $makeappx pack /o /d $layout /p $msix | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }
if ($Store) { "Built $msix for the Microsoft Store"; Remove-Item $layout -Recurse -Force; return }
& $signtool sign /fd SHA256 /f $Pfx /p $PfxPassword $msix | Out-Host
if ($LASTEXITCODE -ne 0) { throw "signtool failed" }

# The runtime packages go alongside, for the install script.
$deps = Join-Path $Out 'Dependencies'
New-Item -ItemType Directory -Force $deps | Out-Null
foreach ($r in $runtime) { Copy-Item $r.FullName $deps }
"Built $msix"
Remove-Item $layout -Recurse -Force
