# Packaging and release: turning the checkout into the files people download.
#
#   exmod pack      every mod, or one sample, zipped for the current game version
#   exmod bundle    the developer bundle: test harness, generators, docs
#   exmod nuget     the NuGet packages
#   exmod release   check that a version is ready to tag

#region cake

# pack/ is a console project, so its targets run through `dotnet run` and take their arguments
# after the `--`; the repo root goes in as `--repo` so BuildContext resolves every mod and output
# path against the calling repo rather than this checkout. CakeBuild.csproj needs a
# VintagestoryAPI.dll to compile against, and since it now lives in its own repository it cannot
# find one relative to itself, so that goes in too, the same override the csproj already reads for
# a manual `dotnet run` (`-p:VINTAGE_STORY=`).
function Invoke-CakeTarget([string]$Target, [string]$Configuration, [string[]]$Extra = @()) {
  Push-Location $RepoRoot
  try {
    $game = Resolve-GameInstall $CurrentGameVersion 'server'
    $cakeArgs = @('run', '--project', (Join-Path $ToolsRoot 'pack'), "-p:VINTAGE_STORY=$game", '--', '--repo', $RepoRoot)
    if ($Target) { $cakeArgs += "--target=$Target" }
    if ($Configuration) { $cakeArgs += "--configuration=$Configuration" }
    $cakeArgs += $Extra
    dotnet @cakeArgs
    if ($LASTEXITCODE -ne 0) {
      throw "Cake target '$(if ($Target) { $Target } else { 'Default' })' failed."
    }
  } finally {
    Pop-Location
  }
}

#endregion

#region dev tools

# The dev tools mod's id, and the assemblies no released mod holds: a playtest pack holds them. The developer
# bundle holds ExpandedLib.Setups.dll, which the harness references.
$DevToolsModId = 'exlibdev'
$DevToolsAssemblies = @('ExpandedLib.DevTools.dll', 'ExpandedLib.Setups.dll')

# One "<zip>: <why>" line for every zip under $Releases that is the dev tools mod or holds one of its assemblies.
function Get-DevToolsZips([string]$Releases) {
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  foreach ($zip in Get-ChildItem -LiteralPath $Releases -Recurse -File -Filter '*.zip' -ErrorAction SilentlyContinue) {
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zip.FullName)
    try {
      $info = $archive.GetEntry('modinfo.json')
      if ($info) {
        $reader = [System.IO.StreamReader]::new($info.Open())
        try { $modid = ($reader.ReadToEnd() | ConvertFrom-Json).modid } finally { $reader.Dispose() }
        if ($modid -ieq $DevToolsModId) { "$($zip.Name): is the mod $DevToolsModId" }
      }
      $bundle = $zip.Name -like 'exlib-testing_*'
      foreach ($held in $DevToolsAssemblies) {
        if ($bundle -and $held -ieq 'ExpandedLib.Setups.dll') { continue }
        if ($archive.Entries | Where-Object { $_.Name -ieq $held }) { "$($zip.Name): holds $held" }
      }
    } finally {
      $archive.Dispose()
    }
  }
}

#endregion

#region released history

# A mod's history is the versions of it marked in the `shippedCodes` files of its record (Get-ReleaseRecords) and in the files its exmod.json
# entry lists under `history`. The entry's `released: false` marks a mod that needs none, and its
# `firstVersion` drops the changelog headings below it.

function Get-ModEntry([string]$Folder) { return (Get-ExmodManifest).mods.$Folder }

# The history of $Mod (a Get-ModManifests record): @{ Versions; Absent } with Absent the listed files
# that are not there.
function Get-ModHistory($Mod) {
  $entry = Get-ModEntry $Mod.Folder
  $listed = @(if ($entry.PSObject.Properties['history']) { $entry.history | ForEach-Object { Join-Path $RepoRoot $_ } })
  $id = [regex]::Escape($Mod.ModId)
  $marks = @(
    "(?m)^# $id (\S+)[ \t]*\r?$",
    "ReleasedHistory\.Register\(\s*`"$id`"\s*,\s*`"([^`"]+)`"",
    "\[`"$id`"\]\s*=\s*`"([^`"]+)`""
  )
  $versions = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
  $record = Get-ReleaseRecords | Where-Object { $_.Mods -contains $Mod.Folder } | Select-Object -First 1
  foreach ($file in @(if ($record) { $record.Files }) + $listed) {
    if (-not (Test-Path -LiteralPath $file)) { continue }
    $text = "$(Get-Content -LiteralPath $file -Raw)"
    foreach ($mark in $marks) {
      foreach ($m in [regex]::Matches($text, $mark)) { $null = $versions.Add($m.Groups[1].Value) }
    }
  }
  return @{ Versions = $versions; Absent = @($listed | Where-Object { -not (Test-Path -LiteralPath $_) }) }
}

