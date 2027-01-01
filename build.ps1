# Builds ninja-tui into output\: ninja-tui.dll and ninja-media.dll with their XML documentation, data\syntax, README.md,
# THIRD-PARTY-NOTICES.md, VERSION.txt and the demo (output\demo). The build outputs stay in ..\test\publish-tui (or $env:NINJA_TUI_BUILD_DIR).
# Usage: .\build.ps1   (Windows PowerShell 5.1 or PowerShell 7; .NET 10 SDK)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$art = $env:NINJA_TUI_BUILD_DIR
if (-not $art) {
    $art = Join-Path (Split-Path $root -Parent) 'test\publish-tui'
}
$out = Join-Path $root 'output'
# UI text is in Chicago title case (tools/caps/check.py): warns only, and is left out without a Python that runs
$ErrorActionPreference = 'Continue'
foreach ($name in 'python3', 'python', 'py') {
    if (-not (Get-Command $name -ErrorAction SilentlyContinue)) {
        continue
    }
    & $name -c 'import sys; sys.exit(0 if sys.version_info[0] == 3 else 1)' 2>$null
    if ($LASTEXITCODE -ne 0) {
        continue
    }
    & $name (Join-Path $root 'tools\caps\check.py')
    if ($LASTEXITCODE -ne 0) {
        Write-Warning 'UI text is not in title case (see the lines above)'
    }
    break
}
& git -C $root config core.hooksPath tools/githooks
$global:LASTEXITCODE = 0
$ErrorActionPreference = 'Stop'
& dotnet build (Join-Path $root 'ninja-tui.slnx') -c Release --artifacts-path $art -nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed ($LASTEXITCODE)"
}
if (Test-Path $out) {
    Remove-Item -Recurse -Force $out
}
New-Item -ItemType Directory $out | Out-Null
Copy-Item (Join-Path $art 'bin\ninja-tui\release\ninja-tui.dll') $out
Copy-Item (Join-Path $art 'bin\ninja-tui\release\ninja-tui.xml') $out
Copy-Item (Join-Path $root 'lib\ninja-media\ninja-media.dll') $out      # shipped together
Copy-Item (Join-Path $root 'lib\ninja-media\ninja-media.xml') $out
Copy-Item -Recurse (Join-Path $root 'data') (Join-Path $out 'data')
Copy-Item -Recurse (Join-Path $art 'bin\demo\release') (Join-Path $out 'demo')
Copy-Item (Join-Path $root 'README.md') $out
Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.md') $out
$version = ([xml](Get-Content (Join-Path $root 'src/ninja-tui.csproj'))).Project.PropertyGroup.Version
$commit = (& git -C $root rev-parse --short HEAD)
$stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm') + ' UTC'
[IO.File]::WriteAllText((Join-Path $out 'VERSION.txt'), "ninja-tui $version`r`ncommit $commit`r`nbuilt $stamp`r`n")
Write-Host "output\ filled: ninja-tui.dll, commit $commit"
