# Headless checks of the trophy feature: the launcher's code on synthetic packages (package, progress, list, settings,
# preview), the native notification model and host relay (compiled from the patches themselves, so a clean clone
# needs no build tree), and a scan that the temporary diagnostics are gone. Nothing from the game is used, no
# window opens and no sound plays. Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tests\test_trophies.ps1 [-Strict]
# -Strict turns a native check that cannot run (compiler missing) into a failure.
[CmdletBinding()]
param([switch]$Strict)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$skipped = New-Object 'System.Collections.Generic.List[string]'

$temp = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ("astrohybrid-trophy-tests-" + [Guid]::NewGuid().ToString('N'))))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
if (-not $temp.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or $temp.Length -le $tempRoot.Length + 10) { throw "refusing temp path $temp" }

# The text of a file a patch creates.
function Get-PatchAddedFile([string]$Patch, [string]$Path) {
    $lines = [IO.File]::ReadAllText($Patch).Replace("`r`n", "`n").Split("`n")
    $start = [Array]::IndexOf($lines, "diff --git a/$Path b/$Path")
    if ($start -lt 0) { throw "$Path is not in $(Split-Path $Patch -Leaf)" }
    $body = New-Object 'System.Collections.Generic.List[string]'
    $inHunk = $false
    for ($i = $start + 1; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        if ($line.StartsWith('diff --git ')) { break }
        if ($line.StartsWith('@@')) { $inHunk = $true; continue }
        if ($inHunk -and $line.StartsWith('+')) { $body.Add($line.Substring(1)) }
    }
    return ($body -join "`n") + "`n"
}

function Write-Extracted([string]$Patch, [string]$Path, [string]$Folder) {
    $target = Join-Path $Folder $Path
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    [IO.File]::WriteAllText($target, (Get-PatchAddedFile $Patch $Path), (New-Object Text.UTF8Encoding($false)))
    return $target
}

function Find-Tool([string[]]$Candidates) {
    foreach ($candidate in $Candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { return $candidate }
        $found = Get-Command $candidate -ErrorAction SilentlyContinue
        if ($found) { return $found.Source }
    }
    return $null
}