# The newest released changelog heading of $Mod, below the version core $Below when given; $null when none. A
# -dev version is never released.
function Get-LastReleased($Mod, [version]$Below = $null) {
  $entry = Get-ModEntry $Mod.Folder
  $first = if ($entry.PSObject.Properties['firstVersion']) { [version]$entry.firstVersion } else { $null }
  foreach ($v in Get-ChangelogVersions $Mod.Changelog) {
    if ($v -match '-dev\b') { continue }
    $core = [version]($v -replace '-.*$')
    if ($first -and $core -lt $first) { continue }
    if ($Below -and $core -ge $Below) { continue }
    return $v
  }
  return $null
}

# The newest version of $Mod a release tag names, from its firstVersion on; $null when none, as in a clone without tags.
function Get-LastTagged($Mod) {
  $entry = Get-ModEntry $Mod.Folder
  $first = if ($entry.PSObject.Properties['firstVersion']) { [version]$entry.firstVersion } else { $null }
  $prefix = if ($Mod.Area) { "$($Mod.Area)/v" } else { 'v' }
  foreach ($tag in @(git -C $RepoRoot -c versionsort.suffix=- tag --list "${prefix}[0-9]*" --sort=-v:refname 2>$null)) {
    $v = $tag.Substring($prefix.Length)
    if ($v -notmatch '^\d+\.\d+\.\d+(-|$)') { continue }
    if ($first -and [version]($v -replace '-.*$') -lt $first) { continue }
    return $v
  }
  return $null
}

function Test-ModReleased($Mod) {
  $entry = Get-ModEntry $Mod.Folder
  return -not ($entry.PSObject.Properties['released'] -and $entry.released -eq $false)
}

# Why the history of $Mod cannot vouch for its releases, or $null: a listed file is not there, no version
# is recorded, or the last released one of its changelog or tags or one of $Packed is not.
function Get-HistoryFault($Mod, [string[]]$Packed = @()) {
  if (-not (Test-ModReleased $Mod)) { return $null }
  $history = Get-ModHistory $Mod
  if ($history.Absent) { return "no history file at $($history.Absent -join ', ')" }
  if ($history.Versions.Count -eq 0) { return "no history records a version of $($Mod.ModId)" }
  $missing = @(@(Get-LastReleased $Mod) + @(Get-LastTagged $Mod) + $Packed | Where-Object { $_ -and -not $history.Versions.Contains($_) } |
      Select-Object -Unique)
  if ($missing) { return "not in its history: $($missing -join ', ')" }
  return $null
}

# The version that must be recorded before $Version is packed: the preview before a numbered prerelease,
# else the last release below it; $null when there is none.
function Get-VersionBefore($Mod, [string]$Version) {
  if ($Version -match '^(.+-[A-Za-z]+\.)(\d+)$' -and [int]$Matches[2] -gt 1) {
    return "$($Matches[1])$([int]$Matches[2] - 1)"
  }
  return Get-LastReleased $Mod ([version]($Version -replace '-.*$'))
}

# Throws while a mod of $Folders has no record of the version before it.
function Assert-PreviousVersionsRecorded([string[]]$Folders) {
  foreach ($mod in Get-ModManifests | Where-Object { $Folders -contains $_.Folder }) {
    if (-not (Test-ModReleased $mod)) { continue }
    $history = Get-ModHistory $mod
    if ($history.Absent) { throw "$($mod.ModId) has no history file at $($history.Absent -join ', ')" }
    if ($history.Versions.Contains($mod.Version)) { continue }
    $before = Get-VersionBefore $mod $mod.Version
    if ($before -and -not $history.Versions.Contains($before)) {
      throw "$($mod.ModId) $before, the version before $($mod.Version), was never recorded."
    }
  }
}

