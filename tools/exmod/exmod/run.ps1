# Running the game against this checkout: a client to play in, a dedicated server to host, a headless
# boot that proves the mods load, and the staging step all three share.
#
#   exmod client    the game client with the built mods
#   exmod server    a dedicated server with the built mods
#   exmod smoke     boot a server, verify it, stop it
#   exmod scenario  boot a server, run live scenarios on it, stop it
#   exmod stage     copy built mods into a Mods folder
#   exmod logs      the newest client or server log

#region shared

# The environment variable the live mod's scenario and probe commands need set to 1; every server and
# client this launcher starts gets it.
$LiveSwitch = 'EXMOD_LIVE'

# The live mod's project when the manifest names one and $Version is the current series, the only one
# it targets; else $null.
function Get-RunLiveProject([string]$Version) {
  if ($Version -ne $CurrentGameVersion -or -not (Get-ExmodManifest).PSObject.Properties['live']) { return $null }
  return Get-ExmodLiveProject
}

# Where `exmod stage`'s zero-argument rung, and client/server after it, land the mods for one game
# series: the flat bin/Mods for the current series, or a series-suffixed sibling for an older one, so
# two series never overwrite each other's staged copy.
function Get-StageDest([string]$Version) {
  if ($Version -eq $CurrentGameVersion) { return Join-Path $RepoRoot 'bin/Mods' }
  return Join-Path $RepoRoot "bin/Mods-$Version"
}

# Built mod output for one game series, what every run command's "no mods named" rung uses: each
# mod's bin/$Configuration/Mods/mod, building first unless $NoBuild. The mods are those of
# Get-ExmodRunTargets, without the samples for an older series, then the live mod
# (Get-RunLiveProject), then the dependency mods.
function Get-RunModDirs([string]$Version, [string]$Configuration, [switch]$NoBuild, [switch]$Samples) {
  $targets = Get-ExmodRunTargets -Samples:$Samples
  $sampleIds = @((Get-ExmodSamples).Keys)
  # A sample only ever targets the current series (see samples/*/*.csproj), so it drops out here the
  # same way `exmod build` skips it.
  $mods = @($targets.Keys | Where-Object { $Version -eq $CurrentGameVersion -or $_ -notin $sampleIds })

  $outputDir = {
    param([string]$mod)
    return Join-Path (Split-Path $targets[$mod] -Parent) "bin/$Configuration/Mods/mod"
  }

  $live = Get-RunLiveProject $Version
  $liveDir = if ($live) { Join-Path (Split-Path $live -Parent) "bin/$Configuration/Mods/mod" }

  $missing = @($mods | Where-Object { -not (Test-Path (Join-Path (& $outputDir $_) 'modinfo.json')) })
  if ($live -and -not (Test-Path (Join-Path $liveDir 'modinfo.json'))) { $missing += Get-ScenarioModId (Split-Path $live -Parent) }
  if ($NoBuild) {
    if ($missing) {
      throw "Not built for $Version ($Configuration): $($missing -join ', '). Drop -NoBuild, or run 'exmod build $Version' first."
    }
  } else {
    # An incremental build every time, so a staged mod is never older than its source; the build's
    # console lines go to the host and only the directories below are this function's output.
    Write-Host "Building $Version ..."
    Invoke-Build @($Version, '-Configuration', $Configuration) | Out-Host
    if ($live) {
      Reset-ForeignBuildState (Split-Path $live -Parent)
      & (Resolve-DotnetHost @($Version)) build $live -f $GameTfms[$Version] -c $Configuration -clp:ErrorsOnly | Out-Host
      if ($LASTEXITCODE -ne 0) { throw "Build of $live failed." }
    }
  }

  $ownDirs = @($mods | ForEach-Object { & $outputDir $_ })
  # Runtime dependencies this repo does not build itself (see Resolve-DependencyMods, exmod.ps1) -
  # appended after the repo's own mods, the same order `provision mods` prints them in.
  $depDirs = @((Resolve-DependencyMods $Configuration $targets) | ForEach-Object { $_.Path })
  return @($ownDirs + @($liveDir | Where-Object { $_ }) + $depDirs)
}

# Copies mod directories into $Dest, one subfolder per mod named for its own modid (read from
# modinfo.json, never guessed from the path - a built mod's output folder is always literally named
# "mod"). Shared by stage's zero-argument rung and by client/server, so all three land on an
# identical layout.
function Publish-ModDirs([string[]]$ModDirs, [string]$Dest) {
  if (Test-Path $Dest) { Remove-Item -Recurse -Force $Dest }
  New-Item -ItemType Directory -Force -Path $Dest | Out-Null
  foreach ($m in $ModDirs) {
    $modinfo = $null
    try {
      $modinfo = Get-Content (Join-Path $m 'modinfo.json') -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    } catch { }
    if (-not $modinfo -or -not $modinfo.modid) { throw "$m/modinfo.json has no modid to stage under." }
    Copy-Item -Recurse -Force -Path $m -Destination (Join-Path $Dest $modinfo.modid)
    Write-Host "Staged '$($modinfo.modid)' from $m"
  }
  Write-Host "Staged $($ModDirs.Count) mod(s) into $Dest"
}

# The build-and-stage step client and server share: builds (unless -NoBuild) and stages the default
# mods (the sample set with $Samples), or the explicit -Mods folders instead, into that series' Mods folder. Returns the folder to
# pass as --addModPath.
function Publish-RunMods([string]$Version, [string]$Configuration, [string]$ModsOpt, [bool]$NoBuild, [bool]$Samples = $false) {
  $dest = Get-StageDest $Version
  $modDirs = if ($ModsOpt) { Resolve-ModDirs @($ModsOpt -split ',') }
  else { Get-RunModDirs $Version $Configuration -NoBuild:$NoBuild -Samples:$Samples }
  if (-not $modDirs) { throw "No mods found to stage." }
  Publish-ModDirs $modDirs $dest
  return $dest
}

# The series a run command was given, as positional [latest|<series>] rather than smoke's
# -Version option - 'all' makes no sense for something that launches one game.
function Resolve-RunVersion([string]$Spec) {
  if ($Spec -eq 'latest') { return $CurrentGameVersion }
  if ($GameTfms.Contains($Spec)) { return $Spec }
  throw "Unknown version '$Spec'. Use latest or one of: $($GameTfms.Keys -join ', ')."
}

#endregion
#region client

# The first usable $Kind install for $Version among Get-GameInstallCandidates (exmod.ps1), or $null,
# without provisioning one - the same test Resolve-GameInstall applies, duplicated here because
# `client` must never let that helper's own auto-provisioning reach the network before -Provision
# says so. -SlotOnly looks in the user store's client slot alone, for a checkout on a network share
# whose in-tree installs cannot run from there.
function Find-UsableGameInstall([string]$Version, [string]$Kind, [switch]$SlotOnly) {
  $slug = ($Version -split '\.')[0..1] -join '.'
  $entry = if ($Kind -eq 'server') { 'VintagestoryServer.dll' } else { 'Vintagestory.dll' }
  $candidates = if ($SlotOnly) { @(Get-ClientSlot $slug) } else { Get-GameInstallCandidates $slug $Kind }
  foreach ($c in $candidates) {
    if (-not (Test-Path (Join-Path $c $entry))) { continue }
    if (Test-Path (Get-NativeMarker $c)) { return $c }
  }
  return $null
}

# A data folder the game has never written starts fullscreen. A fresh folder gets a windowed,
# vsync-off settings file, so a debug session keeps the editor in reach; the game fills in every
# other setting itself and an existing file is never touched.
function Initialize-ClientSettings([string]$DataPath) {
  $settings = Join-Path $DataPath 'clientsettings.json'
  if (Test-Path $settings) { return }
  New-Item -ItemType Directory -Force -Path $DataPath | Out-Null
  Set-Content -Path $settings -Value '{ "intSettings": { "gameWindowMode": 0, "vsyncMode": 0 } }'
}

# What `client -DryRun` prints: the program, each argument, then each environment variable the
# launch would set as NAME=value, one per line.
function Write-ClientLaunch([string]$Program, [string[]]$Arguments, [System.Collections.IDictionary]$Environment) {
  Write-Host "program: $Program"
  foreach ($a in $Arguments) { Write-Host "arg: $a" }
  foreach ($k in $Environment.Keys) { Write-Host "env: $k=$($Environment[$k])" }
}

# What `client -DryRun` prints ahead of the launch: one "mod: <name>" line per -Mods entry, else per
# mod of the set it would stage for $Version.
function Write-ClientMods([string]$Version, [string]$ModsOpt, [bool]$Samples) {
  $names = if ($ModsOpt) { $ModsOpt -split ',' }
  else {
    (Get-ExmodRunTargets -Samples:$Samples).Keys
    $live = Get-RunLiveProject $Version
    if ($live) { Get-ScenarioModId (Split-Path $live -Parent) }
  }
  foreach ($name in $names) { Write-Host "mod: $name" }
}

# Prints $Message as one red line and exits 1.
function Stop-Client([string]$Message) {
  Write-Host $Message -ForegroundColor Red
  exit 1
}

# The pwsh.exe arguments that run this tools checkout's `provision game -Version $Version -Kind
# client` on Windows against this repository, the script and the repository named by their Windows
# paths; -Force is passed on. WSL only.
function Get-WindowsClientProvisionArgs([string]$Version, [switch]$Force) {
  $provisionArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Convert-WslPath -ToWindows (Join-Path $ToolsRoot 'exmod.ps1')),
    '-RepoRoot', (Convert-WslPath -ToWindows $RepoRoot), 'provision', 'game', '-Version', $Version, '-Kind', 'client')
  if ($Force) { $provisionArgs += '-Force' }
  return $provisionArgs
}