New-Item -ItemType Directory -Path $temp | Out-Null
try {
    # --- the temporary diagnostics must not come back
    $forbidden = @('DEBUG' + '_SAULO', 'ASTROHYBRID_DEBUG' + '_TROPHIES', 'DebugTro' + 'phies', 'SDLK_' + 'F5', 'RequestDebug' + 'Preview')
    $scan = @(
        'Source\anyps5\0041-*.patch', 'Source\kyty-hybrid\0098-*.patch', 'Docs\TROPHIES.md', 'README.md',
        'AstroHybrid.App\Services\Trophies\*.cs', 'AstroHybrid.App\ViewModels\TrophiesViewModel.cs', 'AstroHybrid.App\Views\Troph*',
        'AstroHybrid.App.Avalonia\Views\Troph*', 'AstroHybrid.App\Services\LauncherService.cs', 'AstroHybrid.App.Avalonia\Services\Backend.cs',
        'Tests\TrophyTests.cs', 'work\build.ps1', 'work\kyty-features.ps1'
    ) | ForEach-Object { Get-ChildItem -Path (Join-Path $root $_) -File -ErrorAction SilentlyContinue }
    $hits = @()
    foreach ($file in $scan) {
        $text = [IO.File]::ReadAllText($file.FullName)
        foreach ($word in $forbidden) { if ($text.Contains($word)) { $hits += "$($file.Name): $word" } }
    }
    if ($hits.Count -gt 0) { throw "temporary trophy diagnostics are still present: $($hits -join '; ')" }
    Write-Output "no temporary trophy diagnostics in $(@($scan).Count) files"

    # --- launcher code
    $roslyn = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio', 'C:\Program Files (x86)\Microsoft Visual Studio' -Recurse -Filter csc.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like '*\MSBuild\Current\Bin\Roslyn\csc.exe' } | Select-Object -First 1
    if ($null -eq $roslyn) { throw 'Roslyn csc.exe not found (install the Visual Studio .NET desktop build tools)' }
    $bin = Join-Path $temp 'bin'
    New-Item -ItemType Directory -Path $bin | Out-Null
    $nuget = Join-Path $env:USERPROFILE '.nuget\packages'
    foreach ($package in 'system.text.json', 'microsoft.bcl.asyncinterfaces', 'system.buffers', 'system.memory', 'system.numerics.vectors',
                         'system.runtime.compilerservices.unsafe', 'system.text.encodings.web', 'system.threading.tasks.extensions', 'system.valuetuple') {
        $dll = Get-ChildItem (Join-Path $nuget $package) -Recurse -Filter ($package + '.dll') -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\lib\\(net462|net461|net47|net48|netstandard2\.0)\\' } | Sort-Object { [version]($_.FullName -replace '^.*\\packages\\[^\\]+\\([^\\]+)\\.*$', '$1') } | Select-Object -Last 1
        if ($null -eq $dll) { throw "$package is not in the NuGet cache; run 'dotnet restore AstroHybrid.App' once" }
        Copy-Item $dll.FullName $bin
    }
    $redirects = foreach ($dll in Get-ChildItem $bin -Filter *.dll) {
        $name = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName)
        $token = ($name.GetPublicKeyToken() | ForEach-Object { $_.ToString('x2') }) -join ''
        "<dependentAssembly><assemblyIdentity name=`"$($name.Name)`" publicKeyToken=`"$token`" culture=`"neutral`"/><bindingRedirect oldVersion=`"0.0.0.0-$($name.Version)`" newVersion=`"$($name.Version)`"/></dependentAssembly>"
    }
    Set-Content (Join-Path $bin 'TrophyTests.exe.config') "<configuration><runtime><assemblyBinding xmlns=`"urn:schemas-microsoft-com:asm.v1`">$($redirects -join '')</assemblyBinding></runtime></configuration>"
    $refs = Get-ChildItem $bin -Filter *.dll | ForEach-Object { "/r:$($_.FullName)" }
    $sources = @(
        'AstroHybrid.App\Services\Trophies\TrophyPackage.cs',
        'AstroHybrid.App\Services\Trophies\TrophyProgress.cs',
        'AstroHybrid.App\Services\Trophies\TrophyCatalog.cs',
        'AstroHybrid.App\Services\Trophies\TrophyNotificationOptions.cs',
        'AstroHybrid.App\Services\Trophies\TrophyNotifications.cs',
        'AstroHybrid.App\Services\RumbleSetting.cs',
        'AstroHybrid.App\Models\AppSettings.cs',
        'Tests\TrophyTests.cs'
    ) | ForEach-Object { Join-Path $root $_ }
    & $roslyn.FullName /nologo /target:exe /langversion:latest /nullable:enable /warnaserror+ /nowarn:1701,1702 "/out:$bin\TrophyTests.exe" $refs $sources
    if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
    $data = Join-Path $temp 'data'
    New-Item -ItemType Directory -Path $data | Out-Null
    & "$bin\TrophyTests.exe" $data
    if ($LASTEXITCODE -ne 0) { throw "trophy checks failed ($LASTEXITCODE)" }

    # --- Kyty notification model, extracted from the patch
    $kytyPatch = (Get-ChildItem (Join-Path $root 'Source\kyty-hybrid') -Filter '0*-feat-hybrid-trophy-notifications-*.patch' | Select-Object -First 1).FullName
    $vcvars = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio' -Recurse -Filter vcvars64.bat -ErrorAction SilentlyContinue | Select-Object -First 1
    $clang = if ($vcvars) { Join-Path (Split-Path (Split-Path (Split-Path $vcvars.FullName))) 'Tools\Llvm\x64\bin\clang-cl.exe' }
    if ($clang -and (Test-Path -LiteralPath $clang)) {
        $kyty = Join-Path $temp 'kyty'
        [void](Write-Extracted $kytyPatch 'src/hybrid/trophies/astroTrophyNotice.h' $kyty)
        $test = Write-Extracted $kytyPatch 'tests/AstroTrophyNoticeTests.cpp' $kyty
        $exe = Join-Path $bin 'astro_trophy_notice_tests.exe'
        cmd /c "`"$($vcvars.FullName)`" >nul 2>nul && `"$clang`" /nologo /std:c++20 /EHsc /O2 /W4 /WX /DASTRO_STANDALONE `"/I$kyty\src`" `"$test`" `"/Fo$bin\astro_notice.obj`" `"/Fe$exe`""
        if ($LASTEXITCODE -ne 0) { throw 'AstroTrophyNoticeTests does not compile' }
        & $exe
        if ($LASTEXITCODE -ne 0) { throw 'AstroTrophyNoticeTests failed' }
        $managed = Join-Path $root 'work\kyty\src'
        if (Test-Path -LiteralPath (Join-Path $managed 'src\hybrid\trophies\astroTrophyNotice.h')) {
            $exe = Join-Path $bin 'astro_trophy_notice_abi_tests.exe'
            cmd /c "`"$($vcvars.FullName)`" >nul 2>nul && `"$clang`" /nologo /std:c++20 /EHsc /O2 /W4 /WX `"/I$managed\src`" `"$test`" `"/Fo$bin\astro_notice_abi.obj`" `"/Fe$exe`""
            if ($LASTEXITCODE -ne 0) { throw 'AstroTrophyNoticeTests (with the ABI header) does not compile' }
            & $exe
            if ($LASTEXITCODE -ne 0) { throw 'AstroTrophyNoticeTests (with the ABI header) failed' }
        } else { $skipped.Add('Kyty ABI 1.6 layout checks need the patched work\kyty\src (run work\build.ps1); the Kyty build asserts the same layout at compile time') }
    } else { $skipped.Add('AstroTrophyNoticeTests: clang-cl (Visual Studio LLVM) not found') }

    # --- host relay, extracted from the patch
    $hostPatch = (Get-ChildItem (Join-Path $root 'Source\anyps5') -Filter '0*-feat-libAstroHybridHost-forward-trophy-unlocks-*.patch' | Select-Object -First 1).FullName
    $gcc = Find-Tool @((Join-Path $root 'Tools\winlibs\mingw64\bin\g++.exe'), 'g++.exe')
    if ($gcc) {
        $anyps5 = Join-Path $temp 'anyps5'
        [void](Write-Extracted $hostPatch 'core/libs/prx/libAstroHybridHost/include/TrophyRelay.hpp' $anyps5)
        $test = Write-Extracted $hostPatch 'core/libs/prx/libAstroHybridHost/tests/TrophyRelay.cpp' $anyps5
        $exe = Join-Path $bin 'trophy_relay_tests.exe'
        $env:PATH = (Split-Path $gcc) + ';' + $env:PATH
        & $gcc -std=c++20 -O1 -Wall -Wextra -Werror "-I$anyps5\core\libs" $test -o $exe -static
        if ($LASTEXITCODE -ne 0) { throw 'TrophyRelay test does not compile' }
        & $exe
        if ($LASTEXITCODE -ne 0) { throw 'TrophyRelay test failed' }
    } else { $skipped.Add('TrophyRelay test: g++ not found') }

    # Direct unlocks with statistics this port does not support, against the built AnyPS5 libraries.
    $build = Join-Path $root 'Build\anyps5'
    $implib = Join-Path $build 'core\libs\libs\implib'
    $exitShim = Join-Path $build 'CMakeFiles\anyps5_windows_test_exit.dir\cmake\WindowsTestExit.cpp.obj'
    $headers = Join-Path $root 'Tools\AnyPS5\core\libs\prx\libSceNpTrophy2\include\Api.hpp'
    if ($gcc -and (Test-Path -LiteralPath (Join-Path $implib 'liblibSceNpUniversalDataSystem.dll.a')) -and (Test-Path -LiteralPath $exitShim) -and (Test-Path -LiteralPath $headers)) {
        $test = Write-Extracted $hostPatch 'core/libs/tests/GuestNpTrophyUnsupportedStats.cpp' $anyps5
        $exe = Join-Path $bin 'unsupported_stats_tests.exe'
        & $gcc -DAPS5_ENABLE_TIMING_LOG=0 "-I$(Join-Path $root 'Tools\AnyPS5\core\libs')" -O1 -Wall -Wextra -Werror -std=gnu++20 -fno-asynchronous-unwind-tables '-Wl,--wrap=main' $exitShim $test -o $exe `
            (Join-Path $implib 'liblibSceNpUniversalDataSystem.dll.a') (Join-Path $implib 'liblibSceNpTrophy2.dll.a') (Join-Path $implib 'liblibc.dll.a') -lkernel32 -ladvapi32
        if ($LASTEXITCODE -ne 0) { throw 'the unsupported statistics test does not compile' }
        & (Join-Path (Split-Path $gcc) 'objcopy.exe') --rename-section .eh_frame=.ehfram --rename-section .eh_fram=.ehfram $exe
        $work = Join-Path $temp 'unsupported-stats'
        New-Item -ItemType Directory -Path $work | Out-Null
        $savedPath = $env:PATH
        $env:PATH = (Join-Path $build 'core\libs\libs\unpatched') + ';' + $env:PATH
        Push-Location $work
        try {
            $ErrorActionPreference = 'Continue'
            $output = & $exe 2>&1
            $code = $LASTEXITCODE
            $ErrorActionPreference = 'Stop'
        }
        finally { Pop-Location; $env:PATH = $savedPath }
        if ($code -ne 0 -or -not ($output -match 'Trophy unsupported statistic tests passed')) { throw "the unsupported statistics test failed ($code): $($output | Select-Object -Last 3)" }
        Write-Output 'Trophy unsupported statistic tests passed'
    } else { $skipped.Add('the unsupported statistics test needs the built AnyPS5 libraries (run work\build.ps1 once)') }

    foreach ($line in $skipped) { Write-Output "SKIPPED: $line" }
    if ($Strict -and $skipped.Count -gt 0) { throw "$($skipped.Count) native check(s) skipped under -Strict" }
}
finally {
    if ((Test-Path -LiteralPath $temp) -and $temp.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