# Writes the released snapshot a record's `releaseSnapshot`, $Spec, describes: its tests, filtered by `filter`,
# run with the variable `env` set to the file's name and write <folder>/<name>.json, and may write files of the
# same name in folders beneath it. The name is the packed versions; a file that exists is never overwritten, and
# a copy equal to the last one of its folder is dropped.
function Add-ReleaseSnapshot([string[]]$Versions, $Spec) {
  if (-not $Spec) { return }
  $folder = Join-Path $RepoRoot $spec.folder
  $base = ($Versions | ForEach-Object { $_ -replace ' ', '-' }) -join '_'
  $name = $base
  $earlier = @()
  for ($n = 2; Get-ChildItem $folder -Recurse -File -Filter "$name.json" -ErrorAction SilentlyContinue; $n++) {
    $earlier = @("$name.json") + $earlier
    $name = "$base.$n"
  }
  $file = Join-Path $folder "$name.json"
  Write-Step "Released snapshot $name"
  $saved = @{ $spec.env = [Environment]::GetEnvironmentVariable($spec.env); EXMOD_TEST_HOSTS = $env:EXMOD_TEST_HOSTS }
  try {
    [Environment]::SetEnvironmentVariable($spec.env, $name)
    $env:EXMOD_TEST_HOSTS = 'none'
    Invoke-Test @('-Filter', $spec.filter)
  } finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
  }
  if (-not (Test-Path -LiteralPath $file)) { throw "The tests wrote no released snapshot at $file." }
  foreach ($written in @(Get-ChildItem $folder -Recurse -File -Filter "$name.json")) {
    $last = $earlier | ForEach-Object { Join-Path $written.DirectoryName $_ } |
      Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($last -and (Get-FileHash -LiteralPath $last).Hash -eq (Get-FileHash -LiteralPath $written.FullName).Hash) {
      Remove-Item -LiteralPath $written.FullName
    }
  }
}

#endregion

#region pack

# The manifest key of the sample $Name, its modinfo's version checked against what a pack of it needs:
# every dependency on a mod of this repository names that mod's version here.
function Get-PackedSample([string]$Name) {
  $samples = if ((Get-ExmodManifest).PSObject.Properties['samples']) { Get-ExmodSamples } else { @{} }
  $id = @($samples.Keys) | Where-Object { $_ -ieq $Name }
  if (-not $id) { throw "exmod.json names no sample $Name. Samples: $(@($samples.Keys) -join ', ')" }
  $info = Get-Content (Join-Path (Split-Path $samples[$id].Project -Parent) 'modinfo.json') -Raw | ConvertFrom-Json
  foreach ($mod in Get-ModManifests) {
    $needs = $info.dependencies.PSObject.Properties[$mod.ModId]
    if ($needs -and $needs.Value -ne $mod.Version) {
      throw "$id depends on $($mod.ModId) $($needs.Value), and this checkout's $($mod.ModId) is $($mod.Version)."
    }
  }
  return @{ Id = $id; ModId = $info.modid; Version = $info.version }
}

# The manifest keys of $Folders and of the mods here they depend on, directly or through one another, in manifest
# order.
function Get-ModsWithDependencies([string[]]$Folders) {
  $mods = @(Get-ModManifests)
  $wanted = @($Folders)
  for ($i = 0; $i -lt $wanted.Count; $i++) {
    $depends = ($mods | Where-Object { $_.Folder -eq $wanted[$i] }).Depends
    if (-not $depends) { continue }
    foreach ($id in $depends.PSObject.Properties.Name) {
      $wanted += @($mods | Where-Object { $_.ModId -eq $id -and $wanted -notcontains $_.Folder } | ForEach-Object { $_.Folder })
    }
  }
  return @($mods.Folder | Where-Object { $wanted -contains $_ })
}

