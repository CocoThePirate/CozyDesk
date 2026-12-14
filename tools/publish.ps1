# Builds the two release downloads into .\dist
#   CozyDesk.exe           small, needs the .NET 10 Desktop Runtime
#   CozyDesk-portable.zip  larger, runs on any 64-bit Windows 10/11 machine
# The portable exe is zipped rather than built with EnableCompressionInSingleFile: that option unpacks the
# runtime into private memory and more than doubles RAM use.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
$project = Join-Path $root 'src\CozyDesk'
$common = '-c', 'Release', '-r', 'win-x64', '-p:PublishSingleFile=true', '-p:DebugType=none', '--nologo', '-v', 'q'

dotnet publish $project @common --self-contained false -o "$dist\small"
if ($LASTEXITCODE) { exit 1 }
dotnet publish $project @common --self-contained true -p:IncludeNativeLibrariesForSelfExtract=true -o "$dist\full"
if ($LASTEXITCODE) { exit 1 }

Move-Item "$dist\small\CozyDesk.exe" "$dist\CozyDesk.exe" -Force
Compress-Archive "$dist\full\CozyDesk.exe" "$dist\CozyDesk-portable.zip" -Force
Remove-Item "$dist\small", "$dist\full" -Recurse -Force
Get-ChildItem $dist | ForEach-Object { '{0,-24} {1,6:0.0} MB' -f $_.Name, ($_.Length / 1MB) }