# Installs the Windows client for $Version into Windows' user store by running
# Get-WindowsClientProvisionArgs in Windows' pwsh.exe, its output passed to the host. Stops with one
# line when Windows has no pwsh.exe, and exits with the provision's exit code when it fails. WSL only.
function Invoke-WindowsClientProvision([string]$Version, [switch]$Force) {
  $pwshWin = Get-WindowsProgram 'pwsh.exe'
  if (-not $pwshWin) {
    Stop-Client 'exmod: Windows has no pwsh.exe on its PATH; install PowerShell 7 for Windows (winget install Microsoft.PowerShell) to provision the Windows client.'
  }
  Write-Host "Provisioning a Windows client install for $Version ..."
  & (Convert-WslPath $pwshWin) @(Get-WindowsClientProvisionArgs $Version -Force:$Force) | Out-Host
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# `client` from a WSL distro with interop: the Windows client's Vintagestory.exe from Windows' user
# store, on Windows' .NET runtime, on data and logs in that store's data/default, with the mods
# built and staged on the Linux side and passed as their \\wsl.localhost path. Registers the
# high-performance GPU for that exe before the launch (Register-ClientGpuPreference). Stops with one
# line when Windows has no readable %LOCALAPPDATA%, no dotnet, or no client and -Provision is not
# given; with -Provision a missing client is installed by Invoke-WindowsClientProvision, and a
# missing pwsh.exe stops it the same way. $DataOpt is a Windows path or a Linux one. Exits with the
# game's exit code; returns after printing under -DryRun.
function Invoke-WindowsClientFromWsl([string]$Version, [string]$Configuration, [string]$ModsOpt,
  [bool]$NoBuild, [string]$DataOpt, [bool]$Provision, [bool]$DryRun, [bool]$KeepConfig = $false, [bool]$Samples = $false) {
  $store = Get-WindowsUserStore
  if (-not $store) { Stop-Client 'exmod: Windows %LOCALAPPDATA% could not be read through cmd.exe; pass -Linux to run the Linux client.' }
  $dotnetWin = Get-WindowsProgram 'dotnet'
  if (-not $dotnetWin) {
    Stop-Client "exmod: Windows has no dotnet on its PATH; install the .NET $($GameRuntimeMajors[$Version]) runtime for Windows (https://dot.net), or pass -Linux."
  }

  $slot = "$store\game\$Version"
  $slotLinux = Convert-WslPath $slot
  $usable = { (Test-Path (Join-Path $slotLinux 'Vintagestory.exe')) -and (Test-Path (Join-Path $slotLinux 'Lib/e_sqlite3.dll')) }
  if (-not (& $usable)) {
    if (-not $Provision -or $DryRun) {
      $script = Convert-WslPath -ToWindows (Join-Path $ToolsRoot 'exmod.ps1')
      $repo = Convert-WslPath -ToWindows $RepoRoot
      Stop-Client "exmod: no Windows client for $Version in $slot. Provision one with: exmod client -Provision, or on Windows: pwsh.exe -NoProfile -ExecutionPolicy Bypass -File '$script' -RepoRoot '$repo' provision game -Version $Version -Kind client"
    }
    Invoke-WindowsClientProvision $Version
    if (-not (& $usable)) { Stop-Client "exmod: provisioning completed but no usable Windows client was found in $slot." }
  }

  $modsDest = if ($DryRun) { Get-StageDest $Version } else { Publish-RunMods $Version $Configuration $ModsOpt $NoBuild $Samples }
  $dataWin = if (-not $DataOpt) { "$store\data\$(Get-ExmodProfile)" }
  elseif ($DataOpt -match '^[A-Za-z]:[\\/]') { $DataOpt }
  else { Convert-WslPath -ToWindows $DataOpt }
  Reset-DevConfig (Convert-WslPath $dataWin) -Keep:$KeepConfig -DryRun:$DryRun
  if (-not $DryRun) { Initialize-ClientSettings (Convert-WslPath $dataWin) }

  $exe = "$slot\Vintagestory.exe"
  $program = Convert-WslPath $exe
  $gameArgs = @('--tracelog', '--dataPath', $dataWin,
    '--logPath', "$dataWin\Logs\$(Split-Path $RepoRoot -Leaf)", '--addModPath', (Convert-WslPath -ToWindows $modsDest))
  if ($DryRun) {
    Write-ClientMods $Version $ModsOpt $Samples
    Write-ClientLaunch $program $gameArgs @{ $LiveSwitch = '1' }
    Register-ClientGpuPreference $exe -DryRun
    return
  }
  Register-ClientGpuPreference $exe
  # A Windows program sees a distro's variable only when WSLENV names it.
  Set-Item "env:$LiveSwitch" '1'
  $env:WSLENV = (@("$env:WSLENV" -split ':' | Where-Object { $_ -and ($_ -split '/')[0] -ne $LiveSwitch }) + $LiveSwitch) -join ':'
  Write-Step "Launching the Windows client ($Version)"
  & $program @gameArgs
  exit $LASTEXITCODE
}

# Launches the real client in the foreground with this checkout's mods loaded, passing its exit
# code straight through. Builds and stages first unless -NoBuild. Never provisions a client on its
# own - the archive is about a gigabyte - unless -Provision is given; otherwise it prints the exact
# command to fetch one and exits 1. -DryRun prints the launch (Write-ClientLaunch) and returns
# without building, staging, seeding settings, provisioning .NET or starting anything; a series
# whose runtime the system dotnet lacks prints the .dotnet muxer it would provision.
#
# In WSL with interop and without -Linux, the Windows client runs (Invoke-WindowsClientFromWsl). On
# Windows the program is the install's Vintagestory.exe, the game's apphost, with the
# high-performance GPU registered for it first (Register-ClientGpuPreference). A checkout on a WSL
# share (Get-WslShare) stages inside the distro unless -NoBuild, -DryRun or -Mods, and runs the
# client from the user store's slot on the staged folder's share path on the system .NET runtime;
# when that lacks the series' runtime it stops with one line.
function Invoke-Client([string[]]$Argv) {
  $positional = @(Get-Positional $Argv @('-Configuration', '-Mods', '-DataPath') @('-NoBuild', '-Provision', '-Software', '-DryRun', '-Linux', '-KeepConfig', '-Samples'))
  $versionArg = if ($positional.Count -gt 0) { $positional[0] } else { 'latest' }
  $version = Resolve-RunVersion $versionArg

  $configuration = Get-Opt $Argv '-Configuration' 'Debug'
  $modsOpt = Get-Opt $Argv '-Mods' $null
  $noBuild = Get-Flag $Argv '-NoBuild'
  $dataOpt = Get-Opt $Argv '-DataPath' $null
  $provision = Get-Flag $Argv '-Provision'
  $software = Get-Flag $Argv '-Software'
  $dryRun = Get-Flag $Argv '-DryRun'
  $linux = Get-Flag $Argv '-Linux'
  $keepConfig = Get-Flag $Argv '-KeepConfig'
  $samples = Get-Flag $Argv '-Samples'

  if (-not $OnWindows -and -not $IsMacOS -and -not $linux) {
    if (Test-WslInterop) {
      Invoke-WindowsClientFromWsl $version $configuration $modsOpt $noBuild $dataOpt $provision $dryRun $keepConfig $samples
      return
    }
    if ($env:WSL_DISTRO_NAME) {
      Write-Host 'WSL interop is off (no /proc/sys/fs/binfmt_misc/WSLInterop), so the Linux client runs.'
    }
  }

  $dataPath = if ($dataOpt) { $dataOpt } else { Get-ClientDataPath }
  Reset-DevConfig $dataPath -Keep:$keepConfig -DryRun:$dryRun
  if (-not $dryRun) { Initialize-ClientSettings $dataPath }
  $share = if ($OnWindows) { Get-WslShare $RepoRoot } else { $null }

  $install = Find-UsableGameInstall $version 'client' -SlotOnly:([bool]$share)
  if (-not $install) {
    $provisionCmd = "exmod provision game -Version $version -Kind client"
    if (-not $provision -or $dryRun) {
      throw "No usable client install for $version on this platform.`nProvision one with: $provisionCmd`n(or pass -Provision to fetch it here now - it is about a gigabyte)."
    }
    Write-Host "Provisioning a client install for $version ..."
    Invoke-ProvisionGame @('-Version', $version, '-Kind', 'client')
    $install = Find-UsableGameInstall $version 'client' -SlotOnly:([bool]$share)
    if (-not $install) { throw "Provisioning completed but no usable client install was found for $version." }
  }

  if ($dryRun -or ($share -and -not $modsOpt)) {
    if ($share -and -not $modsOpt -and -not $noBuild -and -not $dryRun) {
      $code = Invoke-ExmodInWsl $share.Distro $share.LinuxPath (@('stage', '-Version', $version, '-Configuration', $configuration) + @(if ($samples) { '-Samples' }))
      if ($code -ne 0) { exit $code }
    }
    $modsDest = Get-StageDest $version
  }
  else { $modsDest = Publish-RunMods $version $configuration $modsOpt $noBuild $samples }

  $launchEnv = [ordered]@{ $LiveSwitch = '1' }
  if ($share) {
    # The share's .dotnet belongs to the distro, so nothing is provisioned into it for Windows.
    $missing = @(Get-MissingRuntimeMajors @($version))
    if ($missing.Count -gt 0) {
      Stop-Client "exmod: Windows has no .NET $($missing -join ', ') runtime; install it for Windows (https://dot.net)."
    }
  }
  # The system dotnet muxer ignores DOTNET_ROOT; the game only sees .dotnet's runtimes when both the
  # host and this variable point there, same as .vscode/launch.json sets it for the debugger. The
  # Windows apphost reads the variable alone.
  $dotnet = Resolve-DotnetHost @($version) -NoProvision:$dryRun
  $dotnetDir = Get-ExmodDotnetDir
  if ($dotnet -eq (Join-Path $dotnetDir "dotnet$ExeSuffix")) {
    $launchEnv['DOTNET_ROOT'] = $dotnetDir
  }
  if (-not $OnWindows -and -not $IsMacOS) {
    # GLFW's Wayland backend cannot place the cursor, which mouse look needs; a display name no
    # compositor answers to sends GLFW to X11, which XWayland serves.
    $launchEnv['WAYLAND_DISPLAY'] = 'none'
  }
  if ($software) {
    # Mesa's software rasterizer, for a GPU driver that hangs the game (WSLg's D3D12 layer in Mesa
    # 26.2 locks up on the first settings screen).
    $launchEnv['LIBGL_ALWAYS_SOFTWARE'] = '1'
    $launchEnv['GALLIUM_DRIVER'] = 'llvmpipe'
  }

  $gameArgs = @('--tracelog', '--dataPath', $dataPath, '--logPath', (Get-ClientLogPath $dataPath),
    '--addModPath', $modsDest)
  if ($OnWindows) { $program = [System.IO.Path]::GetFullPath((Join-Path $install 'Vintagestory.exe')) }
  else {
    $program = $dotnet
    $gameArgs = @((Join-Path $install 'Vintagestory.dll')) + $gameArgs
  }
  if ($dryRun) {
    Write-ClientMods $version $modsOpt $samples
    Write-ClientLaunch $program $gameArgs $launchEnv
    if ($OnWindows) { Register-ClientGpuPreference $program -DryRun }
    return
  }
  foreach ($k in $launchEnv.Keys) { Set-Item "env:$k" $launchEnv[$k] }
  if ($OnWindows) { Register-ClientGpuPreference $program }
  Write-Step "Launching the client ($version)"
  & $program @gameArgs
  exit $LASTEXITCODE
}


Add-ExmodCommand -Group run -Name client -Summary 'build, stage and launch the client' -Action {
  param([string[]]$Argv) Invoke-Client $Argv
} -Detail @'
exmod client [latest|<series>] [-Configuration Debug] [-Mods <dir>[,...]] [-NoBuild]
             [-DataPath <path>] [-Provision] [-Software] [-Linux] [-KeepConfig] [-DryRun] [-Samples]

Builds this checkout's mods for the series (unless -NoBuild), stages them the way `exmod stage`
would, sets EXMOD_LIVE=1 and runs the real client in the foreground, passing its exit code through.
Never downloads a client on its own - the archive is about a gigabyte - unless -Provision is given;
otherwise it prints the exact `exmod provision game` command to run and exits 1.

The client and its data live in the user store: %LOCALAPPDATA%\exmod on Windows,
~/Library/Application Support/exmod on macOS, ~/.local/share/exmod on Linux. The client is the
folder the series' override variable names (VINTAGE_STORY, VINTAGE_STORY_121, VINTAGE_STORY_120),
else the store's game/<series>, else the nearest .game/<series>-client, .game/<series>-<platform>
or .game/<series> from the checkout upward. The data path is the store's data/default, shared by
every checkout and every generated launch configuration. Logs go to <data path>/Logs/<checkout
folder>, so two repositories keep separate logs.

In WSL with interop, the Windows client runs: the Vintagestory.exe in
%LOCALAPPDATA%\exmod\game\<series> on Windows' .NET runtime, data and logs in Windows' store, and
the mods built and staged in WSL, passed by their \\wsl.localhost path. -Provision installs a
missing Windows client through Windows' pwsh.exe. Without interop, or with -Linux, the Linux client
runs.

On Windows and from WSL, the program is the client's Vintagestory.exe, and before it starts the
high-performance GPU is registered for it under HKCU\Software\Microsoft\DirectX\UserGpuPreferences:
an exe with no value there gets GpuPreference=2;, a text value without a GpuPreference= entry gets
it appended, and a value that has one, or is not text, is left as it is. Without a preference,
Windows renders the game on the GPU driving the display, an integrated one on some machines.

On Windows, a checkout on a WSL share (\\wsl.localhost\<distro>\... or \\wsl$\<distro>\...) is
built and staged inside that distro (`exmod stage` there, unless -NoBuild, -DryRun or -Mods), and the
client runs from the store's game/<series> only, on Windows' own .NET runtime.

  -Mods       mod folder(s), or folder(s) of mod folders, instead of this repo's built mods and their
              resolved dependencies
  -Samples    the sample set (the samples and the mods they depend on) instead of this repo's mods
  -Seed       world seed, a whole number; written with the scenario serverconfig.json (loopback, admin
              default role) into the data path before the first boot
  -WorldType  standard or superflat (default standard when any world option is given)
  -WorldConfig  one WorldConfiguration entry, repeatable (iiexBulkOre=normal); true/false and whole
              numbers are written as such, anything else as text
              A world option on a data path that already holds a world (Saves/*.vcdbs) is refused.
  -NoBuild    skip the build step; the mods must already be built (on a WSL share: already staged)
  -DataPath   client data path (default: <store>/data/default)
  -Provision  fetch a client install for this series into the store, if none is usable yet
  -Software   Mesa's software renderer, for a GPU driver that hangs the game
  -Linux      in WSL, run the Linux client instead of the Windows one
  -KeepConfig skip the devConfig reset below for this start
  -DryRun     print the mods it would stage, the program, its arguments and the environment it would
              set, one per line (mod: , program: , arg: , env: ), then for a Windows client the GPU preference its exe holds
              or would get (gpu: ), and exit 0 without building, staging, provisioning .NET,
              registering or launching

When the exmod.workspace.json above the checkout holds "devConfig": "coded", each start first
renames <data path>/ModConfig/ex_values.json and ex_recipes.json to <name>.prev (an older .prev is
replaced), so the mods rewrite them from the code; one devConfig: line names each file, and -DryRun
prints it as "would set aside" and renames nothing. A "devValues" object in the same file is then written
as the new ex_values.json (one devConfig: line, "would write" under -DryRun). Without the key, or outside a workspace, nothing
changes. exmod server does the same on its data path.

Without -Mods, this repo's runtime dependency mods (see `exmod provision mods`) are staged after
its own, built or fetched first if needed.
'@

#endregion
#region server

# Boots a real dedicated server in the foreground with this checkout's mods loaded, and keeps it
# running until Ctrl+C stops it. Its data path is persistent by default rather than a scratch one,
# so a world survives between runs, and unlike smoke it never sends /stop or kills the process
# itself: it just runs in the foreground and lets Ctrl+C reach it the ordinary way, which is how
# the dedicated server saves and shuts down cleanly on its own.
function Invoke-Server([string[]]$Argv) {
  $positional = @(Get-Positional $Argv @('-Port', '-Configuration', '-Mods', '-DataPath', '-Seed', '-WorldType', '-WorldConfig') @('-NoBuild', '-KeepConfig', '-Samples'))
  $versionArg = if ($positional.Count -gt 0) { $positional[0] } else { 'latest' }
  $version = Resolve-RunVersion $versionArg

  $port = [int](Get-Opt $Argv '-Port' 42420)
  $configuration = Get-Opt $Argv '-Configuration' 'Debug'
  $modsOpt = Get-Opt $Argv '-Mods' $null
  $noBuild = Get-Flag $Argv '-NoBuild'
  $dataPath = Get-Opt $Argv '-DataPath' (Join-Path $RepoRoot '.gamedata/server')
  $seed = Get-Opt $Argv '-Seed' $null
  $worldType = Get-Opt $Argv '-WorldType' $null
  $worldPairs = @(Get-OptAll $Argv '-WorldConfig')
  $keepConfig = Get-Flag $Argv '-KeepConfig'
  $samples = Get-Flag $Argv '-Samples'
  if ($null -ne $seed -or $null -ne $worldType -or $worldPairs.Count -gt 0) {
    $world = Get-WorldServerConfig $seed $worldType $worldPairs
    Test-WorldDataPathFresh $dataPath
  }

  $serverDir = Resolve-SmokeServer $version
  $modsDest = Publish-RunMods $version $configuration $modsOpt $noBuild $samples
  Reset-DevConfig $dataPath -Keep:$keepConfig

  if ($world) {
    New-Item -ItemType Directory -Force -Path $dataPath | Out-Null
    $world | ConvertTo-Json -Depth 8 | Set-Content -Path (Join-Path $dataPath 'serverconfig.json')
  }

  Write-Step "Running the dedicated server ($version) on port $port"
  Set-Item "env:$LiveSwitch" '1'
  & dotnet (Join-Path $serverDir 'VintagestoryServer.dll') --dataPath $dataPath --addModPath $modsDest --port $port
  exit $LASTEXITCODE
}


Add-ExmodCommand -Group run -Name server -Summary 'build, stage and run a dedicated server' -Action {
  param([string[]]$Argv) Invoke-Server $Argv
} -Detail @'
exmod server [latest|<series>] [-Port <n>] [-Configuration Debug] [-Mods <dir>[,...]]
             [-NoBuild] [-KeepConfig] [-DataPath <path>] [-Seed <n>] [-WorldType standard|superflat]
             [-WorldConfig <key>=<value>]... [-Samples]

Builds this checkout's mods for the series (unless -NoBuild), stages them the way `exmod stage`
would, and runs a real dedicated server in the foreground until Ctrl+C stops it. Unlike `smoke`,
its data path is persistent by default, so a world survives between runs, and it binds the game's
own default port instead of smoke's deliberately odd one - this is the server you actually play on,
not a throwaway boot.

  -Port       port to listen on (default: 42420, the game's own default)
  -Mods       mod folder(s), or folder(s) of mod folders, instead of this repo's built mods and their
              resolved dependencies
  -Samples    the sample set (the samples and the mods they depend on) instead of this repo's mods
  -NoBuild    skip the build step; the mods must already be built
  -DataPath   persistent server data path (default: .gamedata/server)
  -KeepConfig skip the workspace's devConfig reset (see `exmod client`) for this start

Without -Mods, this repo's runtime dependency mods (see `exmod provision mods`) are staged after
its own, built or fetched first if needed.
'@

#endregion
#region smoke

# The first port a smoke boot tries: an unusual one, since a game the owner is actually playing on this
# machine binds the default 42420 (or whatever their own serverconfig.json says), and this must never
# collide with it. A run takes the first free port from here upward (Lock-ServerPorts).
$SmokePort = 42499

# How many ports a run considers, from its first candidate upward.
$ServerPortCandidates = 64

# The folder of the port reservation files, <port>.lock: $env:EXMOD_PORTS_DIR, else ~/.cache/exmod/ports.
function Get-ServerPortsDir {
  if ($env:EXMOD_PORTS_DIR) { return $env:EXMOD_PORTS_DIR }
  return Join-Path ([Environment]::GetFolderPath('UserProfile')) '.cache/exmod/ports'
}

# Whether TCP and UDP on 0.0.0.0:$Port can both be bound right now; each socket is closed at once.
function Test-ServerPortFree([int]$Port) {
  $tcp = $null
  $udp = $null
  try {
    $tcp = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $Port)
    $tcp.Start()
    $udp = [System.Net.Sockets.UdpClient]::new([System.Net.IPEndPoint]::new([System.Net.IPAddress]::Any, $Port))
    return $true
  }
  catch { return $false }
  finally {
    if ($tcp) { $tcp.Stop() }
    if ($udp) { $udp.Close() }
  }
}

# Reserves $Count ports from $Candidates, in order: a candidate is taken when its reservation file takes an
# exclusive lock without waiting and Test-ServerPortFree holds. Returns the reservation, whose Ports are the
# ports taken and which Unlock-ServerPorts releases; the OS releases it when the process dies. Throws "no
# free port among the <n> from <first>" when the candidates run out first.
function Lock-ServerPorts([int[]]$Candidates, [int]$Count) {
  $dir = Get-ServerPortsDir
  New-Item -ItemType Directory -Force -Path $dir | Out-Null
  $reservation = [pscustomobject]@{ Ports = [System.Collections.Generic.List[int]]::new(); Streams = [System.Collections.Generic.List[object]]::new() }
  foreach ($port in $Candidates) {
    if ($reservation.Ports.Count -ge $Count) { break }
    $stream = $null
    try {
      $stream = [System.IO.File]::Open((Join-Path $dir "$port.lock"), [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    }
    catch [System.IO.IOException] { continue }
    if (Test-ServerPortFree $port) {
      $reservation.Ports.Add($port)
      $reservation.Streams.Add($stream)
    }
    else { $stream.Dispose() }
  }
  if ($reservation.Ports.Count -lt $Count) {
    Unlock-ServerPorts $reservation
    throw "no free port among the $($Candidates.Count) from $($Candidates[0])"
  }
  return $reservation
}

# Releases the ports Lock-ServerPorts reserved; $null is accepted.
function Unlock-ServerPorts($Reservation) {
  if (-not $Reservation) { return }
  foreach ($stream in $Reservation.Streams) { $stream.Dispose() }
  $Reservation.Streams.Clear()
}

# The ports a smoke boot considers.
function Get-SmokePorts { return @($SmokePort..($SmokePort + $ServerPortCandidates - 1)) }

# Finds a working dedicated-server install for $version's slug: the series' override variable
# (Get-GameInstallOverride) when it names a folder holding VintagestoryServer.dll, else the nearest
# from $RepoRoot upward (".game/<slug>-server" first, since that is where Invoke-ProvisionGame redirects a server request
# away from an existing client that cannot serve it - see its header comment - then the plain
# ".game/<slug>"), provisioning one if neither is present. Returns the full path to the install
# directory.
function Resolve-SmokeServer([string]$version) {
  $slug = ($version -split '\.')[0..1] -join '.'
  $candidates = @(".game/$slug-server", ".game/$slug")
  $override = Get-GameInstallOverride $slug
  $find = {
    if ($override -and (Test-Path (Join-Path $override 'VintagestoryServer.dll'))) { return $override }
    foreach ($c in $candidates) {
      $hit = Find-ExmodAbove "$c/VintagestoryServer.dll"
      if ($hit) { return Split-Path $hit -Parent }
    }
    return $null
  }
  $found = & $find
  if ($found) { return $found }
  Write-Host "No dedicated-server install found for $version - provisioning one..."
  Invoke-ProvisionGame @('-Version', $version, '-Kind', 'server')
  $found = & $find
  if ($found) { return $found }
  throw "Provisioning completed but no VintagestoryServer.dll was found in $($candidates -join ' or ') above $RepoRoot."
}

# The mods every scratch server loads when none are named: the built mods of Get-ExmodRunTargets,
# then their runtime dependency mods (see Resolve-DependencyMods).
function Get-ScratchDefaultModDirs([switch]$Samples) {
  return @(Get-BuiltModDirs -Samples:$Samples) +
    @((Resolve-DependencyMods 'Debug' (Get-ExmodRunTargets -Samples:$Samples)) | ForEach-Object { $_.Path })
}

# Makes a scratch server's folder, .game/.<Tag>-<guid>, and fills it: each mod folder copied in under its
# modid (read from modinfo.json; a file that does not parse is copied under its folder name so the server
# reports it), each $DataCopies key copied into the data path at the relative path it maps to, and
# serverconfig.json written when $ServerConfig is given. Starts nothing; returns the handle the other
# scratch-server functions take.
function New-ScratchServer([string]$Tag, [string[]]$ModDirs, [System.Collections.IDictionary]$DataCopies = @{}, [System.Collections.IDictionary]$ServerConfig = $null) {
  $root = Join-Path $RepoRoot ".game/.$Tag-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
  $server = [pscustomobject]@{
    Root = $root
    Data = Join-Path $root 'data'
    Mods = Join-Path $root 'mods'
    Log  = Join-Path $root 'data/Logs/server-main.log'
    Proc = $null
    Port = $null
  }
  New-Item -ItemType Directory -Force -Path $server.Data, $server.Mods | Out-Null

  foreach ($m in $ModDirs) {
    # A modinfo.json broken enough that this can't even read it is exactly the kind of mistake the
    # smoke lane exists to catch, so it is copied in under its folder name regardless and left for the
    # real mod loader to report - not failed here, which would only ever say "some folder's modinfo.json
    # doesn't parse" instead of naming the mod and the game's own error.
    $modid = (Split-Path $m -Leaf)
    try {
      $modinfo = Get-Content (Join-Path $m 'modinfo.json') -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
      if ($modinfo.modid) { $modid = $modinfo.modid }
    } catch {
      Write-Host "Warning: $m/modinfo.json did not parse ($($_.Exception.Message)) - copying it in under '$modid' anyway so the server reports it." -ForegroundColor Yellow
    }
    Copy-Item -Recurse -Force -Path $m -Destination (Join-Path $server.Mods $modid)
  }

  foreach ($src in $DataCopies.Keys) {
    $dest = Join-Path $server.Data $DataCopies[$src]
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item -Recurse -Force -Path (Join-Path $src '*') -Destination $dest
  }
  if ($ServerConfig) {
    $ServerConfig | ConvertTo-Json -Depth 8 | Set-Content -Path (Join-Path $server.Data 'serverconfig.json')
  }
  return $server
}

# Boots the dedicated server in $ServerDir on $Port against a scratch server's folders. With $Quiet the
# server's console output is discarded, the log file being what callers read. $Environment is added to the
# server's own.
function Start-ScratchServer($Server, [string]$ServerDir, [int]$Port, [bool]$Quiet = $false, [System.Collections.IDictionary]$Environment = @{}) {
  # GLIBC_TUNABLES and MSBUILDDISABLENODEREUSE are already in $env: from the top of this script and
  # are inherited by the child unchanged; nothing extra to set here.
  $psi = [System.Diagnostics.ProcessStartInfo]::new()
  $psi.FileName = 'dotnet'
  foreach ($a in @(
      (Join-Path $ServerDir 'VintagestoryServer.dll'), '--dataPath', $Server.Data,
      '--addModPath', $Server.Mods, '--port', $Port
    )) { $psi.ArgumentList.Add($a) }
  $Server.Port = $Port
  $psi.Environment[$LiveSwitch] = '1'
  foreach ($key in $Environment.Keys) { $psi.Environment[$key] = [string]$Environment[$key] }
  $psi.RedirectStandardInput = $true
  $psi.RedirectStandardOutput = $Quiet
  $psi.UseShellExecute = $false
  $psi.WorkingDirectory = $ServerDir
  $Server.Proc = [System.Diagnostics.Process]::Start($psi)
  if ($Quiet) { $null = $Server.Proc.StandardOutput.BaseStream.CopyToAsync([System.IO.Stream]::Null) }
  $Server.Proc.StandardInput.AutoFlush = $true
}

# Waits up to $Timeout seconds for the started server to log that it is running; throws with the log's
# tail when it does not, adding "port <P> is in use now" when the server has exited and its port no longer binds.
function Wait-ScratchServer($Server, [int]$Timeout) {
  Write-Host "Waiting up to ${Timeout}s for the server to come up..."
  $deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
  $ready = $false
  while ([DateTime]::UtcNow -lt $deadline) {
    if ((Test-Path $Server.Log) -and (Select-String -Path $Server.Log -Pattern 'Dedicated Server now running' -Quiet)) {
      $ready = $true
      break
    }
    if ($Server.Proc.HasExited) { break }
    Start-Sleep -Seconds 1
  }
  if (-not $ready) {
    $tail = if (Test-Path $Server.Log) { Get-Content $Server.Log -Tail 60 } else { '(no log written)' }
    $busy = if ($Server.Proc.HasExited -and $Server.Port -and -not (Test-ServerPortFree $Server.Port)) { " port $($Server.Port) is in use now." } else { '' }
    throw "Server did not report ready within ${Timeout}s (exited: $($Server.Proc.HasExited)).$busy`n$($tail -join "`n")"
  }
}

# GiB a server's share of the memory budget is when exmod.json has no `serverMemoryGb`.
$ExmodDefaultServerMemoryGb = 4

# The GiB one booted server takes from the memory budget: exmod.json's `serverMemoryGb`, else 4. Throws
# `exmod.json: serverMemoryGb must be a whole number of GiB above 0` when the value is fractional, below 1 or not a number.
function Get-ExmodServerMemoryGb {
  $m = Get-ExmodManifest
  if (-not $m.PSObject.Properties['serverMemoryGb']) { return $ExmodDefaultServerMemoryGb }
  if (-not (Test-ExmodWholeGb $m.serverMemoryGb)) { throw "exmod.json: serverMemoryGb must be a whole number of GiB above 0" }
  return [int]$m.serverMemoryGb
}

# Prints the server's peak resident memory (VmHWM in /proc/<pid>/status, MB) beside $EstimateGb, the GiB its run took
# from the memory budget, then sends /stop and waits for the server to exit, killing it after 30 s. The peak line is
# left out where /proc has no status for the process.
function Stop-ScratchServer($Server, [int]$EstimateGb = 0) {
  $status = "/proc/$($Server.Proc.Id)/status"
  if (Test-Path -LiteralPath $status) {
    $m = [regex]::Match([System.IO.File]::ReadAllText($status), '(?m)^VmHWM:\s+(\d+) kB')
    if ($m.Success) {
      $estimate = if ($EstimateGb -gt 0) { " (estimate $EstimateGb GiB)" } else { '' }
      Write-Host ("server peak RSS {0:0} MB{1}" -f ([double]$m.Groups[1].Value / 1024), $estimate)
    }
  }
  $Server.Proc.StandardInput.WriteLine('/stop')
  if (-not $Server.Proc.WaitForExit(30000)) {
    Write-Host "Server did not exit after /stop within 30s - killing it."
    $Server.Proc.Kill($true)
    $Server.Proc.WaitForExit(10000) | Out-Null
  }
}

# Kills the server if it still runs, disposes it, and removes the scratch folder unless $KeepData, which
# prints where it is instead.
function Remove-ScratchServer($Server, [bool]$KeepData) {
  if ($Server.Proc -and -not $Server.Proc.HasExited) {
    try { $Server.Proc.Kill($true) } catch { }
  }
  if ($Server.Proc) { $Server.Proc.Dispose() }
  if (-not $KeepData) {
    Remove-Item -Recurse -Force $Server.Root -ErrorAction SilentlyContinue
  }
  else {
    Write-Host "Kept scratch data at $($Server.Root)"
  }
}

# Waits for a started smoke server, runs /exmod verify on it, stops it and prints its log's findings.
# Returns why the server failed, or $null when it passed.
function Test-SmokeServer($Server, [int]$Timeout, [int]$ServerGb) {
  try { Wait-ScratchServer $Server $Timeout } catch { return $_.Exception.Message }
  Write-Host ("Server is up at {0:HH:mm:ss}; running /exmod verify..." -f (Get-Date))

  $Server.Proc.StandardInput.WriteLine('/exmod verify')
  $verifyDeadline = [DateTime]::UtcNow.AddSeconds(120)
  while ([DateTime]::UtcNow -lt $verifyDeadline -and -not $Server.Proc.HasExited) {
    if (Select-String -Path $Server.Log -Pattern 'check\(s\) run, \d+ error\(s\) found\.' -Quiet) { break }
    Start-Sleep -Milliseconds 500
  }

  Stop-ScratchServer $Server $ServerGb

  $log = Get-Content $Server.Log -Raw
  Write-Host ""
  Write-Host "===== [exlib] notification lines ====="
  Select-String -Path $Server.Log -Pattern '\[exlib\]' | ForEach-Object { Write-Host $_.Line }
  Write-Host ""
  Write-Host "===== Error/Fatal lines ====="
  Select-String -Path $Server.Log -Pattern '\[Error\]|\[Fatal\]' | ForEach-Object { Write-Host $_.Line }

  $hasErrors = [bool](Select-String -Path $Server.Log -Pattern '\[Error\]|\[Fatal\]' -Quiet)
  $verifyMatch = [regex]::Match($log, '(\d+) check\(s\) run, (\d+) error\(s\) found\.')

  Write-Host ""
  if ($hasErrors) { return "the server log holds [Error] or [Fatal] line(s)." }
  if (-not $verifyMatch.Success) { return "/exmod verify printed no summary, so no loaded check ran." }
  $verifyErrors = [int]$verifyMatch.Groups[2].Value
  if ($verifyErrors -gt 0) { return "/exmod verify reported $verifyErrors error(s)." }
  return $null
}

# Boots a real dedicated server a mod set, waits for each to come up, runs /exmod verify and stops it -
# the zero-effort rung: no test code, just "does the server load this without erroring". The sets are
# the default mods and, where the manifest names samples, the sample set, booted side by side.
# The install lookup, the mod resolution and the scratch copies run under the build lock; the boots run
# with it free, on the first free ports from 42499 upward.
#
#   -Version <x.y>     game series to smoke against (default: the newest).
#   -Mods <dir>[,...]  mod folder(s) or folder(s)-of-mod-folders to load on one server instead of the sets.
#   -Samples           the sample set alone.
#   -Timeout N         seconds to wait for "Dedicated Server now running" (default 180).
#   -KeepData          don't delete the scratch dataPath/mods afterwards (for inspecting the failure).
function Invoke-Smoke([string[]]$Argv) {
  $version = Get-Opt $Argv '-Version' $CurrentGameVersion
  $modsOpt = Get-Opt $Argv '-Mods' $null
  $timeout = [int](Get-Opt $Argv '-Timeout' 180)
  $keepData = Get-Flag $Argv '-KeepData'
  $samplesOnly = Get-Flag $Argv '-Samples'

  $stage = @{ Servers = [ordered]@{} }
  $reservation = $null
  $memory = $null
  try {
    if (-not $modsOpt -and -not (Get-ExmodBuildTargets).Count) {
      Write-Host "no mods in this repository: smoke skipped"
      return
    }
    Invoke-WithBuildLock {
      $stage.ServerDir = Resolve-SmokeServer $version
      $sets = [ordered]@{}
      if ($modsOpt) { $sets['mods'] = @(Resolve-ModDirs @($modsOpt -split ',')) }
      else {
        if (-not $samplesOnly) { $sets['default'] = @(Get-ScratchDefaultModDirs) }
        if ($samplesOnly -or (Get-ExmodSamples).Count) { $sets['samples'] = @(Get-ScratchDefaultModDirs -Samples) }
      }
      foreach ($name in @($sets.Keys)) {
        if (-not $sets[$name]) { continue }
        Write-Host "Smoke-testing $($sets[$name].Count) mod(s) of the $name set against Vintage Story $version at $($stage.ServerDir)"
        $stage.Servers[$name] = New-ScratchServer 'smoke' $sets[$name]
      }
      if (-not $stage.Servers.Count) { throw "No mods found to smoke-test (nothing under mods/*/src/bin/Debug/Mods/mod, and -Mods was not given)." }
    }
    $names = @($stage.Servers.Keys)
    $serverGb = Get-ExmodServerMemoryGb
    $label = if ($names.Count -gt 1) { "smoke x$($names.Count)" } else { 'smoke' }
    $memory = Lock-ExmodMemory -Gb ($names.Count * $serverGb) -Label $label
    $reservation = Lock-ServerPorts (Get-SmokePorts) $names.Count
    for ($i = 0; $i -lt $names.Count; $i++) {
      $port = $reservation.Ports[$i]
      Write-Host ("smoke server ({0}) on port {1} at {2:HH:mm:ss}" -f $names[$i], $port, (Get-Date))
      Start-ScratchServer $stage.Servers[$names[$i]] $stage.ServerDir $port ($names.Count -gt 1)
    }

    $failures = @()
    foreach ($name in $names) {
      if ($names.Count -gt 1) { Write-Host "===== $name set =====" }
      $problem = Test-SmokeServer $stage.Servers[$name] $timeout $serverGb
      if ($problem) { $failures += "$name set: $problem" }
    }
    if ($failures) { throw "Smoke failed: $($failures -join '; ')" }
    Write-Host ("Smoke passed at {0:HH:mm:ss}: {1} set(s) booted, verified clean and stopped." -f (Get-Date), $names.Count)
  }
  finally {
    foreach ($server in $stage.Servers.Values) { Remove-ScratchServer $server $keepData }
    Unlock-ServerPorts $reservation
    Unlock-ExmodMemory $memory
  }
}