# Every mod, or with -Mod one and those it depends on, built for every supported game version and zipped into dist/Releases/<gameVersion>/.
# Cake rebuilds from scratch (it wipes each mod's bin first), so this is minutes, not seconds.
function Invoke-Pack([string[]]$Argv) {
  $configuration = Get-Opt $Argv '-Configuration' 'Release'
  $all = Get-Flag $Argv '-All'
  $playtest = Get-Flag $Argv '-Playtest'
  $output = Get-Opt $Argv '-Output'
  $dryRun = Get-Flag $Argv '-DryRun'
  $sample = Get-Opt $Argv '-Sample'
  $one = Get-Opt $Argv '-Mod'
  if ($one -and ($all -or $playtest -or $sample)) { throw 'exmod pack -Mod takes no -All, no -Playtest and no -Sample.' }
  $folders = @(Get-ModManifests | ForEach-Object { $_.Folder })
  if ($one) {
    $one = $folders | Where-Object { $_ -ieq $one }
    if (-not $one) { throw "exmod.json names no mod $(Get-Opt $Argv '-Mod'). Mods: $($folders -join ', ')" }
    $folders = @(Get-ModsWithDependencies $one)
  }
  if ($sample -and ($all -or $playtest)) { throw 'exmod pack -Sample takes no -All and no -Playtest.' }
  if ($playtest -and $all) { throw 'exmod pack -Playtest takes no -All: the developer bundle and the packages are release files.' }
  if ($playtest -and -not (Get-ExmodManifest).PSObject.Properties['live']) {
    throw "exmod pack -Playtest packs the live mod exmod.json's 'live' names, and it names none."
  }

  $packed = if ($sample) { Get-PackedSample $sample }
  $folder = if ($output) { $output } elseif ($playtest) { 'dist/Playtest' } elseif ($packed) { 'dist/Samples' }
    else { 'dist/Releases' }
  $releases = if ([System.IO.Path]::IsPathRooted($folder)) { $folder } else { Join-Path $RepoRoot $folder }
  $cake = @()
  if ($playtest) { $cake += '--playtest' }
  if ($playtest -or $output -or $packed) { $cake += "--output=$releases" }
  if ($packed) { $cake += "--sample=$($packed.Id)" }
  if ($one) { $cake += "--mods=$($folders -join ',')" }
  # The dispatcher takes -Verbose as a common parameter, so a command line's never reaches $Argv.
  if ((Get-Flag $Argv '-Verbose') -or ($VerbosePreference -eq 'Continue')) { $cake += '--list-left-out' }

  $records = @(if ($configuration -eq 'Release' -and -not $packed) {
      Get-ReleaseRecords | Where-Object { -not $one -or $_.Mods -contains $one }
    })
  foreach ($record in $records) {
    Assert-PreviousVersionsRecorded @($record.Mods | Where-Object { $folders -contains $_ })
    Assert-PackedVersionsListed $record $releases
  }

  if ($dryRun) {
    $mods = if ($packed) { $packed } else { Get-ModManifests | Where-Object { $folders -contains $_.Folder } }
    Write-Host "packs: $(@($mods | ForEach-Object { "$($_.ModId) $($_.Version)" }) -join ', ')"
    Write-Host "into: $releases"
    Write-Host "records: $(if ($records) { @($records.Files) -join ', ' } else { 'nothing' })"
    return
  }

  Invoke-WithBuildLock {
    Write-Step "Mod zips ($configuration)"
    Invoke-CakeTarget '' $configuration $cake

    if ($all) {
      Invoke-Bundle $Argv
      Invoke-Nuget $Argv
    }
  }

  if (-not $playtest) {
    $refused = @(Get-DevToolsZips $releases)
    if ($refused) { throw "Not a release, do not hand these out:`n$($refused -join "`n")" }
  }

  if ($records) {
    Write-Step 'Shipped codes'
    $zipped = @(Get-PackedModZips $releases)
    Add-PackToShippedCodes $zipped $CurrentGameVersion $records
    foreach ($record in $records) {
      $own = @(Select-RecordZips $zipped $record)
      if ($own) { Add-ReleaseSnapshot @($own | ForEach-Object { Get-ZipModVersion $_.Name }) $record.Snapshot }
    }
  }

  $zips = @(Get-ChildItem $releases -Recurse -Filter '*.zip' -ErrorAction SilentlyContinue)
  Write-Host ''
  Write-Host "$($zips.Count) archive(s) in ${folder}:" -ForegroundColor Green
  foreach ($z in $zips) {
    Write-Host ('  {0}  {1:N0} KB' -f [System.IO.Path]::GetRelativePath($releases, $z.FullName), ($z.Length / 1KB))
  }
}

Add-ExmodCommand -Group package -Name pack -Summary 'zip every mod, one mod or one sample, for the current game version' -Action {
  param([string[]]$Argv) Invoke-Pack $Argv
} -Detail @'
exmod pack [-Configuration Release|Debug] [-All] [-Playtest] [-Mod <id>] [-Sample <id>] [-Output <path>] [-DryRun] [-Verbose]

Builds every mod for the current game version and zips one archive per mod into
dist/Releases/<gameVersion>/. The archives carry the publish output, its assets, the mod icon, the
mod's modinfo, LICENSE.txt and NOTICE.txt. A pack that leaves the dev tools mod (exlibdev), or one
of its assemblies, in the folder fails; the developer bundle holds ExpandedLib.Setups.dll.

Assets are taken from the publish output rather than from the source tree, so what the csproj
filters out stays out. A mod, or the developer bundle, with a file that holds the path of the repository or of
the user's home folder is refused, naming the file and the path.

A pack in the Release configuration of a repository whose exmod.json names `shippedCodes` adds the
packed versions' codes to that list (see `exmod shippedcodes`) and, with `releaseSnapshot`, writes a snapshot of
their codes and saved keys, and what else its tests record of a release. It is refused while the version before one it packs is in no history (the
preview before a numbered prerelease, else the last release in the changelog below it), or a version the
last pack left in the same folder is not in the list. -Playtest records too: its worlds are players' worlds.
A mod whose entry in `mods` has `shippedCodes` and `releaseSnapshot` of its own is recorded in those alone.

  -All       also build the developer bundle and the NuGet packages, which is what a release needs
  -Playtest  the playtester bundle: every mod and the live mod exmod.json's `live` names, into
             dist/Playtest/<gameVersion>/; takes no -All
  -Mod       one mod of exmod.json's `mods` and the mods here it depends on, zipped like a whole pack; only
             the record that mod belongs to is checked and written. Takes no -All, no -Playtest and no -Sample
  -Sample    one sample exmod.json's `samples` names, zipped like a mod into dist/Samples/<gameVersion>/;
             no mod or other sample is packed and nothing is recorded. Refused when its modinfo names another
             version of a mod here than that mod's own; takes no -All and no -Playtest
  -Output    another folder for the archives, and with -All for the packages; only its
             <gameVersion> subfolder is emptied first
  -DryRun    make the refusals above and print what would be packed and recorded; build and write nothing
  -Verbose   list each file and lang line a mod that declares releases leaves out of its zip, and each
             shape, texture, sound and layout nothing reaches, which stays
'@

#endregion

#region bundle

# The harness dev bundle: ExpandedLib.Testing.dll, the assemblies it compiles against, the XML docs
# and the source generators. Built for the current game version only.
function Invoke-Bundle([string[]]$Argv) {
  $configuration = Get-Opt $Argv '-Configuration' 'Release'
  $output = Get-Opt $Argv '-Output'
  if ($output -and -not [System.IO.Path]::IsPathRooted($output)) { $output = Join-Path $RepoRoot $output }
  Write-Step "Developer bundle ($configuration)"
  Invoke-CakeTarget 'PackageTesting' $configuration @(if ($output) { "--output=$output" })
}

Add-ExmodCommand -Group package -Name bundle -Summary 'the developer bundle: harness and generators' -Action {
  param([string[]]$Argv) Invoke-Bundle $Argv
} -Detail @'
exmod bundle [-Configuration Release|Debug] [-Output <path>]

Builds the developer bundle - exlib-testing_<version>.zip - and leaves it beside the mod zips in
dist/Releases/<gameVersion>/. It holds ExpandedLib.Testing.dll; ExpandedLib.Setups.dll, exlib.dll and
exlib.industry.dll, which it compiles against; their XML documentation files; the source generators under analyzers/, LICENSE.txt, NOTICE.txt and a
README explaining how to reference them from a test project outside this repo.

The harness is a developer library rather than a game mod, so it is not a mod zip. It is built for
the current game version only.
'@

#endregion

#region nuget

# The packable projects named by exmod.json's `packages`. Each reads its version from this
# repository's exmod.json `tools` value (see each csproj), so a release bumps one number and
# both follow.
function Invoke-Nuget([string[]]$Argv) {
  $configuration = Get-Opt $Argv '-Configuration' 'Release'
  $out = Get-Opt $Argv '-Output' 'dist/nuget'
  $outFull = if ([System.IO.Path]::IsPathRooted($out)) { $out } else { Join-Path $RepoRoot $out }

  $projects = @(Get-ExmodPackages)

  Write-Step "NuGet packages ($configuration) -> $out"
  Push-Location $RepoRoot
  try {
    foreach ($p in $projects) {
      dotnet pack $p -c $configuration -o $outFull
      if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for $p." }
    }
  } finally {
    Pop-Location
  }

  foreach ($n in Get-ChildItem $outFull -Filter '*.nupkg' -ErrorAction SilentlyContinue) {
    Write-Host "  $($n.Name)"
  }
}

Add-ExmodCommand -Group package -Name nuget -Summary 'the NuGet packages' -Action {
  param([string[]]$Argv) Invoke-Nuget $Argv
} -Detail @'
exmod nuget [-Configuration Release|Debug] [-Output <path>]

Packs the projects this repository's exmod.json names under `packages` into dist/nuget (or
-Output), each as its own .nupkg.

Each packable project reads its own version from exmod.json, so a release bumps one number for
all of them. Nothing here pushes to NuGet.org: that is a separate decision, taken by the push step of
release-lib.yml and release-tools.yml, which is gated on the NUGET_USER repository variable.
'@

#endregion

#region release

# Reads the newest released heading of a keep-a-changelog file: the first "## [x.y.z]" after
# "## [Unreleased]", a released heading's version allowed a SemVer prerelease suffix
# (e.g. "## [0.8.0-preview.3]"). Returns $null when the file has no released entry at all.
function Get-ChangelogVersion([string]$Path) {
  return @(Get-ChangelogVersions $Path) | Select-Object -First 1
}

# Every released heading of the changelog, in file order; "## [x.y.z] - Unreleased" is not one.
function Get-ChangelogVersions([string]$Path) {
  if (-not (Test-Path $Path)) { return }
  foreach ($line in Get-Content $Path) {
    $m = [regex]::Match($line, '^##\s*\[(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)\](?!\s*-\s*Unreleased\b)')
    if ($m.Success) { $m.Groups[1].Value }
  }
}

# Every mod the manifest names as its modinfo record plus the paths a release cares about.
function Get-ModManifests() {
  $out = @()
  foreach ($mod in (Get-ExmodMods).GetEnumerator()) {
    $modinfoPath = Join-Path (Split-Path $mod.Value.Project -Parent) 'modinfo.json'
    if (-not (Test-Path $modinfoPath)) { continue }
    $modinfo = Get-Content $modinfoPath -Raw | ConvertFrom-Json
    # The nearest CHANGELOG.md from the mod's folder up to the repository root.
    $dir = $mod.Value.Path
    while ($dir.Length -gt $RepoRoot.Length -and -not (Test-Path (Join-Path $dir 'CHANGELOG.md'))) {
      $dir = Split-Path $dir -Parent
    }
    $changelog = Join-Path $dir 'CHANGELOG.md'
    $out += [pscustomobject]@{
      Area      = if ($dir -ne $RepoRoot) { Split-Path $dir -Leaf }
      Folder    = $mod.Key
      ModId     = $modinfo.modid
      Version   = $modinfo.version
      Depends   = $modinfo.dependencies
      Changelog = $changelog
    }
  }
  return $out
}

# The published versions on the mod DB, or $null when the lookup fails. Read-only, and only when
# -Online asks: the command has to work on a machine with no network.
function Get-PublishedVersions([string]$ModId) {
  try {
    $record = Invoke-RestMethod -Uri "https://mods.vintagestory.at/api/mod/$ModId" -TimeoutSec 15
    if (-not $record.mod.releases) { return @() }
    return @($record.mod.releases | ForEach-Object { $_.modversion })
  } catch {
    return $null
  }
}

# Checks a release is ready to tag, and prints the commands that would do it. This command never
# writes: not the working tree, not a tag, not the remote. Tagging stays a deliberate act.
function Invoke-Release([string[]]$Argv) {
  $online = Get-Flag $Argv '-Online'
  $wantVersion = Get-Opt $Argv '-Version'
  $modFilter = Get-Opt $Argv '-Mod'

  $checks = [System.Collections.Generic.List[object]]::new()
  function Add-Check([string]$Name, [string]$Status, [string]$Detail) {
    $checks.Add([pscustomobject]@{ Name = $Name; Status = $Status; Detail = $Detail })
  }

  Push-Location $RepoRoot
  try {
    $mods = @(Get-ModManifests)
    # -Mod tools or -Mod shapes names a product of versions.json rather than a mod: its changelog is
    # in its own tools/ folder and it ships as packages rather than zips.
    $toolsRelease = $modFilter -in @('tools', 'shapes')
    if ($toolsRelease) {
      $folder = if ($modFilter -eq 'tools') { 'exmod' } else { 'shapes' }
      $mods = @([pscustomobject]@{
        ModId = $modFilter; Folder = $modFilter; Version = $VersionTable.products.$modFilter; Depends = $null
        Area = $modFilter
        Changelog = Join-Path $RepoRoot "tools/$folder/CHANGELOG.md"
      })
    }
    if ($modFilter) {
      $mods = @($mods | Where-Object { $_.Folder -eq $modFilter -or $_.ModId -eq $modFilter })
      if (-not $mods) { throw "No mod '$modFilter' under mods/." }
    }
    if ($wantVersion -and $mods.Count -gt 1) { throw 'exmod release -Version is one mod''s number: name it with -Mod.' }
    $byId = @{}
    foreach ($m in Get-ModManifests) { $byId[$m.ModId] = $m }

    Write-Step 'Versions'
    foreach ($m in $mods) {
      Write-Host ('  {0,-6} {1,-8} {2}' -f $m.ModId, $m.Version, $m.Changelog.Substring($RepoRoot.Length + 1))
    }

    $dirty = @(git status --porcelain)
    if ($dirty.Count -eq 0) {
      Add-Check 'working tree' 'PASS' 'clean'
    } else {
      Add-Check 'working tree' 'FAIL' "$($dirty.Count) uncommitted change(s); a tag would not describe what ships"
    }

    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    Add-Check 'branch' 'INFO' $branch

    # The changelog's newest released heading is what a player reads to learn what this version is.
    # A modinfo ahead of it means the entry was never written, or was left under Unreleased.
    foreach ($m in $mods) {
      $logged = Get-ChangelogVersion $m.Changelog
      if ($logged -eq $m.Version) {
        Add-Check "changelog ($($m.ModId))" 'PASS' "newest entry is $logged"
      } elseif (-not $logged) {
        Add-Check "changelog ($($m.ModId))" 'FAIL' 'no released entry at all'
      } else {
        Add-Check "changelog ($($m.ModId))" 'FAIL' "modinfo says $($m.Version), newest entry is $logged"
      }
    }

    # A modinfo dependency is a MINIMUM the game checks, not a pin, so a stale one passes the load
    # check and then fails at runtime against the sibling that actually shipped.
    foreach ($m in $mods) {
      if (-not $m.Depends) { continue }
      foreach ($dep in $m.Depends.PSObject.Properties) {
        if (-not $byId.ContainsKey($dep.Name)) { continue }
        $have = $byId[$dep.Name].Version
        if ($dep.Value -eq $have) {
          Add-Check "depends ($($m.ModId) -> $($dep.Name))" 'PASS' $dep.Value
        } else {
          Add-Check "depends ($($m.ModId) -> $($dep.Name))" 'FAIL' "declares $($dep.Value), sibling is at $have"
        }
      }
    }

    $tags = @(foreach ($m in $mods) {
        $version = if ($wantVersion) { $wantVersion } else { $m.Version }
        [pscustomobject]@{
          ModId = $m.ModId; Area = $m.Area; Version = $version
          Name  = if ($m.Area) { "$($m.Area)/v$version" } else { "v$version" }
        }
      })
    foreach ($t in $tags) {
      $existing = @(git tag -l $t.Name) + @(git tag -l $t.Version)
      if ($existing.Count -eq 0) {
        Add-Check "tag $($t.Name)" 'PASS' 'free'
      } else {
        Add-Check "tag $($t.Name)" 'FAIL' "already exists: $($existing -join ', ')"
      }
    }

    $releases = Join-Path $RepoRoot 'dist/Releases'
    if (Get-ModManifests | Where-Object { $_.ModId -ieq $DevToolsModId }) {
      Add-Check 'dev tools' 'FAIL' "exmod.json's mods name $DevToolsModId, which is never released"
    }
    foreach ($line in Get-DevToolsZips $releases) { Add-Check 'dev tools' 'FAIL' "dist/Releases holds $line" }
    if ($toolsRelease) {
      Add-Check 'archives' 'INFO' 'the tools ship as the packages the release workflow packs'
    } else {
      foreach ($t in $tags) {
        $zips = @(Get-ChildItem $releases -Recurse -Filter "$($t.ModId)_$($t.Version)*.zip" -ErrorAction SilentlyContinue)
        if ($zips.Count -gt 0) {
          Add-Check "archives ($($t.ModId))" 'PASS' "$($zips.Count) zip(s) for $($t.Version) in dist/Releases"
        } else {
          Add-Check "archives ($($t.ModId))" 'WARN' "nothing for $($t.Version) in dist/Releases; run exmod pack -All"
        }
      }
    }

    if (-not $toolsRelease) {
      $packedZips = @(Get-PackedModZips $releases | ForEach-Object { Get-ZipModVersion $_.Name })
      foreach ($m in $mods) {
        $packed = @($packedZips | Where-Object { ($_ -split ' ')[0] -eq $m.ModId } | ForEach-Object { ($_ -split ' ')[1] })
        $fault = Get-HistoryFault $m $packed
        if ($fault) {
          Add-Check "shipped ($($m.ModId))" 'FAIL' $fault
        } elseif (-not (Test-ModReleased $m)) {
          Add-Check "shipped ($($m.ModId))" 'INFO' 'exmod.json says it was never released'
        } else {
          Add-Check "shipped ($($m.ModId))" 'PASS' "$((Get-ModHistory $m).Versions.Count) version(s) in its history"
        }
      }
    }

    if ($online -and -not $toolsRelease) {
      foreach ($m in $mods) {
        $published = Get-PublishedVersions $m.ModId
        if ($null -eq $published) {
          Add-Check "mod DB ($($m.ModId))" 'WARN' 'lookup failed'
        } elseif ($published -contains $m.Version) {
          Add-Check "mod DB ($($m.ModId))" 'WARN' "$($m.Version) is already published"
        } else {
          $newest = if ($published.Count -gt 0) { $published[0] } else { 'nothing' }
          Add-Check "mod DB ($($m.ModId))" 'INFO' "published: $newest; this release would span $($published.Count) version(s) of notes"
        }
      }
    }

    Write-Step 'Checks'
    $width = ($checks | ForEach-Object { $_.Name.Length } | Measure-Object -Maximum).Maximum
    foreach ($c in $checks) {
      $colour = switch ($c.Status) {
        'PASS' { 'Green' }
        'FAIL' { 'Red' }
        'WARN' { 'Yellow' }
        default { 'Gray' }
      }
      Write-Host ('  {0}  {1,-4}  {2}' -f $c.Name.PadRight($width), $c.Status, $c.Detail) -ForegroundColor $colour
    }

    $failed = @($checks | Where-Object { $_.Status -eq 'FAIL' })
    Write-Host ''
    if ($failed.Count -gt 0) {
      Write-Host "$($failed.Count) check(s) failed - not ready to tag." -ForegroundColor Red
      exit 1
    }

    Write-Host "Ready to tag $($tags.Name -join ', ')." -ForegroundColor Green
    if (-not $toolsRelease) {
      Write-Host 'Before a build is handed out: exmod pack (the code guard), then exmod worlds -Pack <folder of its zips> (the world check).'
    }
    Write-Host 'Nothing here writes git. To release, run these yourself:'
    Write-Host ''
    foreach ($t in $tags) {
      Write-Host "  git tag -a $($t.Name) -m `"$($t.Version)`""
      Write-Host "  git push origin $($t.Name)"
    }
    Write-Host ''
    foreach ($area in @($tags.Area | Where-Object { $_ } | Select-Object -Unique)) {
      $workflow = ".github/workflows/release-$area.yml"
      if (Test-Path (Join-Path $RepoRoot $workflow)) {
        Write-Host "$workflow runs on a $area/v* tag."
      } else {
        Write-Host "There is no $workflow to publish a $area/v* tag."
      }
    }
  } finally {
    Pop-Location
  }
}

