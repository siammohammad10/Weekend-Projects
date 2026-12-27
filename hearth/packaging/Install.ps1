# Installs Hearth as a package, which adds the Windows 11 widget and notification counts.
# Right-click this file and choose "Run with PowerShell". It asks for administrator rights once,
# to trust the certificate the package is signed with.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$cer = Get-ChildItem $here -Filter '*.cer' | Select-Object -First 1
$msix = Get-ChildItem $here -Filter 'Hearth-*.msix' | Sort-Object Name | Select-Object -Last 1
if (-not $msix) { throw "Put this script in the same folder as the .msix file." }

if ($cer) {
  $thumb = (New-Object Security.Cryptography.X509Certificates.X509Certificate2 $cer.FullName).Thumbprint
  if (-not (Test-Path "Cert:\LocalMachine\TrustedPeople\$thumb")) {
    Write-Host "Trusting the certificate the package is signed with (Windows asks for permission)..."
    Start-Process powershell -Verb RunAs -Wait -ArgumentList "-NoProfile -Command Import-Certificate -FilePath '$($cer.FullName)' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
  }
}

# The package used to be called Windows Screen Time; remove that one so only one runs.
Get-AppxPackage MohammadSiam.WindowsScreenTime -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue

# Quit a tracker from the Setup.exe version, so only one runs.
Get-Process -Name 'Hearth.Tracker', 'ScreenTime.Tracker' -ErrorAction SilentlyContinue | Stop-Process -Force

$deps = Get-ChildItem (Join-Path $here 'Dependencies') -Filter '*.msix' -ErrorAction SilentlyContinue
foreach ($d in $deps) {
  try { Add-AppxPackage -Path $d.FullName -ErrorAction Stop } catch { Write-Host "Skipping $($d.Name): $($_.Exception.Message.Split([Environment]::NewLine)[0])" }
}
Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown
Write-Host "Installed. Open Hearth from the Start menu."
Start-Process "shell:AppsFolder\$((Get-AppxPackage MohammadSiam.Hearth).PackageFamilyName)!App"