Add-ExmodCommand -Group run -Name smoke -Summary 'boot a server, verify it, stop it' -Action {
  param([string[]]$Argv) Invoke-Smoke $Argv
} -Detail @'
exmod smoke [-Version <x.y>] [-Mods <dir>[,<dir>...]] [-Timeout <seconds>] [-KeepData]

Boots a real dedicated server with the mods loaded, waits for it to come up, runs /exmod verify and
stops it. No test code is involved: the question is only whether a server loads this without
erroring, which is the one check that covers assets, patches and registration at once. Two mod sets boot
side by side, each on its own server: the default (this repo's mods) and, where exmod.json names samples,
the sample set (the samples and the mods they depend on). It fails when either does. It takes the first
free ports from 42499 upward, unusual ones, so it can never collide with a game you are actually
playing on this machine, and two runs at once take different ports. With EXMOD_BUILD_LOCK set it holds
the build lock only while it finds the install, resolves the mods and copies them in; the boots run
without it.

  -Mods      mod folders, or folders of mod folders, on one server instead of the sets
  -Samples   the sample set alone
  -Timeout   seconds to wait for a server to report itself running (default 180)
  -KeepData  keep each scratch data path and the staged mods, to inspect a failure

Without -Mods, a set's runtime dependency mods (see `exmod provision mods`) are copied in after
its own built mods, resolved or fetched first if needed.

Each server takes a share of the machine's memory budget (exmod.json's `serverMemoryGb`, default 4) before
they boot, waiting until the budget holds them, and releases it when the run ends. Before it stops a server
it prints the server's peak resident memory beside that figure.
'@