Add-ExmodCommand -Group package -Name release -Summary 'check that a version is ready to tag' -Action {
  param([string[]]$Argv) Invoke-Release $Argv
} -Detail @'
exmod release [-Version <x.y.z>] [-Mod <name>] [-Online]

Checks a release is ready and prints the commands that would tag it. It never writes: not the tree,
not a tag, not the remote.

What it checks:
  working tree     clean, so the tag describes what ships
  changelog        each mod's modinfo version has a matching released heading, not one still sitting
                   under Unreleased
  depends          a modinfo dependency on a sibling mod names that sibling's current version. The
                   game treats a dependency as a MINIMUM rather than a pin, so a stale one loads and
                   then fails at runtime - this is the check that catches it before release
  tag              each mod's <folder>/v<version> is free, <folder> being the one that holds its CHANGELOG.md
                   (lib/v<version> for exlib, iiex/v<version> for iiex) and v<version> when that is the
                   repository root; tools/v<version> and shapes/v<version> for -Mod tools and -Mod shapes
  shipped          each mod's history (the `shippedCodes` files and the files its exmod.json entry lists
                   under `history`) holds its last released version, the newest changelog heading and the
                   newest release tag not below `firstVersion`, and every version zipped in dist/Releases.
                   A heading that says Unreleased and a -dev version are not released. Fails when a listed
                   file is not there or no version is recorded; an entry with `released: false` passes
  archives         dist/Releases holds each mod at its version
  dev tools        fails when exmod.json's mods name exlibdev, or a zip in dist/Releases is that mod or
                   holds one of its assemblies; printed only when it fails

With -Mod tools or -Mod shapes the version is that product's in versions.json, the changelog the one in
tools/exmod or tools/shapes, and the archives check does not apply: they ship as packages.

  -Version   the version to check the tag for; defaults to the first mod's modinfo version
  -Mod       check one mod rather than all of them, or the product `tools` or `shapes`
  -Online    also ask the mod DB what is already published, to see what this release spans
'@

#endregion
