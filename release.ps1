# Publishes dist\ScrollDesktops.exe as a GitHub release; installed copies update from it.
# Before running: raise the version in app\ScrollDesktops.cs, commit and push.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (git status --porcelain) { throw 'Commit your changes first.' }
git fetch --quiet origin
if (-not (git branch -r --contains HEAD)) { throw 'Push your commits first.' }

cmd /c .\build.cmd
if ($LASTEXITCODE) { throw 'Build failed.' }

$version = [Diagnostics.FileVersionInfo]::GetVersionInfo("$PSScriptRoot\dist\ScrollDesktops.exe").FileVersion
gh release create "v$version" dist\ScrollDesktops.exe --target (git rev-parse HEAD) --title "v$version" --generate-notes
if ($LASTEXITCODE) { throw 'Release failed.' }