#endregion
#region scenario

# The port `exmod scenario` starts its search for a free port at unless -Port says otherwise, and the
# seconds it waits for the server to come up.
$ScenarioPort = 42498
$ScenarioBootSeconds = 180

# The modid the framework's scenario folder is filed under: the one mod this checkout builds for its tests.
$ScenarioMod = 'exlib'

# The options `exmod scenario` takes: Names (as given, possibly none), Version (the current series only,
# the live mod being built for it), Port (the first port tried; the shards take the free ports from it upward, skipping
# smoke's), Timeout (seconds to wait for the count line, or $null for the run's budget plus 60), Shards
# (servers to boot, 1 or more), ShardsAsked (whether -Shards was given), Mods (extra mod folders, as given),
# Verbose (print every step line of passing cases too), Keep (leave the server up and relay the terminal to
# it), KeepData (keep each scratch data path), Samples (load the sample set in place of the default mods),
# Checkpoint (seconds from one checkpoint to the next, 0 for none) and From (the step a run goes on from, a whole
# number or 'last'; $null for a whole run).
function Get-ScenarioOptions([string[]]$Argv) {
  $names = @(Get-Positional $Argv @('-Version', '-Port', '-Timeout', '-Shards', '-Mods', '-From', '-Checkpoint') @('-Verbose', '-Keep', '-KeepData', '-Samples'))
  $unknown = @($names | Where-Object { $_ -like '-*' })
  if ($unknown) { throw "Unknown option $($unknown[0]) for exmod scenario." }
  $version = Get-Opt $Argv '-Version' $CurrentGameVersion
  if ($version -ne $CurrentGameVersion) {
    throw "exmod scenario runs on $CurrentGameVersion only: the live mod is built for it, and $version was asked."
  }
  $timeout = Get-Opt $Argv '-Timeout' $null
  $shardsGiven = Get-Opt $Argv '-Shards' $null
  $shards = if ($null -eq $shardsGiven) { 1 } else { [int]$shardsGiven }
  if ($shards -lt 1) { throw "-Shards must be 1 or more, and $shards was asked." }
  $mods = Get-Opt $Argv '-Mods' $null
  $checkpoint = Get-Opt $Argv '-Checkpoint' '60'
  if ($checkpoint -notmatch '^\d{1,6}$') { throw "-Checkpoint must be a whole number of seconds, and '$checkpoint' was asked." }
  $from = Get-Opt $Argv '-From' $null
  if ($null -ne $from) {
    if ($from -ne 'last' -and $from -notmatch '^\d{1,6}$') { throw "-From must be a step's number or last, and '$from' was asked." }
    if ($from -ne 'last' -and [int]$from -lt 2) { throw "-From $from is the whole run: leave -From out." }
    if ($names.Count -ne 1) { throw "-From takes one scenario name, and $($names.Count) were given." }
    if ($shards -ne 1) { throw '-From runs on one server: leave -Shards out.' }
    if ($names[0] -like '*@*') { throw "-From does not go with a step run on its own ($($names[0]))." }
  }
  return [pscustomobject]@{
    Names    = $names
    Checkpoint = [int]$checkpoint
    From     = $from
    Version  = $version
    Port     = [int](Get-Opt $Argv '-Port' $ScenarioPort)
    Verbose  = ((Get-Flag $Argv '-Verbose') -or ($VerbosePreference -eq 'Continue'))
    Timeout  = if ($null -eq $timeout) { $null } else { [int]$timeout }
    Shards   = $shards
    ShardsAsked = ($null -ne $shardsGiven)
    Mods     = if ($null -eq $mods) { @() } else { @($mods -split ',') }
    Keep     = (Get-Flag $Argv '-Keep')
    KeepData = (Get-Flag $Argv '-KeepData')
    Samples  = (Get-Flag $Argv '-Samples')
  }
}

