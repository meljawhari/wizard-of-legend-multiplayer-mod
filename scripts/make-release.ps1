# Builds the file that players get, WolMultiplayer-vX.Y.Z.zip, and checks what is in it. Publishes nothing: that stays a step for a
# person (AGENTS.md "Publishing a release"). Needs the game's folder in local.props and starts no game.
#
#   .\scripts\make-release.ps1                  a release: the version in the project, in Plugin.cs and in CHANGELOG.md must be the same,
#                                               and nothing may be left under [Unreleased]
#   .\scripts\make-release.ps1 -Trial           the same file from work in progress, named "-trial", for measure-baseline.ps1 -Zip
#   .\scripts\make-release.ps1 -Check <zip>     only looks into a zip, either of the two
#   .\scripts\make-release.ps1 -SelfTest        spoils a zip in every way that the check has to notice
#
# Beside it lies for-Thunderstore-only.zip: the same build as a package for mod managers (thunderstore\), which .github\workflows\thunderstore.yml
# uploads if it is attached to the release. It names the repository on GitHub: the one of "origin", or -Repository https://github.com/<owner>/<name>.
#
# Exit code: 0 good, 1 something is wrong. The last lines name the files and their SHA-256.
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [switch]$Trial,
    [string]$Check = "",
    [switch]$SelfTest,
    [string]$Repository = "",   # the page on GitHub that the package for mod managers links; default: origin
    [string]$Out = ""      # folder for the zip; default autotest-runs\release, which git ignores
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Project = Join-Path $RepoRoot "WolMultiplayer"

function Write-Step($msg) { Write-Host "[release] $msg" }

# --- The version ------------------------------------------------------------

function Get-VersionInProject { return ([xml](Get-Content -LiteralPath "$Project\WolMultiplayer.csproj" -Raw)).SelectSingleNode("/Project/PropertyGroup/Version").InnerText.Trim() }

# What keeps this text of the three files from being a release of one version. $trial: work in progress may stand under [Unreleased].
function Get-VersionFaults([string]$version, [string]$plugin, [string[]]$changelog, [bool]$trial) {
    if ($version -notmatch '^\d+\.\d+\.\d+$') { "the project's version is '$version', not X.Y.Z" }
    $inCode = $(if ($plugin -match 'const string Version = "([^"]*)"') { $Matches[1] } else { "none" })
    if ($inCode -cne $version) { "the project says $version, Plugin.cs $inCode" }
    if ($trial) { return }
    $lines = @{}; $section = ""; $first = ""
    foreach ($line in $changelog) {
        if ($line -match '^## \[([^\]]+)\]') {
            $section = $Matches[1]; $lines[$section] = 0
            if (-not $first -and $section -ne "Unreleased") { $first = $section }
        }
        elseif ($section -and $line.Trim()) { $lines[$section]++ }
    }
    if (-not $lines[$version]) { "CHANGELOG.md has no entry for $version" }
    elseif ($first -ne $version) { "the newest entry of CHANGELOG.md is $first, not $version" }
    if ($lines["Unreleased"]) { "$($lines["Unreleased"]) lines of CHANGELOG.md still stand under [Unreleased]" }
}

# --- What is in the zip -------------------------------------------------------

# Name in the zip -> file here. The mod itself comes from the build.
function Get-Contents([string]$dll) {
    $list = [ordered]@{ "WolMultiplayer.dll" = $dll }
    foreach ($name in "LiteNetLib.dll", "System.Runtime.Serialization.dll") { $list[$name] = "$Project\lib\$name" }
    foreach ($picture in @(Get-ChildItem -LiteralPath "$Project\Assets\WolHud" -Filter "wifi_*.png" -File | Sort-Object Name)) { $list["WolHud/$($picture.Name)"] = $picture.FullName }
    # Both licences ask that their text goes along with every copy.
    # In plugins/ lie the files of other mods too: one named only LICENSE would take the place of theirs, or theirs of it.
    $list["WolMultiplayer-LICENSE.txt"] = "$RepoRoot\LICENSE"
    $list["WolMultiplayer-THIRD-PARTY-NOTICES.md"] = "$RepoRoot\THIRD-PARTY-NOTICES.md"
    return $list
}

# Not Compress-Archive: that of PowerShell 5.1 writes backslashes, which macOS and Linux take for a part of the name.
function New-Zip([string]$path, $contents) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    $zip = [System.IO.Compression.ZipFile]::Open($path, 'Create')
    try { foreach ($name in $contents.Keys) { [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $contents[$name], $name) } }
    finally { $zip.Dispose() }
}

