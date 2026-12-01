#Requires -Version 7
<#
.SYNOPSIS
Builds the winmm proxy, ddlib.dll and the test mod into build\. Can also deploy them and launch the game.

.EXAMPLE
tools/build.ps1 -Deploy -Launch
tools/build.ps1 -Deploy -Town
#>
param(
    # Copy the build into the game folder. Refuses while the game runs.
    [switch]$Deploy,
    # Start the game. Always skips the intro movie.
    [switch]$Launch,
    # Launch with -forcetown, which drops a loaded save's dungeon run and opens the hamlet. Load Slot 2 only.
    [switch]$Town,
    # The game folder.
    [string]$GameDir = 'F:\SteamLibrary\steamapps\common\DarkestDungeon'
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Build = Join-Path $Root 'build'
$Win64 = Join-Path $GameDir '_windows\win64'
New-Item -ItemType Directory -Force $Build | Out-Null

# NativeAOT needs vswhere, and the proxy needs mingw gcc. Add both to PATH if they are not on it.
if (-not (Get-Command vswhere -ErrorAction SilentlyContinue)) { $env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer' }
if (-not (Get-Command gcc -ErrorAction SilentlyContinue)) {
    $mingw = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\BrechtSanders.WinLibs*\mingw64\bin" -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $mingw) { throw 'gcc not found. Install it with: winget install BrechtSanders.WinLibs.POSIX.UCRT' }
    $env:PATH += ";$($mingw.FullName)"
}

# Runs one build step with its output in build\<log>. Shows the log tail and stops if it fails.
function Invoke-Step([string]$Name, [string]$LogName, [scriptblock]$Command) {
    Write-Host "== $Name"
    $log = Join-Path $Build $LogName
    & $Command *> $log
    if ($LASTEXITCODE -ne 0) {
        Get-Content $log -Tail 20
        throw "$Name failed, see build\$LogName"
    }
}

# Build all three outputs into build\. The proxy's exports are checked against System32 winmm.dll right after it builds.
Push-Location $Root
try {
    Invoke-Step 'winmm proxy' 'winmm.log' { gcc -O2 -Wall -shared -s -o build\winmm.dll src\winmm\winmm_proxy.c src\winmm\exports.S src\winmm\winmm.def -static-libgcc }
    Invoke-Step 'winmm exports' 'check.log' { python tools\check_winmm.py build\winmm.dll }
    Invoke-Step 'ddlib' 'ddlib.log' { dotnet publish src\DDLib -c Release -r win-x64 -o build\ddlib }
    Invoke-Step 'test mod' 'testmod.log' { dotnet publish tests\TestMod -c Release -r win-x64 -o build\testmod }
    # The MCP server, started from .mcp.json. Its exe is locked while an MCP client runs it, so restart the server there after a rebuild.
    Invoke-Step 'mcp server' 'mcp.log' { dotnet publish src\DDLib.Mcp -c Release -r win-x64 --self-contained false -o build\mcp }
}
finally {
    Pop-Location
}

# Copy the proxy and ddlib.dll next to Darkest.exe, and the test mod into the game's mods folder.
if ($Deploy) {
    if (Get-Process Darkest -ErrorAction SilentlyContinue) { throw 'Darkest is running. Close it before deploying.' }
    Write-Host "== deploy to $GameDir"
    Copy-Item (Join-Path $Build 'winmm.dll'), (Join-Path $Build 'ddlib\ddlib.dll') $Win64
    $modDir = Join-Path $GameDir 'mods\ddlib_testmod\ddlib'
    New-Item -ItemType Directory -Force $modDir | Out-Null
    Copy-Item (Join-Path $Build 'testmod\ddlib_testmod.dll') $modDir
    # The dev flag file turns on ddlib's dev pipe, which the MCP server talks to. Release installs never have it.
    New-Item -ItemType File -Force (Join-Path $GameDir 'ddlib.dev') | Out-Null
}

# Start the game from its root folder. SteamAppId lets it run without going through the Steam client.
if ($Launch -or $Town) {
    $gameArgs = @('-skipfeflowintro')
    if ($Town) {
        $gameArgs += '-forcetown'
        Write-Warning '-forcetown drops the loaded save''s dungeon run. Load Slot 2 only, never Slot 1.'
    }
    $env:SteamAppId = '262060'
    Write-Host "== launch $($gameArgs -join ' ')"
    Start-Process -FilePath (Join-Path $Win64 'Darkest.exe') -ArgumentList $gameArgs -WorkingDirectory $GameDir
    Write-Host "log: $(Join-Path $GameDir 'ddlib.log')"
}