# Deals the names out over $Count shards in turn: shard i takes names i, i+$Count, and so on. Returns one
# array of names per shard, in shard order; a shard past the last name gets an empty array.
function Split-ScenarioShards([string[]]$Names, [int]$Count) {
  $groups = @()
  for ($i = 0; $i -lt $Count; $i++) {
    $groups += ,@(for ($j = $i; $j -lt $Names.Count; $j += $Count) { $Names[$j] })
  }
  return ,$groups
}

# The ports for $Count shards: from $First upward, leaving out smoke's port so a smoke run and a scenario
# run share the machine.
function Get-ScenarioPorts([int]$First, [int]$Count) {
  $ports = @()
  for ($port = $First; $ports.Count -lt $Count; $port++) {
    if ($port -ne $SmokePort) { $ports += $port }
  }
  return $ports
}

# The mod folders a scenario boot stages: the defaults, the live mod, then the -Mods folders as given.
function Get-ScenarioModDirs([string[]]$Defaults, [string]$LiveDir, [string[]]$Extra) {
  return @($Defaults) + @($LiveDir) + @(Resolve-ModDirs $Extra)
}

# The modid of the mod at $Path: read from the modinfo.json beside its project (<path>/src, else <path>).
function Get-ScenarioModId([string]$Path) {
  foreach ($dir in @((Join-Path $Path 'src'), $Path)) {
    $file = Join-Path $dir 'modinfo.json'
    if (Test-Path $file) { return (Get-Content $file -Raw | ConvertFrom-Json).modid }
  }
  throw "No modinfo.json under $Path to read the modid from."
}

# The scenario folder of a tests folder: EndToEnd/live when it exists, else live, which need not exist.
function Get-LiveDir([string]$TestsDir) {
  $dir = Join-Path $TestsDir 'EndToEnd/live'
  if (Test-Path $dir) { return $dir }
  return Join-Path $TestsDir 'live'
}

# The scenario folders this checkout stages, in order, as ModId and Dir (Dir is $null for a mod without
# one). A manifest that names a live mod is the framework's own: the folder its `live.scenarios`
# names (that of tests/ without the key) comes first, filed under $ScenarioMod. Each manifest mod's own
# follows under that mod's modid, the framework's mod left out when its folder is already listed.
function Get-ScenarioSources {
  $manifest = Get-ExmodManifest
  $framework = [bool]$manifest.PSObject.Properties['live']
  $sources = @()
  if ($framework) {
    $dir = if ($manifest.live.PSObject.Properties['scenarios']) {
      Resolve-ManifestPath 'live.scenarios' $manifest.live.scenarios
    } else { Get-LiveDir (Join-Path $RepoRoot 'tests') }
    $sources += [pscustomobject]@{ ModId = $ScenarioMod; Dir = $dir }
    if (-not $manifest.PSObject.Properties['mods']) { return $sources }
  }
  foreach ($mod in (Get-ExmodMods).GetEnumerator()) {
    $modId = Get-ScenarioModId $mod.Value.Path
    if ($framework -and $modId -eq $ScenarioMod) { continue }
    $dir = Get-LiveDir (Join-Path $mod.Value.Path 'tests')
    $sources += [pscustomobject]@{ ModId = $modId; Dir = if (Test-Path $dir) { $dir } else { $null } }
  }
  return $sources
}

# Every scenario file under a source's folder: its Name, <modid>/<path without .json>, and its Path. The
# factory lines and setups in their subfolders are included, the schematics folder, generic.json and
# coverage-allow.json not.
function Get-ScenarioFiles($Sources) {
  return @($Sources | Where-Object { $_.Dir } | ForEach-Object {
      $modId = $_.ModId
      $dir = (Resolve-Path $_.Dir).ProviderPath
      Get-ChildItem $dir -Filter '*.json' -File -Recurse | ForEach-Object {
        [pscustomobject]@{ Name = [IO.Path]::GetRelativePath($dir, $_.FullName).Replace('\', '/') -replace '\.json$', ''; Path = $_.FullName }
      } | Where-Object { $_.Name -notlike 'schematics/*' -and $_.Name -notin @('generic', 'coverage-allow') } |
        Sort-Object Name | ForEach-Object { [pscustomobject]@{ Name = "$modId/$($_.Name)"; Path = $_.Path } }
    })
}

function Get-ScenarioNames($Sources) {
  return @(Get-ScenarioFiles $Sources | ForEach-Object { $_.Name })
}

# The values a scenario file's `live` key takes, in the order `exmod test live -DryRun` lists them; the reader
# that refuses any other is exlib's SetupFileModel.
$LiveReasons = @('player break', 'reload', 'engine order', 'playthrough')

# A scenario file's `live` value, or $null when it has none or is no JSON object.
function Get-ScenarioLiveTag([string]$Path) {
  try { $root = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable }
  catch { return $null }
  if ($root -is [System.Collections.IDictionary]) { return $root['live'] }
  return $null
}

# The lines of `exmod test live -DryRun` over $Files (Name, Tag): each tag with its count and names, the files
# without one last, then the counts of the files and of the $Chosen names a run takes.
function Get-LiveListing($Files, [string[]]$Chosen) {
  $tags = @($LiveReasons) + @($Files | ForEach-Object { $_.Tag } | Where-Object { $_ -and $_ -notin $LiveReasons } | Sort-Object -Unique)
  foreach ($tag in $tags + @($null)) {
    $of = @($Files | Where-Object { if ($tag) { $_.Tag -eq $tag } else { -not $_.Tag } })
    if (-not $of) { continue }
    "$(if ($tag) { $tag } else { 'untagged' }): $($of.Count)"
    foreach ($file in $of) { "  $($file.Name)" }
  }
  $tagged = @($Files | Where-Object { $_.Tag }).Count
  "$($Files.Count) file(s): $tagged tagged, $($Files.Count - $tagged) untagged. This run takes $(@($Chosen).Count)."
}

# `exmod test live`: `exmod scenario` over the files that carry a `live` key, over every file with -All, or over
# the names given. -DryRun lists the files by tag and the count a run would take, and starts nothing.
function Invoke-LiveTest([string[]]$Argv) {
  $all = Get-Flag $Argv '-All'
  $rest = @($Argv | Where-Object { $_ -notin @('-All', '-DryRun') })
  $opts = Get-ScenarioOptions $rest
  $present = @(Get-ScenarioSources | Where-Object { $_.Dir -and (Test-Path $_.Dir) })
  if (-not $present) { throw "No tests/EndToEnd/live or tests/live under $RepoRoot." }
  $files = @(Get-ScenarioFiles $present | ForEach-Object {
      [pscustomobject]@{ Name = $_.Name; Tag = Get-ScenarioLiveTag $_.Path }
    })
  $chosen = if ($opts.Names) { @(Expand-ScenarioNames $opts.Names $present[0].ModId) }
  elseif ($all) { @($files | ForEach-Object { $_.Name }) }
  else { @($files | Where-Object { $_.Tag } | ForEach-Object { $_.Name }) }
  if (Get-Flag $Argv '-DryRun') {
    Get-LiveListing $files $chosen | ForEach-Object { Write-Host $_ }
    return
  }
  # Invoke-Scenario given no name runs every file.
  if (-not $chosen) {
    Write-Host "No scenario file has a ``live`` key: nothing to run (-All runs every file)."
    return
  }
  if (-not $opts.Names -and -not $all) { $rest = @($chosen) + $rest }
  Invoke-Scenario $rest
}

# A bare stem is filed under $DefaultMod, the repository's first mod; a name with a slash is taken as given.
function Expand-ScenarioNames([string[]]$Names, [string]$DefaultMod = $ScenarioMod) {
  return @($Names | ForEach-Object { if ($_ -like '*/*') { $_ } else { "$DefaultMod/$_" } })
}

# The stdin line that starts a run of the named scenarios; `keep` leaves the plots standing.
function Get-ScenarioCommand([string[]]$Names, [bool]$Keep = $false) {
  $line = "/exmod scenario run $($Names -join ' ')"
  if ($Keep) { $line += ' keep' }
  return $line
}

# The lines -Keep prints for a server left up: its port, its data path and how to join.
function Get-ScenarioKeepLines($Server, [int]$Port) {
  return @("Server kept up on port $Port, data at $($Server.Data)",
    "Join: exmod client, Multiplayer, localhost:$Port")
}

# Writes each line read from $In to every server's console until $In ends (Ctrl+C or a closed stdin).
function Send-ScenarioRelay($Servers, [System.IO.TextReader]$In) {
  while ($null -ne ($line = $In.ReadLine())) {
    foreach ($server in $Servers) {
      if (-not $server.Proc.HasExited) {
        $server.Proc.StandardInput.WriteLine($line)
        $server.Proc.StandardInput.Flush()
      }
    }
  }
}

# The file the runner saves a failed case's schematic to, under the data path's WorldEdit folder.
function Get-ScenarioSchematicName([string]$Name) {
  return "scenario-$($Name -replace '/', '-').json"
}

# The exlib checkout a checkout with no `live` key builds from: $env:ExlibRoot; $null when it is unset.
function Get-ScenarioExlibRoot {
  if ($env:ExlibRoot) { return $env:ExlibRoot }
  return $null
}

# The live mod's project: the manifest's `live` path, resolved the way a mod's project is (Get-ExmodMods).
# A checkout with no `live` key builds the live mod from exlib's source, found by Get-ScenarioExlibRoot.
function Get-ExmodLiveProject {
  $manifest = Get-ExmodManifest
  if (-not $manifest.PSObject.Properties['live'] -or -not $manifest.live) {
    $root = Get-ScenarioExlibRoot
    $path = if ($root) { Join-Path $root 'src/ExpandedLib.DevTools' }
    if (-not $path -or -not (Test-Path $path)) {
      throw "exmod scenario builds the live mod from exlib's source and found none$(if ($path) { " at $path" }): set ExlibRoot to an exlib checkout."
    }
    return Find-SingleCsproj (Resolve-Path $path).ProviderPath 'live'
  }
  $path = Resolve-ManifestPath 'live.path' $manifest.live.path
  return Find-SingleCsproj (Get-ModProjectDir $path) 'live'
}

# Builds the exlib mod from the checkout the live mod is built from and returns its output folder; $null
# when the manifest names its own live mod, whose checkout is exlib itself.
function Build-ScenarioExlibMod {
  if ((Get-ExmodManifest).PSObject.Properties['live']) { return $null }
  $project = Find-SingleCsproj (Join-Path (Resolve-Path (Get-ScenarioExlibRoot)).ProviderPath 'src/ExpandedLib') 'exlib'
  $dotnet = Resolve-DotnetHost @($CurrentGameVersion)
  Write-Host "Building the exlib mod ..."
  & $dotnet build $project -f $GameTfms[$CurrentGameVersion] -c Debug -clp:ErrorsOnly | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "Build of $project failed." }
  $out = Join-Path (Split-Path $project -Parent) 'bin/Debug/Mods/mod'
  if (-not (Test-Path (Join-Path $out 'modinfo.json'))) { throw "The exlib mod built, but $out holds no modinfo.json." }
  return $out
}

# The mods a scenario server loads without being asked: the built mods of Get-ExmodRunTargets, their
# dependency mods and, when $ExlibDir is given, that folder in place of the dependency resolution's exlib.
function Get-ScenarioDefaultModDirs([string]$ExlibDir, [switch]$Samples) {
  if (-not $ExlibDir) { return @(Get-ScratchDefaultModDirs -Samples:$Samples) }
  return @(Get-BuiltModDirs -Samples:$Samples) +
    @((Resolve-DependencyMods 'Debug' (Get-ExmodRunTargets -Samples:$Samples)) | Where-Object { $_.Id -ne 'exlib' } | ForEach-Object { $_.Path }) +
    @($ExlibDir)
}

# Builds the live mod for the current series and returns its output folder.
function Build-ScenarioLiveMod {
  $project = Get-ExmodLiveProject
  $dotnet = Resolve-DotnetHost @($CurrentGameVersion)
  Write-Host "Building the live mod ..."
  & $dotnet build $project -f $GameTfms[$CurrentGameVersion] -c Debug -clp:ErrorsOnly | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "Build of $project failed." }
  $out = Join-Path (Split-Path $project -Parent) 'bin/Debug/Mods/mod'
  if (-not (Test-Path (Join-Path $out 'modinfo.json'))) { throw "The live mod built, but $out holds no modinfo.json." }
  return $out
}

