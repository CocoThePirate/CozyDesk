# Builds the release downloads into .\dist
#   CozyDesk-Setup.msi     installer, includes everything it needs
#   CozyDesk.exe           small, needs the .NET 10 Desktop Runtime
#   CozyDesk-portable.zip  larger, runs on any 64-bit Windows 10/11 machine
# The portable exe is zipped rather than built with EnableCompressionInSingleFile: that option unpacks the
# runtime into private memory and more than doubles RAM use.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = Join-Path $root 'src\CozyDesk'
$common = '-c', 'Release', '-r', 'win-x64', '-p:PublishSingleFile=true', '-p:DebugType=none', '--nologo', '-v', 'q'

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
dotnet publish $project @common --self-contained false -o "$dist\small"
if ($LASTEXITCODE) { exit 1 }
dotnet publish $project @common --self-contained true -p:IncludeNativeLibrariesForSelfExtract=true -o "$dist\full"
if ($LASTEXITCODE) { exit 1 }

Move-Item "$dist\small\CozyDesk.exe" "$dist\CozyDesk.exe" -Force
Compress-Archive "$dist\full\CozyDesk.exe" "$dist\CozyDesk-portable.zip" -Force

# Windows Installer tooling fails on paths over 260 characters, so assemble the package in the temp folder.
$msi = Join-Path ([IO.Path]::GetTempPath()) 'cozydesk-msi'
dotnet build (Join-Path $root 'installer') -c Release --nologo -v q "-p:Payload=$dist\full\CozyDesk.exe" "-p:IntermediateOutputPath=$msi\obj\\" -o "$msi\out"
if ($LASTEXITCODE) { exit 1 }
Move-Item "$msi\out\CozyDesk-Setup.msi" "$dist\CozyDesk-Setup.msi" -Force

Remove-Item $msi, "$dist\small", "$dist\full" -Recurse -Force
Get-ChildItem $dist | ForEach-Object { '{0,-24} {1,6:0.0} MB' -f $_.Name, ($_.Length / 1MB) }