function Read-Entry($entry) {
    $from = $entry.Open(); $to = New-Object System.IO.MemoryStream
    try { $from.CopyTo($to); return , $to.ToArray() } finally { $from.Dispose(); $to.Dispose() }
}

# The first folder of a computer that these bytes name, in either way of writing text, or "".
function Get-FolderNamed([byte[]]$bytes) {
    foreach ($text in [System.Text.Encoding]::GetEncoding(28591).GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)) {
        if ($text -match '[A-Za-z]:\\[\w .-]+\\[\w .\\-]+|/(home|Users)/[\w.-]+/[\w ./-]+') { return $Matches[0] }
    }
    return ""
}

# What is wrong with the mod's own DLL. BepInEx brings the reader along.
function Get-DllFaults([byte[]]$bytes, [string]$version) {
    $folder = Get-FolderNamed $bytes
    if ($folder) { "WolMultiplayer.dll names a folder of the computer that built it: $folder" }
    if (-not ("Mono.Cecil.ModuleDefinition" -as [type])) {
        [void][System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path (Get-GameDir) "BepInEx\core\Mono.Cecil.dll")))
    }
    $stream = New-Object System.IO.MemoryStream(, $bytes)
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($stream)
    try {
        $types = @($module.GetTypes())
        $tests = @($types | Where-Object { $_.FullName -match '^WolMultiplayer\.AutoTest\b' })
        if ($tests.Count -gt 0) { "WolMultiplayer.dll is a test build: it has $($tests[0].FullName) and $($tests.Count - 1) more" }
        $plugin = @($types | Where-Object { $_.FullName -eq "WolMultiplayer.Plugin" })
        if ($plugin.Count -eq 0) { "WolMultiplayer.dll is not the mod"; return }
        $plugins = @($types | ForEach-Object { $type = $_; $type.CustomAttributes | Where-Object { $_.AttributeType.Name -eq "BepInPlugin" } | ForEach-Object { $type.Name } })
        if ($plugins.Count -ne 1) { "WolMultiplayer.dll has $($plugins.Count) plugins, not one: $($plugins -join ', ')" }
        $said = [string]@($plugin[0].CustomAttributes | Where-Object { $_.AttributeType.Name -eq "BepInPlugin" })[0].ConstructorArguments[2].Value
        if ($version -and $said -cne $version) { "WolMultiplayer.dll says it is $said, not $version" }
        # Thunderstore's rule (WolMultiplayer.csproj)
        $about = @($module.Assembly.CustomAttributes | Where-Object { $_.AttributeType.Name -eq "AssemblyMetadataAttribute" } | ForEach-Object { "$($_.ConstructorArguments[0].Value)=$($_.ConstructorArguments[1].Value)" })
        if (-not ($about -like "AI_Assisted_Creation=*generative AI*") -or -not ($about -like "AI_Model_Vendor=*Claude Code*")) { "WolMultiplayer.dll does not say that it was made with AI" }
        $assembly = $module.Assembly.Name.Version.ToString(3)
        if ($assembly -ne $said) { "WolMultiplayer.dll is $assembly to Windows and $said to BepInEx" }
    }
    finally { $module.Dispose(); $stream.Dispose() }
}

# --- The package for mod managers ------------------------------------------------

$PackageName = "for-Thunderstore-only.zip"   # says to whoever looks at the release that it is not theirs. thunderstore.py asks for this name
$PackageTexts = "manifest.json", "README.md"
$MadeWithAi = "texts were written with Claude Code"   # thunderstore.py asks for the same words

function Get-Repository([string]$given) {
    if (-not $given) { $given = [string]@(& git -C $RepoRoot remote get-url origin 2>$null)[0] }
    $given = $given.Trim() -replace '(\.git)?/?$', ''
    if ($given -notmatch '^https://github\.com/[\w.-]+/[\w.-]+$') { return "" }
    return $given
}

# Name in the package -> file here. Managers put what lies in plugins/ into a folder of its own below BepInEx\plugins, with its folders; all other folders they empty into one.
# $texts: folder with the texts filled in, or "" if they are not here.
function Get-PackageContents([string]$dll, [string]$texts) {
    $list = [ordered]@{}
    foreach ($name in $PackageTexts) { $list[$name] = $(if ($texts) { "$texts\$name" } else { "" }) }
    $list["icon.png"] = "$RepoRoot\thunderstore\icon.png"
    $files = Get-Contents $dll
    foreach ($name in $files.Keys) { $list["plugins/$name"] = $files[$name] }
    return $list
}