# The serverconfig.json a scenario boot writes: loopback only, a superflat world, a creative player who
# can fly to a plot, and time that keeps moving while no client is in the world. With $Keep the default
# role is the game's admin, so a joining client can run /exmod scenario, /tp and /gamemode.
function Get-ScenarioServerConfig([bool]$Keep = $false) {
  # A file without Roles names no group for DefaultRoleCode and the server refuses to boot, so the
  # default role is written with the game's own suplayer definition.
  $config = [ordered]@{
    Ip                = '127.0.0.1'
    AdvertiseServer   = $false
    PassTimeWhenEmpty = $true
    WhitelistMode     = 'Off'
    DefaultRoleCode   = 'suplayer'
    Roles             = @([ordered]@{
        Code              = 'suplayer'
        PrivilegeLevel    = 0
        Name              = 'Survival Player'
        Description       = 'Can use/place/break blocks in unprotected areas (priv level 0), create/manage player groups and chat. Can claim an area of up to 8 chunks.'
        DefaultSpawn      = $null
        ForcedSpawn       = $null
        Privileges        = @('controlplayergroups', 'manageplayergroups', 'chat', 'areamodify', 'build', 'useblock', 'attackcreatures', 'attackplayers', 'selfkill')
        RuntimePrivileges = @()
        DefaultGameMode   = 1
        Color             = 'White'
        LandClaimAllowance = 262144
        LandClaimMinSize  = [ordered]@{ X = 5; Y = 5; Z = 5 }
        LandClaimMaxAreas = 3
        AutoGrant         = $false
      })
    WorldConfig       = [ordered]@{
      WorldType          = 'superflat'
      PlayStyle          = 'surviveandbuild'
      WorldConfiguration = [ordered]@{
        gameMode           = 'creative'
        snowAccum          = $true
        temporalStorms     = 'off'
        temporalStability  = $false
      }
    }
  }
  if ($Keep) {
    $config.DefaultRoleCode = 'admin'
    $config.Roles += [ordered]@{
      Code               = 'admin'
      PrivilegeLevel     = 99999
      Name               = 'Admin'
      Description        = 'Has all privileges, including giving other players admin status.'
      DefaultSpawn       = $null
      ForcedSpawn        = $null
      Privileges         = @('build', 'useblock', 'buildblockseverywhere', 'useblockseverywhere', 'attackplayers', 'attackcreatures', 'freemove', 'gamemode', 'pickingrange', 'chat', 'kick', 'ban', 'whitelist', 'setwelcome', 'announce', 'readlists', 'give', 'areamodify', 'setspawn', 'controlserver', 'tp', 'time', 'grantrevoke', 'root', 'commandplayer', 'controlplayergroups', 'manageplayergroups', 'selfkill', 'manageotherplayergroups', 'worldedit')
      RuntimePrivileges  = @()
      DefaultGameMode    = 1
      Color              = 'LightBlue'
      LandClaimAllowance = 2147483647
      LandClaimMinSize   = [ordered]@{ X = 5; Y = 5; Z = 5 }
      LandClaimMaxAreas  = 99999
      AutoGrant          = $true
    }
  }
  return $config
}

# The hashes a checkpoint is matched by, as ScenarioFileHashes of ExpandedLib.DevTools computes them: Head, over what
# the setup's text says beside its steps that a step's outcome rests on, and Steps, one a top-level step.
$ScenarioLateKeys = @('$schema', 'steps', 'description', 'seconds', 'steady', 'during', 'record', 'checks', 'variants',
  'tickOrders', 'aim', 'clock', 'live', 'timeout', 'settle', 'allowErrors')
function Get-ScenarioFileHashes([string]$Text) {
  $of = {
    param($Token)
    $json = $Token.ToString([Newtonsoft.Json.Formatting]::None, [Newtonsoft.Json.JsonConverter[]]@())
    [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::UTF8.GetBytes($json)))
  }
  $reader = [Newtonsoft.Json.JsonTextReader]::new([System.IO.StringReader]::new($Text))
  $reader.DateParseHandling = [Newtonsoft.Json.DateParseHandling]::None
  $root = [Newtonsoft.Json.Linq.JObject]::Load($reader)
  $steps = $root.GetValue('steps')
  $hashes = @(if ($steps -is [Newtonsoft.Json.Linq.JArray]) {
      for ($i = 0; $i -lt $steps.Count; $i++) { & $of $steps.get_Item($i) }
    })
  foreach ($key in $ScenarioLateKeys) { $null = $root.Remove($key) }
  $pack = $root.GetValue('pack')
  if ($pack -is [Newtonsoft.Json.Linq.JObject]) { $null = $pack.Remove('ends') }
  return [pscustomobject]@{ Head = (& $of $root); Steps = $hashes }
}

# Where this checkout's checkpoints are kept: a folder a checkout, since worktrees may share one .game.
function Get-ScenarioCheckpointRoot {
  return Join-Path $RepoRoot ".game/.scenario-checkpoints/$(Split-Path $RepoRoot -Leaf)"
}

# The days a setup's checkpoints are kept after the last of them was written.
$ScenarioCheckpointDays = 7

# Removes, for every checkout under $Root's parent, the folder of each setup whose last checkpoint is over
# $ScenarioCheckpointDays days old.
function Clear-ScenarioCheckpoints([string]$Root) {
  $all = Split-Path $Root -Parent
  if (-not (Test-Path $all)) { return }
  $oldest = [DateTime]::UtcNow.AddDays(-$ScenarioCheckpointDays)
  Get-ChildItem $all -Filter 'state.json' -File -Recurse -Depth 6 | Group-Object { $_.Directory.Parent.FullName } |
    Where-Object { -not ($_.Group | Where-Object { $_.LastWriteTimeUtc -gt $oldest }) } |
    ForEach-Object { Remove-Item -Recurse -Force -LiteralPath $_.Name -ErrorAction SilentlyContinue }
}

# The checkpoint `-From $From` goes on from, as Step, World and State (its two files): for a step's number the one
# nearest before that step, for 'last' the one written last, among those made with the setup's text as it is up to
# their step. $Folder is the setup's own; throws with the reason when none fits.
function Select-ScenarioCheckpoint([string]$Name, [string]$Text, [string]$Folder, [string]$From) {
  $file = Get-ScenarioFileHashes $Text
  $end = $file.Steps.Count + 1
  if ($From -ne 'last' -and [int]$From -gt $end) { throw "$Name has $($file.Steps.Count) steps: -From takes 2 to $end, the last for its sampled run alone." }
  $all = @(if (Test-Path $Folder) {
      Get-ChildItem $Folder -Filter 'step-*' -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'state.json') } | ForEach-Object {
        $state = Get-Content (Join-Path $_.FullName 'state.json') -Raw | ConvertFrom-Json -DateKind String
        $steps = @($state.steps)
        $changed = 0
        for ($i = 0; $i -lt $steps.Count -and -not $changed; $i++) { if ($i -ge $file.Steps.Count -or $steps[$i] -cne $file.Steps[$i]) { $changed = $i + 1 } }
        [pscustomobject]@{
          Step    = [int]$state.step
          Written = [string]$state.written
          Head    = ($state.head -ceq $file.Head)
          Changed = $changed
          World   = Join-Path $_.FullName 'world.vcdbs'
          State   = Join-Path $_.FullName 'state.json'
        }
      }
    })
  if (-not $all) { throw "No checkpoint of $Name. A run writes the first one a minute in (-Checkpoint <seconds> for sooner)." }
  $have = "its checkpoints stand before step $((@($all | Sort-Object Step | ForEach-Object { $_.Step }) | Select-Object -Unique) -join ', ')"
  $before = @($all | Where-Object { $From -eq 'last' -or $_.Step -le [int]$From })
  if (-not $before) { throw "No checkpoint of $Name before step ${From}: $have." }
  $fit = @($before | Where-Object { $_.Head -and -not $_.Changed })
  if (-not $fit) {
    $changed = @($before | Where-Object { $_.Head } | ForEach-Object { $_.Changed })
    $why = if ($changed) { "step $(($changed | Measure-Object -Minimum).Minimum) changed since" } else { 'what it says beside its steps changed since' }
    throw "No checkpoint of $Name fits: $why, and $have. Run it whole."
  }
  $key = if ($From -eq 'last') { 'Written' } else { 'Step' }
  return @($fit | Sort-Object $key -Descending)[0]
}

# Every value given to a repeatable option, in order.
function Get-OptAll([string[]]$Argv, [string]$Name) {
  $out = @()
  for ($i = 0; $i -lt $Argv.Count; $i++) {
    if ($Argv[$i] -ieq $Name) {
      if ($i + 1 -ge $Argv.Count) { throw "$Name needs a value." }
      $out += $Argv[$i + 1]
      $i++
    }
  }
  return $out
}

# The serverconfig.json of a probe world: the scenario's loopback, admin-role config with the world type
# (standard unless named), the seed (a whole number, omitted when $null) and each `key=value` pair in
# WorldConfiguration. A pair with no `=`, a seed that is not a whole number or an unknown type throws.
function Get-WorldServerConfig($Seed, $WorldType, [string[]]$Pairs) {
  $config = Get-ScenarioServerConfig $true
  $type = if ($WorldType) { $WorldType } else { 'standard' }
  if ($type -notin @('standard', 'superflat')) { throw "-WorldType must be standard or superflat, not '$type'." }
  $config.WorldConfig.WorldType = $type
  if ($null -ne $Seed) {
    $n = 0L
    if (-not [long]::TryParse([string]$Seed, [ref]$n)) { throw "-Seed must be a whole number, not '$Seed'." }
    $config.WorldConfig.Seed = $n
  }
  foreach ($pair in $Pairs) {
    $eq = $pair.IndexOf('=')
    if ($eq -lt 1) { throw "-WorldConfig takes key=value, not '$pair'." }
    $key = $pair.Substring(0, $eq)
    $text = $pair.Substring($eq + 1)
    $value = $text
    $n = 0L
    if ($text -ieq 'true') { $value = $true }
    elseif ($text -ieq 'false') { $value = $false }
    elseif ([long]::TryParse($text, [ref]$n)) { $value = $n }
    $config.WorldConfig.WorldConfiguration[$key] = $value
  }
  return $config
}

# Throws when $DataPath already holds a saved world, whose seed and type a new serverconfig.json cannot change.
function Test-WorldDataPathFresh([string]$DataPath) {
  $saves = Join-Path $DataPath 'Saves'
  if ((Test-Path $saves) -and @(Get-ChildItem -Path $saves -Filter '*.vcdbs' -File).Count -gt 0) {
    throw "$DataPath already holds a world; -Seed, -WorldType and -WorldConfig need a fresh -DataPath."
  }
}

