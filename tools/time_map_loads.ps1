# Times how long the client takes to load Naboo Theed and SWTOR Korriban from a given install.
# Starts the game, loads the map with no bots, waits for "CL_InitCGame: N seconds" in the log,
# then stops only the game process it started.
#   .\time_map_loads.ps1 -GameData "C:\Program Files (x86)\Steam\steamapps\common\Jedi Academy\GameData" -Tag c_ssd
param(
    [Parameter(Mandatory = $true)][string]$GameData,
    [string]$Tag = "run",
    [string[]]$Maps = @("naboo_theed", "swtor_korriban"),
    [int]$TimeoutSec = 600
)
$ErrorActionPreference = "Stop"
$out = Join-Path $PSScriptRoot "load_times"
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $GameData "nicjk.x86_64.exe"
$results = @()
foreach ($map in $Maps) {
    $home_ = Join-Path $out "home_$Tag"
    $log = Join-Path $home_ "nicjk\qconsole.log"
    if (Test-Path $log) { Remove-Item $log -Force }
    $args_ = "+set fs_homepath `"$home_`" +set fs_game nicjk +set r_fullscreen 0 +set r_mode -1 +set r_customwidth 1920 " +
             "+set r_customheight 1080 +set cl_discordRichPresence 0 +set logfile 2 +set bot_minplayers 0 +set com_maxfps 125 +devmap $map"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $exe -ArgumentList $args_ -WorkingDirectory $GameData -PassThru
    $cg = $null
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec -and -not $p.HasExited) {
        Start-Sleep -Milliseconds 250
        if (Test-Path $log) {
            $m = Select-String -Path $log -Pattern 'CL_InitCGame:\s*([\d.]+)\s*seconds' | Select-Object -Last 1
            if ($m) { $cg = [double]$m.Matches[0].Groups[1].Value; break }
        }
    }
    $wall = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    Start-Sleep -Seconds 3
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
    $results += [pscustomobject]@{ tag = $Tag; map = $map; start_to_ingame_s = $wall; cgame_load_s = $cg; time = (Get-Date -Format s) }
    Start-Sleep -Seconds 3
}
$results | Format-Table -AutoSize
$results | Export-Csv -Append -NoTypeInformation (Join-Path $out "load_times.csv")