function Write-PackageTexts([string]$to, [string]$version, [string]$repository) {
    New-Item -ItemType Directory -Force -Path $to | Out-Null
    foreach ($name in $PackageTexts) {
        $text = [System.IO.File]::ReadAllText("$RepoRoot\thunderstore\$name")
        if (-not (Test-Path -LiteralPath "$RepoRoot\docs\CHANGES-SINCE-1.1.0.md")) { $text = $text.Replace("docs/CHANGES-SINCE-1.1.0.md", "CHANGELOG.md") }
        $text = $text.Replace("<VERSION>", $version).Replace("<REPOSITORY>", $repository)
        [System.IO.File]::WriteAllText("$to\$name", $text, (New-Object System.Text.UTF8Encoding $false))   # the shop takes no BOM
    }
}

# The links of a text into this repository at the tag of a version that lead to no file here.
function Get-DeadLinks([string]$text) {
    foreach ($link in [regex]::Matches($text, '\]\(https://github\.com/[\w.-]+/[\w.-]+/blob/v[^/)]+/([^)#]+)')) {
        $file = $link.Groups[1].Value
        if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot $file) -PathType Leaf)) { "it links $file, which this version does not have" }
    }
}

# What is wrong with the three files that are only in the package. $version "": any.
function Get-PackageTextFaults([string]$name, [byte[]]$bytes, [string]$version) {
    if ($name -eq "icon.png") {
        $size = $(if ($bytes.Length -ge 24 -and [BitConverter]::ToString($bytes, 0, 8) -eq "89-50-4E-47-0D-0A-1A-0A") { (16..23 | ForEach-Object { $bytes[$_] }) -join ',' } else { "" })
        if ($size -ne "0,0,1,0,0,0,1,0") { "icon.png is no PNG of 256x256" }
        return
    }
    $text = [System.Text.Encoding]::UTF8.GetString($bytes)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB) { "$name begins with a BOM" }
    if ($text -cmatch '<[A-Z]+>') { "$name has a place that was not filled in: $($Matches[0])" }
    if ($name -eq "README.md") {
        if (-not $text.Contains($MadeWithAi)) { "README.md does not say that the mod was made with AI, as Thunderstore asks: '$MadeWithAi'" }
        foreach ($link in [regex]::Matches($text, '\]\(([^)]*)\)')) { if (-not $link.Groups[1].Value.StartsWith("https://")) { "README.md has a link that is dead in the shop: $($link.Groups[1].Value)" } }
        return
    }
    try { $manifest = $text | ConvertFrom-Json } catch { "manifest.json cannot be read"; return }
    if ($manifest.name -cne "Online_Multiplayer") { "manifest.json has the name '$($manifest.name)': that would be a new package" }
    if ($manifest.version_number -notmatch '^\d+\.\d+\.\d+$' -or ($version -and $manifest.version_number -cne $version)) { "manifest.json says it is '$($manifest.version_number)', not '$version'" }
    if (-not (Get-Repository "$($manifest.website_url) ")) { "manifest.json links no repository: '$($manifest.website_url)'" }
    if (-not $manifest.description -or $manifest.description.Length -gt 250) { "the description must have 1 to 250 characters" }
    if (@($manifest.dependencies).Count -ne 1 -or $manifest.dependencies[0] -cnotmatch '^Modding_Council-BepInExPack_of_Legend-\d+\.\d+\.\d+$') { "the package must depend on BepInExPack_of_Legend and nothing else" }
}

# The version that a package says it has.
function Get-VersionOfPackage([string]$path) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($path)
    try {
        $entry = $zip.GetEntry("manifest.json")
        if (-not $entry) { return "" }
        try { return [string]([System.Text.Encoding]::UTF8.GetString((Read-Entry $entry)) | ConvertFrom-Json).version_number } catch { return "" }
    }
    finally { $zip.Dispose() }
}