# The read of one scenario run from the server log's lines, and the rules `exmod scenario` exits by
# (scenarios.md, `exmod scenario` step 7). Shown: the lines to print, in log order - the run and count
# lines, the census, coverage and uncovered lines, each passing case's pass line, and each failed or
# errored case with every line it logged - plus every [Error] or [Fatal] line outside a case. With $Steps
# a passing case shows every line it logged too. Pending: the lines of a case the log has not closed.
# Problems: one reason per rule the run breaks, none when it passes. Budget: the run line's budget in
# seconds, $null before that line. FailedNames: the cases that failed, errored or never finished. The lines of a run
# from a checkpoint, `from step <n>: pass`, are read as a whole run's and shown as they are.
function Get-ScenarioReport([string[]]$Lines, [bool]$Steps = $false) {
  $shown = [System.Collections.Generic.List[string]]::new()
  $problems = [System.Collections.Generic.List[string]]::new()
  $failedNames = [System.Collections.Generic.List[string]]::new()
  $block = $null
  $budget = $null
  $done = $null

  $scenario = '\[scenario\] (?:from step \d+: )?'
  foreach ($line in $Lines) {
    # The pause a checkpoint is saved in.
    if ($line -match 'Server ticking has been (suspended|resumed)|always pass time, resuming game calendar') { continue }
    if ($line -match '\[scenario\] (checkpoints: |no checkpoint |from step \d+ of )') {
      $shown.Add($line)
      continue
    }
    if ($null -ne $block -and $line -match "$scenario(case \S+ plot |done: )") {
      $shown.AddRange($block.Lines)
      $problems.Add("case $($block.Name) did not finish")
      $failedNames.Add($block.Name)
      $block = $null
    }
    if ($null -ne $block -and $line -notmatch "$scenario(pass|fail|error) ") {
      $block.Lines.Add($line)
      continue
    }
    if ($line -match '\[scenario\] case (\S+) plot ') {
      $block = @{ Name = $Matches[1]; Lines = [System.Collections.Generic.List[string]]::new() }
      $block.Lines.Add($line)
      continue
    }
    if ($line -match "${scenario}pass ") {
      if ($Steps -and $null -ne $block) { $shown.AddRange($block.Lines) }
      $block = $null
      $shown.Add($line)
      continue
    }
    if ($line -match "$scenario(fail|error) ([^:\s]+)") {
      if ($null -ne $block) { $shown.AddRange($block.Lines); $block = $null }
      $shown.Add($line)
      $problems.Add($line)
      $failedNames.Add($Matches[2])
      continue
    }
    if ($line -match '\[Error\]|\[Fatal\]') {
      $shown.Add($line)
      $problems.Add("error outside a case: $line")
      continue
    }
    if ($line -match '\[scenario\] (census|coverage|uncovered)\b') {
      $shown.Add($line)
      continue
    }
    if ($line -match '\[scenario\] run: .* budget (\d+) s') {
      $budget = [int]$Matches[1]
      $shown.Add($line)
      continue
    }
    if ($line -match "${scenario}done: (\d+) case\(s\) run, (\d+) passed, (\d+) failed\.") {
      $done = [pscustomobject]@{ Run = [int]$Matches[1]; Passed = [int]$Matches[2]; Failed = [int]$Matches[3] }
      $shown.Add($line)
      continue
    }
  }

  $pending = @()
  if ($null -ne $block) {
    $pending = @($block.Lines)
    $problems.Add("case $($block.Name) did not finish")
    $failedNames.Add($block.Name)
  }
  if ($null -eq $done) { $problems.Add('no count line') }
  elseif ($done.Run -eq 0) { $problems.Add('0 cases run') }
  if ($null -ne $done -and $done.Failed -gt 0) { $problems.Add("$($done.Failed) case(s) failed") }

  $exitCode = if ($problems.Count -eq 0) { 0 } else { 1 }
  return [pscustomobject]@{
    Shown       = $shown.ToArray()
    Pending     = $pending
    Problems    = $problems.ToArray()
    Budget      = $budget
    Done        = ($null -ne $done)
    Totals      = $done
    FailedNames = $failedNames.ToArray()
    ExitCode    = $exitCode
  }
}

# Reads the server log so far and prints the report lines not printed yet, except a count line, which
# the caller prints once over every shard; $Printed counts the report lines already handled.
function Write-ScenarioProgress($Server, [int]$Printed, [bool]$Steps = $false) {
  $report = Get-ScenarioReport @(Get-Content $Server.Log -ErrorAction SilentlyContinue) $Steps
  $new = @($report.Shown | Select-Object -Skip $Printed)
  foreach ($line in $new) {
    if ($line -notmatch '\[scenario\] (from step \d+: )?done: ') { Write-Host $line }
  }
  return [pscustomobject]@{ Report = $report; Printed = $Printed + $new.Count }
}

# Copies each failed case's schematic from the first of $DataDirs' WorldEdit folders that holds it into
# $Dest, which is emptied first.
function Save-ScenarioSchematics([string[]]$DataDirs, [string[]]$Names, [string]$Dest) {
  if (Test-Path $Dest) { Remove-Item -Recurse -Force $Dest }
  New-Item -ItemType Directory -Force -Path $Dest | Out-Null
  foreach ($name in $Names) {
    foreach ($dir in $DataDirs) {
      $file = Join-Path $dir "WorldEdit/$(Get-ScenarioSchematicName $name)"
      if (Test-Path $file) { Copy-Item -Path $file -Destination $Dest; break }
    }
  }
}

# Builds the last-run folder beside $Dest (<Dest>.<8 hex>): the failed cases' schematics, then every shard's
# Scenarios/recordings/*.json in its recordings folder, which is made only when there is a recording. A file
# name two shards both write is warned and the later shard's copy kept. Then replaces $Dest with it whole,
# under a lock on .scenario-lock beside $Dest, so a run finishing at the same time never sees or leaves a
# half-filled folder. Returns the number of recordings.
function Save-ScenarioLast([string[]]$DataDirs, [string[]]$FailedNames, [string]$Dest) {
  $staging = "$Dest.$([guid]::NewGuid().ToString('N').Substring(0, 8))"
  try {
    Save-ScenarioSchematics $DataDirs $FailedNames $staging
    $recordings = @($DataDirs | ForEach-Object { Get-ChildItem -Path (Join-Path $_ 'Scenarios/recordings') -Filter '*.json' -File -ErrorAction SilentlyContinue })
    $landed = @{}
    if ($recordings.Count -gt 0) {
      $folder = Join-Path $staging 'recordings'
      New-Item -ItemType Directory -Force -Path $folder | Out-Null
      foreach ($file in $recordings) {
        if ($landed.ContainsKey($file.Name)) { Write-Warning "recording $($file.Name) is written by two shards; the copy from $($file.DirectoryName) replaces the first" }
        Copy-Item -Path $file.FullName -Destination $folder
        $landed[$file.Name] = $true
      }
    }
    Invoke-WithLock (Join-Path (Split-Path $Dest -Parent) '.scenario-lock') {
      if (Test-Path $Dest) { Remove-Item -Recurse -Force $Dest }
      Move-Item -LiteralPath $staging -Destination $Dest
    }
  } finally {
    if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
  }
  if ($landed.Count -gt 0) { Write-Host "recordings: $($landed.Count) in .game/.scenario-last/recordings" }
  return $landed.Count
}

# The count line over the shards that printed one: the sums of their run, passed and failed cases. $null
# when no shard printed one. A run from a checkpoint, $Step above 0, prints it as `from step <n>: done`.
function Get-ScenarioCountLine($Reports, [int]$Step = 0) {
  $totals = @($Reports | Where-Object { $null -ne $_.Totals } | ForEach-Object { $_.Totals })
  if ($totals.Count -eq 0) { return $null }
  $run = ($totals | Measure-Object -Property Run -Sum).Sum
  $passed = ($totals | Measure-Object -Property Passed -Sum).Sum
  $failed = ($totals | Measure-Object -Property Failed -Sum).Sum
  $from = if ($Step) { "from step ${Step}: " } else { '' }
  return "[scenario] ${from}done: $run case(s) run, $passed passed, $failed failed."
}

# The reasons the run does not pass, over every shard's report, each prefixed "shard <n>: " when there is
# more than one shard. Empty when the run passes.
function Get-ScenarioExitProblems($Reports) {
  $out = @()
  for ($i = 0; $i -lt $Reports.Count; $i++) {
    foreach ($p in $Reports[$i].Problems) {
      $out += if ($Reports.Count -gt 1) { "shard $($i + 1): $p" } else { $p }
    }
  }
  return $out
}

# Boots one server per shard with the built mods, the live mod and the -Mods folders, deals the named
# scenarios out over them (every one when none is named), prints the run's lines, stops the
# servers and throws when the run does not pass.
function Invoke-Scenario([string[]]$Argv) {
  $opts = Get-ScenarioOptions $Argv
  $sources = @(Get-ScenarioSources)
  $present = @($sources | Where-Object { $_.Dir -and (Test-Path $_.Dir) })
  if (-not $present) { throw "No tests/EndToEnd/live or tests/live under $RepoRoot." }
  $names = @(if ($opts.Names) { Expand-ScenarioNames $opts.Names $sources[0].ModId } else { Get-ScenarioNames $present })
  if (-not $names) { throw "No scenario file under tests/EndToEnd/live or tests/live in $RepoRoot." }
  if ($opts.ShardsAsked -and $opts.Shards -gt $names.Count) { throw "-Shards $($opts.Shards) is more than the $($names.Count) scenario name(s) to run." }
  $checkpoints = Get-ScenarioCheckpointRoot
  Clear-ScenarioCheckpoints $checkpoints
  $from = $null
  if ($null -ne $opts.From) {
    $file = @(Get-ScenarioFiles $present | Where-Object { $_.Name -eq $names[0] })
    if (-not $file) { throw "No scenario file $($names[0])." }
    $from = Select-ScenarioCheckpoint $names[0] (Get-Content -LiteralPath $file[0].Path -Raw) (Join-Path $checkpoints $names[0]) $opts.From
    Write-Host "Going on from step $($from.Step) of $($names[0]), the checkpoint $(if ($opts.From -eq 'last') { 'written last' } else { "nearest before step $($opts.From)" })."
  }
  $environment = @{}
  if ($opts.Checkpoint) {
    $environment['EXMOD_SCENARIO_CHECKPOINTS'] = $checkpoints
    $environment['EXMOD_SCENARIO_CHECKPOINT_SECONDS'] = $opts.Checkpoint
  }
  $copies = @{}
  foreach ($source in $present) { $copies[$source.Dir] = "Scenarios/$($source.ModId)" }
  $groups = Split-ScenarioShards $names $opts.Shards

  $stage = @{ Servers = [System.Collections.Generic.List[object]]::new() }
  $shards = [System.Collections.Generic.List[object]]::new()
  $reservation = $null
  $memory = $null
  $serverGb = if ($opts.Keep) { 0 } else { Get-ExmodServerMemoryGb }
  try {
    Invoke-WithBuildLock {
      $exlibDir = Build-ScenarioExlibMod
      $liveDir = Build-ScenarioLiveMod
      $stage.ServerDir = Resolve-SmokeServer $opts.Version
      $modDirs = Get-ScenarioModDirs (Get-ScenarioDefaultModDirs $exlibDir -Samples:$opts.Samples) $liveDir $opts.Mods
      Write-Host "Running $($names.Count) scenario name(s) against Vintage Story $($opts.Version) at $($stage.ServerDir) on $($groups.Count) shard(s)"
      for ($i = 0; $i -lt $groups.Count; $i++) {
        $stage.Servers.Add((New-ScratchServer 'scenario' $modDirs -DataCopies $copies -ServerConfig (Get-ScenarioServerConfig $opts.Keep)))
      }
      if ($from) {
        $data = $stage.Servers[0].Data
        $null = New-Item -ItemType Directory -Force -Path (Join-Path $data 'Saves')
        Copy-Item -LiteralPath $from.World -Destination (Join-Path $data 'Saves/default.vcdbs')
        Copy-Item -LiteralPath $from.State -Destination (Join-Path $data 'state.json')
        $environment['EXMOD_SCENARIO_FROM'] = Join-Path $data 'state.json'
        if ($opts.Keep) { $environment['EXMOD_SCENARIO_KEEP'] = '1' }
      }
    }
    if (-not $opts.Keep) { $memory = Lock-ExmodMemory -Gb ($groups.Count * $serverGb) -Label "scenario x$($groups.Count)" }
    $reservation = Lock-ServerPorts (Get-ScenarioPorts $opts.Port $ServerPortCandidates) $groups.Count
    for ($i = 0; $i -lt $groups.Count; $i++) {
      $port = $reservation.Ports[$i]
      $shards.Add([pscustomobject]@{
          Server   = $stage.Servers[$i]
          Port     = $port
          Command  = (Get-ScenarioCommand $groups[$i] $opts.Keep)
          Printed  = 0
          Sent     = $null
          RunSeen  = $null
          Finished = $false
          Report   = $null
        })
      Write-Host ("shard {0} on port {1} at {2:HH:mm:ss}: {3}" -f ($i + 1), $port, (Get-Date), ($groups[$i] -join ' '))
    }
    foreach ($s in $shards) { Start-ScratchServer $s.Server $stage.ServerDir $s.Port $true $environment }
    for ($i = 0; $i -lt $shards.Count; $i++) {
      Wait-ScratchServer $shards[$i].Server $ScenarioBootSeconds
      Write-Host ("shard {0} up at {1:HH:mm:ss}" -f ($i + 1), (Get-Date))
    }
    foreach ($s in $shards) {
      # A server started from a checkpoint goes on by itself.
      if (-not $from) { $s.Server.Proc.StandardInput.WriteLine($s.Command) }
      $s.Sent = [DateTime]::UtcNow
    }

    while ($true) {
      $running = @($shards | Where-Object { -not $_.Finished })
      if ($running.Count -eq 0) { break }
      foreach ($s in $running) {
        $progress = Write-ScenarioProgress $s.Server $s.Printed $opts.Verbose
        $s.Printed = $progress.Printed
        $s.Report = $progress.Report
        if ($progress.Report.Done -or $s.Server.Proc.HasExited) { $s.Finished = $true; continue }
        if ($null -eq $s.RunSeen -and $null -ne $progress.Report.Budget) { $s.RunSeen = [DateTime]::UtcNow }
        $anchor = if ($null -ne $s.RunSeen) { $s.RunSeen } else { $s.Sent }
        $span = if ($null -ne $opts.Timeout) { $opts.Timeout } elseif ($null -ne $s.RunSeen) { $progress.Report.Budget + 60 } else { $ScenarioBootSeconds }
        if ([DateTime]::UtcNow -gt $anchor.AddSeconds($span)) { $s.Finished = $true }
      }
      Start-Sleep -Milliseconds 500
    }

    if (-not $opts.Keep) { foreach ($s in $shards) { if (-not $s.Server.Proc.HasExited) { Stop-ScratchServer $s.Server $serverGb } } }
    $reports = @()
    foreach ($s in $shards) {
      $progress = Write-ScenarioProgress $s.Server $s.Printed $opts.Verbose
      foreach ($line in $progress.Report.Pending) { Write-Host $line }
      $reports += $progress.Report
    }
    $countLine = Get-ScenarioCountLine $reports $(if ($from) { $from.Step } else { 0 })
    if ($countLine) { Write-Host $countLine }
    foreach ($name in @($reports | ForEach-Object { $_.FailedNames } | Select-Object -Unique)) {
      if (Test-Path (Join-Path $checkpoints "$name/step-*/state.json")) { Write-Host "Go on from its last checkpoint: exmod scenario $name -From last" }
    }
    if (-not $from) { $null = Save-ScenarioLast @($shards | ForEach-Object { $_.Server.Data }) @($reports | ForEach-Object { $_.FailedNames }) (Join-Path $RepoRoot '.game/.scenario-last') }
    $problems = Get-ScenarioExitProblems $reports
    Write-Host ("scenario done at {0:HH:mm:ss}" -f (Get-Date))

    if ($opts.Keep) {
      foreach ($s in $shards) {
        foreach ($line in (Get-ScenarioKeepLines $s.Server $s.Port)) { Write-Host $line }
      }
      Write-Host 'Type commands for the server console; Ctrl+C stops it.'
      $relayEnded = $false
      try {
        Send-ScenarioRelay @($shards | ForEach-Object { $_.Server }) ([Console]::In)
        $relayEnded = $true
      }
      finally {
        foreach ($s in $shards) { if (-not $s.Server.Proc.HasExited) { Stop-ScratchServer $s.Server $serverGb } }
        if (-not $relayEnded) {
          foreach ($s in $shards) { Remove-ScratchServer $s.Server $opts.KeepData }
          [Environment]::Exit($(if ($problems) { 1 } else { 0 }))
        }
      }
    }
    if ($problems) { throw "Scenario run failed: $($problems -join '; ')" }
  }
  finally {
    foreach ($server in $stage.Servers) { Remove-ScratchServer $server $opts.KeepData }
    Unlock-ServerPorts $reservation
    Unlock-ExmodMemory $memory
  }
}


