# Measures CPU, RAM and GPU use for several setups and prints a table. Takes about five minutes.
# Quit CozyDesk first; your own settings are not touched.
param([string]$Exe = (Join-Path $PSScriptRoot '..\dist\CozyDesk.exe'), [int]$Seconds = 20)
$Exe = Resolve-Path $Exe
$temp = Join-Path ([IO.Path]::GetTempPath()) 'cozydesk-bench'
$cases = [ordered]@{
    'Off'                          = '{"enabled":false}'
    'Eco 24, gentle snow'          = '{"frameMode":"Eco","scene":{"density":28}}'
    'Balanced 30, default snow'    = '{"frameMode":"Balanced"}'
    'Smooth 60, default snow'      = '{"frameMode":"Smooth"}'
    'Balanced 30, full blizzard'   = '{"frameMode":"Balanced","scene":{"density":100,"fallSpeed":2,"fairyLights":true}}'
    'Balanced 30, all monitors'    = '{"frameMode":"Balanced","allMonitors":true}'
    'Balanced 30, sound on'        = '{"frameMode":"Balanced","sound":{"muted":false,"volume":2}}'
}
function Gpu([string]$filter) {
    $samples = (Get-Counter "\GPU Engine($filter)\Utilization Percentage" -ErrorAction SilentlyContinue).CounterSamples
    ($samples | Measure-Object CookedValue -Sum).Sum
}
$rows = foreach ($name in $cases.Keys) {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $temp | Out-Null
    $config = $cases[$name] | ConvertFrom-Json
    $config | Add-Member version 2
    $config | ConvertTo-Json -Depth 5 | Set-Content "$temp\config.json" -Encoding ascii
    $env:COZYDESK_HOME = $temp
    $p = Start-Process $Exe -ArgumentList '--bench', $Seconds, "$temp\result.json" -PassThru
    Start-Sleep 14
    $own = @(); $dwm = @(); $dwmId = (Get-Process dwm | Select-Object -First 1).Id
    while (-not $p.HasExited) { $own += Gpu "pid_$($p.Id)_*"; $dwm += Gpu "pid_${dwmId}_*" }
    $r = Get-Content "$temp\result.json" -Raw | ConvertFrom-Json
    [pscustomobject]@{
        Setup = $name; FPS = $r.fps; Particles = $r.particles; 'RAM MB' = $r.ramMb
        'CPU % (Task Manager)' = $r.cpuPercentTaskManager; 'CPU % of one core' = $r.cpuPercentOfOneCore
        'GPU %' = [math]::Round(($own | Measure-Object -Average).Average, 2); 'Compositor GPU %' = [math]::Round(($dwm | Measure-Object -Average).Average, 2)
        'Alloc B/s' = $r.allocatedBytesPerSecond; GCs = $r.collections
    }
}
Remove-Item Env:COZYDESK_HOME
$rows | Format-Table -AutoSize | Out-String -Width 220
