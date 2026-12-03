# Focused, headless checks of the Window size setting. No game, launcher window or GPU is started.
#   1. The windowed-mode arithmetic and the contract of Source/kyty-hybrid/0098 (g++ -Werror, run).
#   2. The launcher tests (xunit), built from an isolated copy of the sources in the temp folder, so the repository's
#      obj folders and lock files are never touched.
#   3. A compile of the Avalonia launcher and of the Linux backend test from the same copy.
#   4. The local build scripts (work/*.ps1) against fixtures (test_work_scripts.ps1), skipped without work/.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Tests\test_window_size.ps1 [-SkipNative] [-SkipManaged]
[CmdletBinding()]
param(
    [switch]$SkipNative,
    [switch]$SkipManaged,
    [switch]$SkipWork
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$patch = Get-ChildItem -LiteralPath (Join-Path $root 'Source\kyty-hybrid') -Filter '*window-size*.patch' -File | Select-Object -First 1
if (-not $patch) { throw 'The window size patch is missing from Source\kyty-hybrid.' }

$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
$work = $temp + 'astrohybrid-window-size-' + [Guid]::NewGuid().ToString('N')
$failed = $false

function Remove-WorkFolder {
    # Only the folder created above, inside the temp folder, is ever removed.
    $full = [IO.Path]::GetFullPath($work)
    if ($full.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase) -and ($full.Substring($temp.Length) -like 'astrohybrid-window-size-*')) {
        for ($try = 0; $try -lt 12 -and (Test-Path -LiteralPath $full); $try++) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $full) { Start-Sleep -Seconds 3 }
        }
    }
}

function Get-AddedFile([string]$PatchPath, [string]$RelativePath) {
    $lines = [IO.File]::ReadAllText($PatchPath).Replace("`r`n", "`n").Split("`n")
    $start = [Array]::IndexOf($lines, "diff --git a/$RelativePath b/$RelativePath")
    if ($start -lt 0) { throw "$RelativePath is not in the patch." }
    $body = New-Object System.Collections.Generic.List[string]
    $inHunk = $false
    for ($i = $start + 1; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        if ($line.StartsWith('diff --git ')) { break }
        if ($line.StartsWith('@@')) { $inHunk = $true; continue }
        if ($inHunk -and $line.StartsWith('+')) { $body.Add($line.Substring(1)) }
    }
    return ($body -join "`n") + "`n"
}

try {
    New-Item -ItemType Directory -Force $work | Out-Null

    if (-not $SkipNative) {
        Write-Host '== native: windowFit.h from the patch, g++ -Werror'
        $gxx = $env:GXX
        if (-not $gxx) { $gxx = (Get-Command g++.exe -ErrorAction SilentlyContinue).Source }
        if (-not $gxx -and (Test-Path 'C:\msys64\mingw64\bin\g++.exe')) { $gxx = 'C:\msys64\mingw64\bin\g++.exe' }
        if (-not $gxx) { throw 'g++ was not found (set GXX).' }
        $native = Join-Path $work 'native'
        New-Item -ItemType Directory -Force $native | Out-Null
        [IO.File]::WriteAllText((Join-Path $native 'windowFit.h'), (Get-AddedFile $patch.FullName 'src/graphics/presentation/window/windowFit.h'))
        $exe = Join-Path $native 'window_fit_tests.exe'
        $source = Join-Path $root 'Tests\window_size\window_fit_tests.cpp'
        $compile = & $gxx -std=c++20 -Wall -Wextra -Wpedantic -Werror "-I$native" $source -o $exe 2>&1
        if ($LASTEXITCODE -ne 0) { $compile; throw 'The native test did not compile cleanly.' }
        $run = & $exe $patch.FullName 2>&1
        $run
        if ($LASTEXITCODE -ne 0) { $failed = $true }
    }

    if (-not $SkipManaged) {
        Write-Host '== managed: launcher tests from an isolated copy'
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if (-not $msbuild) { throw 'MSBuild was not found.' }
        $adapter = Join-Path $env:USERPROFILE '.nuget\packages\xunit.runner.visualstudio\2.8.2\build\net462'
        $copy = Join-Path $work 'src'
        foreach ($dir in 'AstroHybrid.App', 'AstroHybrid.App.Avalonia', 'Tests\AstroHybrid.App.Tests', 'Tests\AstroHybrid.LinuxBackend.Tests', 'Tests\AstroHybrid.LinuxWatchdog.Tests') {
            $target = Join-Path $copy $dir
            New-Item -ItemType Directory -Force $target | Out-Null
            & robocopy (Join-Path $root $dir) $target /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
        }
        $project = Join-Path $copy 'Tests\AstroHybrid.App.Tests\AstroHybrid.App.Tests.csproj'
        $build = & $msbuild $project /t:Restore,Build /p:Configuration=Release /p:UseSharedCompilation=false /nr:false /nologo /v:minimal 2>&1
        if ($LASTEXITCODE -ne 0) { $build | Select-Object -Last 20; throw 'The launcher test project did not build.' }
        $warnings = @($build | Where-Object { $_ -match 'warning CS' })
        Write-Host "   build ok, C# compiler warnings: $($warnings.Count)"
        $warnings | ForEach-Object { ($_ -replace '^.*\\\\','') } | Sort-Object -Unique | Select-Object -First 12 | ForEach-Object { Write-Host "     $_" }
        $dll = Join-Path $copy 'Tests\AstroHybrid.App.Tests\bin\Release\AstroHybrid.App.Tests.dll'
        $tests = dotnet test $dll --test-adapter-path $adapter --filter 'FullyQualifiedName~WindowSizeTests' 2>&1
        $tests | Select-Object -Last 6
        if ($LASTEXITCODE -ne 0) { $failed = $true }

        Write-Host '== managed: Avalonia launcher and Linux backend test compile'
        $avalonia = dotnet build (Join-Path $copy 'AstroHybrid.App.Avalonia\AstroHybrid.App.Avalonia.csproj') -c Release -p:UseSharedCompilation=false --disable-build-servers -nodeReuse:false 2>&1
        if ($LASTEXITCODE -ne 0) { $avalonia | Select-Object -Last 20; $failed = $true } else { Write-Host '   Avalonia build ok' }
        $watchdog = dotnet build (Join-Path $copy 'Tests\AstroHybrid.LinuxWatchdog.Tests\AstroHybrid.LinuxWatchdog.Tests.csproj') -c Release -p:UseSharedCompilation=false --disable-build-servers -nodeReuse:false 2>&1
        if ($LASTEXITCODE -ne 0) { $watchdog | Select-Object -Last 20; $failed = $true } else { Write-Host '   Linux watchdog test build ok' }
        $backend = dotnet build (Join-Path $copy 'Tests\AstroHybrid.LinuxBackend.Tests\AstroHybrid.LinuxBackend.Tests.csproj') -c Release -p:UseSharedCompilation=false --disable-build-servers -nodeReuse:false 2>&1
        if ($LASTEXITCODE -ne 0) { $backend | Select-Object -Last 20; $failed = $true } else { Write-Host '   Linux backend test build ok (it runs on Linux only)' }
    }
}
finally {
    dotnet build-server shutdown *> $null
    Remove-WorkFolder
}

$workTests = Join-Path $PSScriptRoot 'test_work_scripts.ps1'
if (-not $SkipWork -and (Test-Path -LiteralPath $workTests)) {
    Write-Host '== local build scripts against fixtures'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $workTests
    if ($LASTEXITCODE -ne 0) { $failed = $true }
}

if ($failed) { Write-Host 'FAILED'; exit 1 }
Write-Host 'OK'