Add-ExmodCommand -Group run -Name scenario -Summary 'run live scenarios on a booted server' -Action {
  param([string[]]$Argv) Invoke-Scenario $Argv
} -Detail @'
exmod scenario [<name>...] [-Version <x.y>] [-Port <n>] [-Timeout <seconds>] [-Shards <n>]
               [-Mods <dir>[,...]] [-Samples] [-Keep] [-KeepData] [-Verbose] [-Checkpoint <seconds>]
exmod scenario <name> -From <step>|last [options]

Builds this checkout's live mod (exmod.json's `live` key), boots a dedicated server with the built mods
and the live mod, copies each scenario folder into the server's Scenarios/<modid> folder, runs the named
scenarios on it, prints the run's lines and stops the server. The folders are the framework's
(`live.scenarios` in exmod.json, under exlib) and each mod's tests/EndToEnd/live, or
tests/live, under its own modid. A name is
<modid>/<stem>, such as exlib/sample, or a bare stem, which belongs to the first folder's modid (exlib
here); with no name, every scenario file runs, factory lines and setups included. A checkout with no
`live` key builds the live mod and the exlib mod from the checkout the ExlibRoot environment variable
names.

  -Version   the game series; only the current one, which the live mod is built for
  -Port      the port the search for a free one starts at (default 42498); each server takes the first
             free port from there upward, so two runs share the machine without choosing ports
  -Timeout   seconds to wait for the count line, in place of the run's budget plus 60
  -Shards    servers to boot, each on the next free port up from -Port (smoke's 42499 is skipped); the names are dealt out over them in
             turn, each server runs its own, and one count line covers all (default 1)
  -Mods      extra mod folder(s), or folder(s) of mod folders, staged beside the live mod
  -Samples   load the sample set (the samples and the mods they depend on) in place of this repo's mods
  -Keep      leave the plots standing and the server up: prints the port, the data path and how to join,
             relays the terminal's lines to the server console until Ctrl+C (or stdin closes), then stops
             it; the exit code is the one a run without -Keep gives
  -KeepData  keep each scratch data path and print it, instead of deleting it
  -Verbose   print every step line, passing cases too
  -Checkpoint  seconds from one checkpoint to the next (default 60; 0 writes none). A checkpoint is the world and
             what the player holds, saved before a top-level step. The last three of a setup are kept, and one each
             ten minutes. When a save takes over 2 s they come further apart, so that saving stays under 3 % of the
             run. The run prints how many it wrote, what one cost and its size
  -From      go on from a checkpoint of an earlier run of that one setup: for a step's number the one nearest before
             it, for `last` the one written last. Refused when the setup's text before the checkpoint's step
             changed. The steps before it are not run again, so its result reads `from step <n>: pass` and never
             counts as a pass of the setup; it writes no recording and leaves .game/.scenario-last alone. A mod
             built since the checkpoint is named on the first line

The checkpoints are in .game/.scenario-checkpoints, a folder a checkout and setup. A whole run of a setup empties
its folder first, and a run of any setup removes the folders whose last checkpoint is over 7 days old.

With EXMOD_BUILD_LOCK set it holds the build lock while it builds the mods and copies them into the scratch
servers, and boots them with it free. The servers take one share of the machine's memory budget together,
the shard count times exmod.json's `serverMemoryGb` (default 4), before they boot, and release it when the run
ends; -Keep takes none. Each server's peak resident memory is printed beside its estimate before it stops.

Exits 1 when the count line is missing or reports no case run, a case fails or errors, or an [Error] or
[Fatal] line falls outside a case, on any shard. The schematics of the failed cases are copied to
.game/.scenario-last, and every recording to .game/.scenario-last/recordings.
'@

#endregion

#region stage

# Copies built mods into a Mods folder for a manual playtest, or for `client`/`server` to launch
# against. With no <name>=<src> pairs, every built mod in the checkout (the sample set with -Samples) is staged (built
# first, if needed) via Get-RunModDirs; with no -Dest, the destination is the flat bin/Mods the
# current series uses, or a series-suffixed bin/Mods-<x.y> for an older one. Either can
# still be given explicitly, in which case the behaviour is exactly what it always was: copy each
# named <name>=<src> pair as given, no build, no defaulting.
function Invoke-Stage([string[]]$Argv) {
  $version = Get-Opt $Argv '-Version' $CurrentGameVersion
  if (-not $GameTfms.Contains($version)) {
    throw "Unknown version '$version'. Use one of: $($GameTfms.Keys -join ', ')."
  }
  $configuration = Get-Opt $Argv '-Configuration' 'Debug'
  $dest = Get-Opt $Argv '-Dest'
  if (-not $dest) { $dest = Get-StageDest $version }
  $samples = Get-Flag $Argv '-Samples'
  $mods = @(Get-Positional $Argv @('-Dest', '-Version', '-Configuration') @('-Samples'))

  if (-not $mods) {
    Publish-ModDirs (Get-RunModDirs $version $configuration -Samples:$samples) $dest
    return
  }

  if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
  New-Item -ItemType Directory -Force -Path $dest | Out-Null

  foreach ($entry in $mods) {
    $name, $src = $entry -split '=', 2
    if (-not $src) { throw "Bad stage entry '$entry' - expected <name>=<src>." }
    if (-not (Test-Path $src)) { throw "Mod source not found: $src" }
    Copy-Item -Recurse -Force -Path $src -Destination (Join-Path $dest $name)
    Write-Host "Staged '$name' from $src"
  }
  Write-Host "Staged $($mods.Count) mod(s) into $dest"
}


Add-ExmodCommand -Group run -Name stage -Summary 'copy built mods into a Mods folder' -Action {
  param([string[]]$Argv) Invoke-Stage $Argv
} -Detail @'
exmod stage [-Dest <path>] [-Version <x.y>] [-Configuration Debug] [-Samples] [<name>=<src> ...]

Copies built mod output into one Mods folder, a subfolder per mod. This is what `exmod client` and
`exmod server` use to lay out the mods they launch, and what the VS Code launch-prep tasks call.

With no <name>=<src> pairs, every built mod in the checkout is staged - built first if it isn't
yet - under its own modid, followed by the live mod exmod.json's `live` names (current series only)
and their runtime dependency mods (see `exmod provision mods`).
-Samples stages the sample set instead: the samples and the mods they depend on. With no -Dest, the destination is bin/Mods for the current series, or
bin/Mods-<x.y> for an older one named with -Version.

Either can still be given explicitly: -Dest <path> <name>=<src> [<name>=<src> ...] copies exactly
those sources under those names, unbuilt, into exactly that folder - the same as it always has.
'@

#endregion
#region logs

# Prints the tail of one client or server log. Fails with the list of logs that do exist when the
# one asked for is not among them - more useful than "file not found" when, say, a fresh server
# that has never crashed is asked for its crash log. In WSL with interop and without -Linux, the
# client's default data path is Windows' store, the one `client` runs the Windows client on, read
# through its /mnt path.
function Invoke-Logs([string[]]$Argv) {
  $positional = @(Get-Positional $Argv @('-Kind', '-Lines', '-DataPath') @('-Follow', '-Linux'))
  $target = if ($positional.Count -gt 0) { $positional[0] } else { 'client' }
  if ($target -notin @('client', 'server')) { throw "logs needs 'client' or 'server', got '$target'." }

  $kind = Get-Opt $Argv '-Kind' 'main'
  $lines = [int](Get-Opt $Argv '-Lines' 200)
  $follow = Get-Flag $Argv '-Follow'
  $dataPath = Get-Opt $Argv '-DataPath' $null
  if (-not $dataPath) {
    $dataPath = if ($target -eq 'server') { Join-Path $RepoRoot '.gamedata/server' }
    elseif (-not (Get-Flag $Argv '-Linux') -and (Test-WslInterop)) {
      $store = Get-WindowsUserStore
      if (-not $store) { throw 'Windows %LOCALAPPDATA% could not be read through cmd.exe; pass -Linux for the Linux client''s logs.' }
      Convert-WslPath "$store\data\$(Get-ExmodProfile)"
    }
    else { Get-ClientDataPath }
  }
  Initialize-ClientSettings $dataPath

  # A client run logs into its repository's own folder under Logs; a data path the client last ran
  # in without one still has its logs directly in Logs.
  $logsDir = Join-Path $dataPath 'Logs'
  if ($target -eq 'client') {
    $repoLogs = Get-ClientLogPath $dataPath
    if (Test-Path $repoLogs) { $logsDir = $repoLogs }
  }
  $logPath = Join-Path $logsDir "$target-$kind.log"

  if (-not (Test-Path $logPath)) {
    $existing = if (Test-Path $logsDir) {
      @(Get-ChildItem $logsDir -Filter "$target-*.log" -File | ForEach-Object { $_.Name })
    } else { @() }
    $have = if ($existing) { $existing -join ', ' } else { '(none - the data path has no Logs folder yet)' }
    throw "No $target-$kind.log under $logsDir. Logs that do exist: $have"
  }

  Write-Host "Reading $logPath"
  Get-Content -Path $logPath -Tail $lines -Wait:$follow
}


Add-ExmodCommand -Group run -Name logs -Summary 'tail a client or server log' -Action {
  param([string[]]$Argv) Invoke-Logs $Argv
} -Detail @'
exmod logs [client|server] [-Kind main|debug|audit|chat|crash|build] [-Lines <n>] [-Follow]
           [-DataPath <path>] [-Linux]

Prints the tail of one log. Client logs live at <dataPath>/Logs/<checkout folder>/client-<kind>.log,
or <dataPath>/Logs/client-<kind>.log when that folder does not exist; the default data path is the
one `exmod client` uses, <store>/data/default (see `exmod help client`), which in WSL with interop
is Windows' store unless -Linux is given. Server logs live at
<dataPath>/Logs/server-<kind>.log (default: .gamedata/server, the same default `exmod server` uses).
Fails with the list of logs that do exist when the one asked for is not among them.

  -Kind      main (the default), debug, audit, chat, crash, or build
  -Lines     lines to print from the end (default: 200)
  -Follow    keep tailing it live, like tail -f
  -DataPath  data path to read from instead of the default for client/server
  -Linux     in WSL, read the Linux client's logs instead of the Windows one's
'@

#endregion
