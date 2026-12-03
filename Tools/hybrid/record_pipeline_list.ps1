# Records a pipeline list with this port's own Kyty build: Build\RunHybrid\PipelineLists\PPSA21567.hybrid.kyplst.
#
# Why: the shipped list (PPSA21567.kyplst) was recorded by players on upstream Kyty int22. Shader preparation rebuilds its
# shaders and compute pipelines here, but its graphics pipelines describe their state the int22 way and never match the
# ones this port's build creates, so every level's graphics pipelines still compile during the first visit. A list
# recorded with the port's own build has the pipelines exactly as the game creates them.
#
# How: each level is started from boot with the game's own -lvl argument (passed on Run-AstroHybrid.bat's command line;
# nothing in app0 or in the game dump is written) and runs for -SecondsPerLevel while Kyty journals every shader and
# pipeline it creates (KYTY_SHADER_PRECOMPILE / KYTY_PIPELINE_JOURNAL, on in the u59 preset). The journals are then
# exported with kyty_pipeline_list (Kyty's tools/pipeline-list, built from the same Kyty tree as kyty_gpu.dll) and
# checked with its verify command: the list holds offsets and hashes only, never shader code.
# The install's _PipelineCache is moved aside for the recording and put back afterwards.
#
# Usage (from the AstroHybrid folder, game set up, nothing else running the game):
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\hybrid\record_pipeline_list.ps1 `
#       -Tool C:\path\kyty_pipeline_list.exe -Game C:\path\PPSA21567-app [-Levels a,b,c] [-SecondsPerLevel 80]
param(
    [Parameter(Mandatory)][string]$Tool,
    [Parameter(Mandatory)][string]$Game,
    [string]$Root = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string[]]$Levels = @('hub_crashsite', 'worldmap', 'underwater_aerial_garden', 'sponge_dirty_bath', 'hoover_beach',
        'spring_punch_sky_aztec', 'gulliver_island', 'big_hand_pirate_island', 'booster_construction', 'cymbal_party_land',
        'spring_punch_monster_cave', 'booster_magic_lamp', 'ice_iceberg', 'jack_in_the_box', 'light_gadget_graveyard',
        'penguin_atlantis', 'pot_treasure_cave', 'rocket_hourglass', 'rocket_space_station', 'rotating_level_day_and_night',
        'shuriken_ninja_castle', 'spin_drill_natural_cave', 'time_stopper_ghost_world', 'timestop_casino', 'volcano_mountain',
        'voxel_world', 'path_maker_mana_tree', 'small_pot_lava', 'mini_giants_garden', 'mini_rocket_chain', 'hero_drake',
        'hero_kratos', 'hero_aloy', 'hero_locoroco', 'hero_ape_escape', 'enemy_bird', 'enemy_gorilla', 'enemy_snake',
        'enemy_taco', 'enemy_chameleon'),
    [int]$SecondsPerLevel = 80,
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$run = Join-Path $Root 'Build\RunHybrid'
$bat = Join-Path $Root 'Run-AstroHybrid.bat'
$cache = Join-Path $run '_PipelineCache'
if (-not (Test-Path $bat) -or -not (Test-Path (Join-Path $run 'AstroBot.exe'))) { throw "Not a set-up AstroHybrid folder: $Root" }
if (-not (Test-Path $Tool)) { throw "kyty_pipeline_list not found: $Tool" }
if (-not (Test-Path (Join-Path $Game 'eboot.bin'))) { throw "Not a game folder (no eboot.bin): $Game" }
if (Get-Process AstroBot* -ErrorAction SilentlyContinue) { throw 'Astro Bot is running; close it first.' }
if (-not $Out) { $Out = Join-Path $Root ('Logs\pipeline-list-recording-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
New-Item -ItemType Directory -Force $Out | Out-Null
$backup = "$cache.before-recording-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
if (Test-Path $cache) { Move-Item $cache $backup }
New-Item -ItemType Directory -Force $cache | Out-Null
$ownGame = { Get-Process AstroBot* -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase) } }
try {
    foreach ($level in $Levels) {
        $psi = New-Object System.Diagnostics.ProcessStartInfo 'cmd.exe', "/c `"$bat`" -lvl $level"
        $psi.WorkingDirectory = $Root; $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
        $psi.EnvironmentVariables['ASTROHYBRID_SHADER_CACHE'] = '1'
        $proc = [Diagnostics.Process]::Start($psi)
        $start = Get-Date
        while (((Get-Date) - $start).TotalSeconds -lt $SecondsPerLevel -and -not $proc.HasExited) { Start-Sleep -Seconds 1 }
        & $ownGame | Stop-Process -Force
        Start-Sleep -Seconds 2
        $log = Join-Path $Root 'Logs\hybrid-run.out.log'
        $started = (Test-Path $log) -and [bool](Select-String -Path $log -Pattern "Level has started: $level" -Quiet)
        "$level started=$started" | Tee-Object -Append (Join-Path $Out 'levels.txt')
    }
    foreach ($name in 'PPSA21567.shaders.journal', 'PPSA21567.pipelines.journal') { Copy-Item (Join-Path $cache $name) $Out -Force }
} finally {
    & $ownGame | Stop-Process -Force
    Remove-Item -Recurse -Force $cache -ErrorAction SilentlyContinue
    if (Test-Path $backup) { Move-Item $backup $cache }
}
$list = Join-Path $Out 'PPSA21567.hybrid.kyplst'
& $Tool export --out $list --game $Game --shaders (Join-Path $Out 'PPSA21567.shaders.journal') `
    --pipelines (Join-Path $Out 'PPSA21567.pipelines.journal') --producer 'AstroHybrid port build, recorded level starts'
if ($LASTEXITCODE -ne 0) { throw 'export failed' }
& $Tool verify $list --game $Game --shaders (Join-Path $Out 'PPSA21567.shaders.journal')
if ($LASTEXITCODE -ne 0) { throw 'verify failed: the list must not hold shader code' }
& $Tool info $list
"Recorded $list. To ship it, copy it to Build\RunHybrid\PipelineLists\ (the launcher prepares it after the shipped list)."
