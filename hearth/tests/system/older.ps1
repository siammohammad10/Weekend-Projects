# Builds the setup files of older versions from their tags, for update.ps1. They're built here instead of downloaded, so
# old releases can be deleted. The workflow keeps the results in its cache.
param([string[]]$Versions = @('0.7.0', '0.10.0'), [string]$To = 'older')
$ErrorActionPreference = 'Stop'
$to = (New-Item $To -ItemType Directory -Force).FullName
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
foreach ($v in $Versions) {
  if (Test-Path "$to\Hearth-$v-Setup.exe") { "Hearth $v is already here"; continue }
  $src = Join-Path $env:RUNNER_TEMP "hearth-$v"
  git fetch --quiet --depth 1 origin "refs/tags/hearth-v${v}:refs/tags/hearth-v$v"
  if ($LASTEXITCODE -ne 0) { throw "Couldn't get the tag hearth-v$v" }
  git worktree add --quiet --detach $src "hearth-v$v"
  if ($LASTEXITCODE -ne 0) { throw "Couldn't check out hearth-v$v" }
  Push-Location "$src\hearth"
  try {
    dotnet publish src/Hearth.Tracker -c Release -r win-x64 "-p:Version=$v" -o out -v quiet
    if ($LASTEXITCODE -ne 0) { throw "The tracker of $v didn't build" }
    dotnet publish src/Hearth.App -c Release -r win-x64 "-p:Version=$v" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o out -v quiet
    if ($LASTEXITCODE -ne 0) { throw "The dashboard of $v didn't build" }
    & $iscc /Q "/DAppVersion=$v" '/DChromeId=' '/DEdgeId=' "/O$to" installer/Hearth.iss
    if ($LASTEXITCODE -ne 0) { throw "The installer of $v didn't build" }
  } finally { Pop-Location }
  if (-not (Test-Path "$to\Hearth-$v-Setup.exe")) { throw "There's no setup file for $v" }
  "Built Hearth $v"
}