# Everything that is wrong with a zip. $dll: the build that it was made from, or "" if that is not here any more.
# $package: it is the one for mod managers; $texts as for Get-PackageContents.
function Get-ZipFaults([string]$path, [string]$version, [string]$dll, [switch]$package, [string]$texts = "") {
    $wanted = $(if ($package) { Get-PackageContents $dll $texts } else { Get-Contents $dll })
    if ($wanted.Count -lt $(if ($package) { 11 } else { 8 })) { "there are only $($wanted.Count) files to put in: a picture is missing in Assets\WolHud" }
    $zip = [System.IO.Compression.ZipFile]::OpenRead($path)
    try {
        $names = @($zip.Entries | ForEach-Object { $_.FullName })
        foreach ($name in $names) {
            if ($name.Contains("\")) { "$name is written with a backslash" }
            elseif (@($wanted.Keys) -cnotcontains $name) { "$name does not belong in it" }
        }
        if (@($names | Sort-Object -Unique).Count -ne $names.Count) { "a name is in it twice" }
        foreach ($name in $wanted.Keys) {
            $entry = @($zip.Entries | Where-Object { $_.FullName -ceq $name })
            if ($entry.Count -eq 0) { "$name is missing"; continue }
            $bytes = Read-Entry $entry[0]
            if ($wanted[$name] -and [Convert]::ToBase64String($bytes) -cne [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($wanted[$name]))) { "$name is not the file of this source" }
            # The game's Mono only loads these.
            if ($name -like "*.dll" -and -not [System.Text.Encoding]::ASCII.GetString($bytes).Contains("v2.0.50727")) { "$name is not built for .NET 3.5" }
            if ((Split-Path -Leaf $name) -eq "WolMultiplayer.dll") { Get-DllFaults $bytes $version }
            if ($package -and -not $name.Contains("/")) {
                Get-PackageTextFaults $name $bytes $version
                if ($texts -and $name -eq "README.md") { Get-DeadLinks ([System.Text.Encoding]::UTF8.GetString($bytes)) }
            }
        }
    }
    finally { $zip.Dispose() }
}

function Get-VersionOfName([string]$path) { if ((Split-Path -Leaf $path) -match '^WolMultiplayer-v(\d+\.\d+\.\d+)(-trial)?\.zip$') { return $Matches[1] }; return "" }

# --- Build --------------------------------------------------------------------

# PathMap: without it the DLL names the folder that it was built in, and with it often the name of whoever built it.
function Invoke-Build([string]$configuration, [string]$to) {
    $output = @(& dotnet build "$Project\WolMultiplayer.csproj" -c $configuration -p:DeployOnBuild=false "-p:PathMap=$RepoRoot=/src" --no-incremental -o $to --nologo)
    if ($LASTEXITCODE -ne 0) { $output | Select-Object -Last 15 | Write-Host; throw "The $configuration build failed." }
    $warnings = @($output | Where-Object { $_ -match '\bwarning [A-Z]+\d+' } | Sort-Object -Unique)
    if ($warnings.Count -gt 0) { $warnings | Write-Host; throw "The $configuration build has $($warnings.Count) warnings." }
    return Join-Path $to "WolMultiplayer.dll"
}

# --- Self-test ----------------------------------------------------------------

function Invoke-SelfTest([string]$dir) {
    $script:bad = 0
    function Test-That([string]$name, [string]$expected, $faults) {
        $text = @($faults) -join '; '
        $ok = $(if ($expected) { $text -like $expected } else { $text -eq "" })
        if (-not $ok) { $script:bad++ }
        Write-Host ("{0}{1}: {2}" -f $(if ($ok) { "ok  " } else { "BAD " }), $name, $text)
    }
    $code = 'const string Version = "1.2.0";'
    $log = "# Changelog", "", "## [Unreleased]", "", "## [1.2.0] - 2027-01-01", "- a", "", "## [1.1.0] - 2026-10-11", "- b"
    Test-That "a release" "" (Get-VersionFaults "1.2.0" $code $log $false)
    Test-That "Plugin.cs was forgotten" "the project says 1.3.0, Plugin.cs 1.2.0" (Get-VersionFaults "1.3.0" $code ($log -replace '1\.2\.0', '1.3.0') $false)
    Test-That "no entry" "CHANGELOG.md has no entry for 1.2.0" (Get-VersionFaults "1.2.0" $code ($log -replace '1\.2\.0', '1.1.9') $false)
    Test-That "an empty entry" "CHANGELOG.md has no entry for 1.2.0" (Get-VersionFaults "1.2.0" $code ($log -ne "- a") $false)
    Test-That "the version was not raised" "the newest entry*1.2.0, not 1.1.0" (Get-VersionFaults "1.1.0" ($code -replace '1\.2', '1.1') $log $false)
    Test-That "something is unreleased" "1 lines of CHANGELOG.md still stand under*" (Get-VersionFaults "1.2.0" $code ($log -replace '## \[Unreleased\]', "## [Unreleased]`n- c" -split "`n") $false)
    Test-That "that may be so in a trial" "" (Get-VersionFaults "1.2.0" $code ($log -replace '## \[Unreleased\]', "## [Unreleased]`n- c" -split "`n") $true)

    $version = Get-VersionInProject
    $release = Invoke-Build "Release" "$dir\release"
    $debug = Invoke-Build "Debug" "$dir\debug"
    $zip = "$dir\a.zip"
    $good = Get-Contents $release
    New-Zip $zip $good
    Test-That "a good zip" "" (Get-ZipFaults $zip $version $release)
    Test-That "one of long ago" "" (Get-ZipFaults $zip $version "")
    Test-That "another version" "*not 9.9.9" (Get-ZipFaults $zip "9.9.9" $release)
    foreach ($encoding in [System.Text.Encoding]::ASCII, [System.Text.Encoding]::Unicode) {
        Test-That "a folder of this computer" "C:\Users\*" (Get-FolderNamed ([byte[]](7, 0, 9) + $encoding.GetBytes('C:\Users\Somebody\WoL\obj\a.pdb')))
    }

    New-Zip $zip (Get-Contents $debug)
    Test-That "a test build" "*is a test build*" (Get-ZipFaults $zip $version $debug)
    Test-That "not what was built" "*WolMultiplayer.dll is not the file of this source*" (Get-ZipFaults $zip $version $release)

    foreach ($name in @($good.Keys)) {
        $less = Get-Contents $release; $less.Remove($name)
        New-Zip $zip $less
        Test-That "without $name" "$name is missing" (Get-ZipFaults $zip $version $release)
    }
    $more = Get-Contents $release; $more["WolMultiplayer.pdb"] = "$PSScriptRoot\make-release.ps1"
    New-Zip $zip $more
    Test-That "with a file too many" "WolMultiplayer.pdb does not belong in it" (Get-ZipFaults $zip $version $release)

    $back = [ordered]@{}; foreach ($name in $good.Keys) { $back[$name.Replace("/", "\")] = $good[$name] }
    New-Zip $zip $back
    Test-That "with backslashes" "WolHud\wifi_*is written with a backslash*" (Get-ZipFaults $zip $version $release)
    $deep = [ordered]@{}; foreach ($name in $good.Keys) { $deep["WolMultiplayer/$name"] = $good[$name] }
    New-Zip $zip $deep
    Test-That "in a folder of its own" "*does not belong in it*" (Get-ZipFaults $zip $version $release)

    # The package for mod managers
    Write-PackageTexts "$dir\texts" $version "https://github.com/somebody/some-mod"
    $good = Get-PackageContents $release "$dir\texts"
    New-Zip $zip $good
    Test-That "a good package" "" (Get-ZipFaults $zip $version $release -package "$dir\texts")
    Test-That "one of long ago" "" (Get-ZipFaults $zip $version "" -package)
    Test-That "its version" "" $(if ((Get-VersionOfPackage $zip) -ne $version) { "the version is not found" })
    Test-That "a package is no zip for players" "*manifest.json does not belong in it*" (Get-ZipFaults $zip $version $release)
    Test-That "a package of another version" "*manifest.json says it is*not '9.9.9'*" (Get-ZipFaults $zip "9.9.9" $release -package "$dir\texts")
    foreach ($name in @($good.Keys)) {
        $less = Get-PackageContents $release "$dir\texts"; $less.Remove($name)
        New-Zip $zip $less
        Test-That "a package without $name" "$name is missing" (Get-ZipFaults $zip $version $release -package "$dir\texts")
    }
    New-Zip $zip (Get-PackageContents $debug "$dir\texts")
    Test-That "a package of a test build" "*is a test build*" (Get-ZipFaults $zip $version $debug -package "$dir\texts")
    New-Zip $zip (Get-Contents $release)
    Test-That "the zip for players is no package" "*manifest.json is missing*" (Get-ZipFaults $zip $version $release -package "$dir\texts")
    $json = [System.IO.File]::ReadAllText("$dir\texts\manifest.json"); $page = [System.IO.File]::ReadAllText("$dir\texts\README.md")
    foreach ($spoiled in @(
            @("manifest.json", $json.Replace("Online_Multiplayer", "Online-Multiplayer"), "*a new package"), @("manifest.json", $json.Replace('"description": "', '"description": "' + ("x" * 250)), "*1 to 250 characters"),
            @("manifest.json", $json.Replace("BepInExPack_of_Legend", "Other"), "*must depend on*"), @("manifest.json", $json.Replace("https://github.com/somebody/some-mod", "<REPOSITORY>"), "*not filled in*links no repository*"),
            @("manifest.json", "{", "manifest.json cannot be read"), @("README.md", "$page [x](docs/INSTALL.md)", "*dead in the shop: docs/INSTALL.md"), @("README.md", "$page <VERSION>", "*not filled in: <VERSION>"), @("README.md", $page.Replace("Claude Code", "care"), "*does not say that the mod was made with AI*"))) {
        Test-That "$($spoiled[0]): $($spoiled[2])" $spoiled[2] (Get-PackageTextFaults $spoiled[0] ([System.Text.Encoding]::UTF8.GetBytes($spoiled[1])) $version)
    }
    Test-That "a link into this version" "" (Get-DeadLinks "[a](https://github.com/a/b/blob/v1.2.0/README.md#how-to-play) [b](https://github.com/a/b/releases/tag/v1.2.0)")
    Test-That "a link to a file that is not there" "it links docs/GONE.md,*" (Get-DeadLinks "[a](https://github.com/a/b/blob/v1.2.0/docs/GONE.md)")
    Test-That "a BOM" "README.md begins with a BOM*" (Get-PackageTextFaults "README.md" ([byte[]](0xEF, 0xBB, 0xBF, 65)) $version)
    Test-That "no picture" "icon.png is no PNG of 256x256" (Get-PackageTextFaults "icon.png" ([byte[]](1..30)) $version)
    Test-That "a repository" "" $(if ((Get-Repository "https://github.com/a/b.git") -cne "https://github.com/a/b" -or (Get-Repository "C:/x")) { "is not read" })
    Write-Host ("SELF-TEST: " + $(if ($script:bad -eq 0) { "PASS" } else { "FAIL ($($script:bad) wrong)" }))
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) "wol-release-$PID"
$faults = @(); $files = @()
try {
    if ($SelfTest) { Invoke-SelfTest $work; exit $(if ($script:bad -eq 0) { 0 } else { 1 }) }
    if ($Check) {
        $file = (Resolve-Path -LiteralPath $Check).ProviderPath
        $files = @($file)
        $faults = @($(if ((Split-Path -Leaf $file) -eq $PackageName) { Get-ZipFaults $file (Get-VersionOfPackage $file) "" -package } else { Get-ZipFaults $file (Get-VersionOfName $file) "" }))
    }
    else {
        $version = Get-VersionInProject
        $faults = @(Get-VersionFaults $version (Get-Content -LiteralPath "$Project\Plugin.cs" -Raw) @(Get-Content -LiteralPath "$RepoRoot\CHANGELOG.md") ([bool]$Trial))
        if ($faults.Count -eq 0) {
            if (-not $Out) { $Out = Join-Path $RunsRoot "release" }
            New-Item -ItemType Directory -Force -Path $Out | Out-Null
            $file = Join-Path (Resolve-Path -LiteralPath $Out).ProviderPath "WolMultiplayer-v$version$(if ($Trial) { '-trial' }).zip"
            Write-Step "Building Release $version"
            $dll = Invoke-Build "Release" $work
            New-Zip $file (Get-Contents $dll)
            $faults = @(Get-ZipFaults $file $version $dll)
            $files = @($file)
            $packed = Join-Path (Split-Path -Parent $file) $PackageName
            if (Test-Path -LiteralPath $packed) { Remove-Item -LiteralPath $packed -Force }   # never one of an older build
            $page = Get-Repository $Repository
            if ($Repository -and -not $page) { $faults += "-Repository is no page of GitHub: $Repository" }
            if ($page) {
                Write-PackageTexts "$work\texts" $version $page
                New-Zip $packed (Get-PackageContents $dll "$work\texts")
                $files += $packed
                $faults += @(Get-ZipFaults $packed $version $dll -package "$work\texts" | ForEach-Object { "${PackageName}: $_" })
            }
            else { Write-Step "No package for mod managers: this folder has no origin on GitHub. Name it with -Repository https://github.com/<owner>/<name>" }
            if ($faults.Count -gt 0) { foreach ($bad in $files) { Remove-Item -LiteralPath $bad -Force } }   # nobody can take a bad one by mistake
        }
    }
}
finally { Remove-TreeSafe $work }

if ($faults.Count -gt 0) {
    foreach ($fault in $faults) { Write-Step "WRONG: $fault" }
    exit 1
}
foreach ($file in $files) {
    Write-Step "File:    $file"
    Write-Step "SHA-256: $((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant())"
}
exit 0
