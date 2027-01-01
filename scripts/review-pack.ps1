# Puts the screenshots of a test run side by side for review: host first, then each guest,
# one labelled sheet per capture label, plus a list of what was paired. Reads saved runs only;
# starts nothing and uses no network.
#
# Usage: .\scripts\review-pack.ps1                                   (the newest suite run)
#        .\scripts\review-pack.ps1 -Path autotest-runs\suite-<time>  (a suite run or a single run)
#        .\scripts\review-pack.ps1 -Path <run1>,<run2> -OutDir <folder>
# Output: <folder>\review\ (or -OutDir): sheets\*.png, manifest.json, index.md.
# Exit code: 0 done, 1 a screenshot could not be read, 2 nothing to read.

param(
    [string[]]$Path = @(),       # run folders and/or suite folders
    [string]$OutDir = "",
    [string]$RunsRoot = "",      # default: <repo>\autotest-runs
    [int]$PanelWidth = 960       # widest a single screenshot is drawn
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$RepoRoot = Split-Path -Parent $PSScriptRoot
if (-not $RunsRoot) { $RunsRoot = Join-Path $RepoRoot "autotest-runs" }
$ConsentFile = Join-Path $RepoRoot "handoff\owner-consent-ai-review.txt"

# --- Which runs -------------------------------------------------------------

# A suite folder lists its runs in summary.json; anything else is taken as one run folder.
function Get-RunFolders([string]$folder) {
    $summary = Join-Path $folder "summary.json"
    if (-not (Test-Path -LiteralPath $summary)) { return @{ Dir = $folder; Verdict = ""; Scenario = "" } }
    foreach ($run in @((Get-Content -LiteralPath $summary -Raw -Encoding UTF8 | ConvertFrom-Json).runs)) {
        if (-not $run.runDir) {
            Write-Warning "$($run.scenario) run $($run.run) has no run folder ($($run.verdict))."
            continue
        }
        $dir = $run.runDir
        # A suite copied elsewhere: its runs sit next to it.
        if (-not (Test-Path -LiteralPath $dir)) { $dir = Join-Path (Split-Path -Parent $folder) (Split-Path -Leaf $dir) }
        if (-not (Test-Path -LiteralPath $dir)) {
            Write-Warning "Run folder is gone: $($run.runDir)"
            continue
        }
        @{ Dir = $dir; Verdict = [string]$run.verdict; Scenario = [string]$run.scenario }
    }
}

function Get-Scenario([string]$dir) {
    if ((Split-Path -Leaf $dir) -match '_L\d+_(.+?)(?:\+steps)?$') { return $Matches[1] }
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Filter "transcript_*.txt")) {
        $hit = Select-String -LiteralPath $f.FullName -Pattern '\[AUTOTEST\] scenario=(\S+)' | Select-Object -First 1
        if ($hit) { return $hit.Matches[0].Groups[1].Value }
    }
    return "unknown"
}

function Get-Verdict([string]$dir) {
    $file = Join-Path $dir "verdict.txt"
    if ((Test-Path -LiteralPath $file) -and (Get-Content -LiteralPath $file -Raw) -match 'VERDICT: (\w+)') { return $Matches[1] }
    return ""
}

# --- Pairing ----------------------------------------------------------------

# capture_<label>_<role>.png is taken when the scenario asks, window_<role>.png at the end.
# A host label "x-host" is the same moment as a guest's "x".
function Get-Shots([string]$dir) {
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Filter "*.png")) {
        if ($f.Name -match '^capture_(.+)_(host|client\d+)\.png$') { $label = $Matches[1]; $role = $Matches[2] }
        elseif ($f.Name -match '^window_(host|client\d+)\.png$') { $label = "end-of-run"; $role = $Matches[1] }
        else { continue }
        if ($role -eq "host") { $label = $label -replace '-host$', '' }
        [pscustomobject]@{ Label = $label; Role = $role; File = $f.FullName; Time = $f.LastWriteTime }
    }
}

# --- Drawing ----------------------------------------------------------------

# Read through memory so the screenshot file is not left locked.
function Read-Image([string]$file) {
    $stream = New-Object System.IO.MemoryStream(, [System.IO.File]::ReadAllBytes($file))
    return [System.Drawing.Image]::FromStream($stream)
}

# Host and one guest sit side by side; three or four games use two columns.
function Save-Sheet($shots, [string]$title, [string]$outFile) {
    $images = @()
    $bitmap = $null; $g = $null; $titleFont = $null; $font = $null
    try {
        foreach ($shot in $shots) { $images += Read-Image $shot.File }
        $widest = ($images | Measure-Object -Property Width -Maximum).Maximum
        $cellW = [int][Math]::Min($PanelWidth, $widest)
        $cellH = 0
        foreach ($img in $images) { $cellH = [Math]::Max($cellH, [int]($img.Height * [Math]::Min(1.0, $cellW / $img.Width))) }
        $columns = [Math]::Min(2, $images.Count)
        $rows = [int][Math]::Ceiling($images.Count / $columns)
        $gap = 8; $head = 36; $bar = 26
        $width = $columns * $cellW + ($columns + 1) * $gap
        $height = $head + $rows * ($bar + $cellH + $gap)

        $bitmap = New-Object System.Drawing.Bitmap($width, $height)
        $g = [System.Drawing.Graphics]::FromImage($bitmap)
        $g.Clear([System.Drawing.Color]::FromArgb(40, 40, 40))
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $titleFont = New-Object System.Drawing.Font("Segoe UI", 14, [System.Drawing.FontStyle]::Bold)
        $font = New-Object System.Drawing.Font("Segoe UI", 11)
        $g.DrawString($title, $titleFont, [System.Drawing.Brushes]::White, $gap, 5)
        for ($i = 0; $i -lt $images.Count; $i++) {
            $img = $images[$i]
            $x = $gap + ($i % $columns) * ($cellW + $gap)
            $y = $head + [int][Math]::Floor($i / $columns) * ($bar + $cellH + $gap)
            $caption = "{0}   {1:HH:mm:ss}" -f $shots[$i].Role, $shots[$i].Time
            $g.DrawString($caption, $font, [System.Drawing.Brushes]::Gold, $x, ($y + 2))
            $scale = [Math]::Min(1.0, $cellW / $img.Width)
            $g.DrawImage($img, $x, ($y + $bar), [int]($img.Width * $scale), [int]($img.Height * $scale))
        }
        $bitmap.Save($outFile, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        if ($g) { $g.Dispose() }
        if ($bitmap) { $bitmap.Dispose() }
        if ($titleFont) { $titleFont.Dispose() }
        if ($font) { $font.Dispose() }
        foreach ($img in $images) { $img.Dispose() }
    }
}

# --- Run --------------------------------------------------------------------

if ($Path.Count -eq 0) {
    $newest = Get-ChildItem -LiteralPath $RunsRoot -Directory -Filter "suite-*" -ErrorAction SilentlyContinue |
        Sort-Object Name | Select-Object -Last 1
    if (-not $newest) { Write-Host "REVIEW-PACK: no suite run in $RunsRoot."; exit 2 }
    $Path = @($newest.FullName)
}
foreach ($p in $Path) {
    if (-not (Test-Path -LiteralPath $p -PathType Container)) { Write-Host "REVIEW-PACK: folder not found: $p"; exit 2 }
}
$inputs = @($Path | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath.TrimEnd('\') })
if (-not $OutDir) { $OutDir = Join-Path $inputs[0] "review" }
$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
$sheetDir = Join-Path $OutDir "sheets"
New-Item -ItemType Directory -Path $sheetDir -Force | Out-Null
Get-ChildItem -LiteralPath $sheetDir -Filter "*__*.png" | Remove-Item -Force

$pairs = @(); $unpaired = @(); $problems = @()
$runs = @($inputs | ForEach-Object { Get-RunFolders $_ })
foreach ($run in $runs) {
    $name = Split-Path -Leaf $run.Dir
    $scenario = $run.Scenario
    if (-not $scenario) { $scenario = Get-Scenario $run.Dir }
    $verdict = $run.Verdict
    if (-not $verdict) { $verdict = Get-Verdict $run.Dir }

    $groups = @(Get-Shots $run.Dir | Group-Object Label | Sort-Object { ($_.Group | Measure-Object Time -Minimum).Minimum })
    foreach ($group in $groups) {
        # "host" sorts after "client": put it first, then the guests in order.
        $shots = @($group.Group | Sort-Object { $_.Role -ne "host" }, Role)
        $guests = @($shots | Where-Object { $_.Role -ne "host" })
        if ($guests.Count -eq $shots.Count -or $guests.Count -eq 0) {
            foreach ($s in $shots) {
                $unpaired += [pscustomobject]@{ run = $name; scenario = $scenario; label = $group.Name; role = $s.Role; file = $s.File }
            }
            continue
        }
        $times = $shots | Measure-Object Time -Minimum -Maximum
        $apart = [Math]::Round(($times.Maximum - $times.Minimum).TotalSeconds, 1)
        $sheet = "${name}__$($group.Name).png"
        $title = "$scenario  |  $($group.Name)  |  {0:yyyy-MM-dd HH:mm:ss}  |  {1}s apart" -f $times.Minimum, $apart
        if ($verdict) { $title += "  |  run $verdict" }
        try { Save-Sheet $shots $title (Join-Path $sheetDir $sheet) }
        catch {
            $problems += "$name, $($group.Name): $($_.Exception.Message)"
            continue
        }
        $pairs += [pscustomobject]@{
            sheet = "sheets/$sheet"; run = $name; scenario = $scenario; verdict = $verdict; label = $group.Name
            time = $times.Minimum.ToString("yyyy-MM-dd HH:mm:ss"); secondsApart = $apart
            shots = @($shots | ForEach-Object { [pscustomobject]@{ role = $_.Role; file = $_.File } })
        }
    }
}

$aiAllowed = Test-Path -LiteralPath $ConsentFile
ConvertTo-Json -Depth 5 -InputObject ([ordered]@{
    sources = $inputs; aiReviewAllowed = $aiAllowed
    pairs = @($pairs); unpaired = @($unpaired); problems = @($problems)
}) | Set-Content -LiteralPath (Join-Path $OutDir "manifest.json") -Encoding UTF8

$lines = @("# Screenshot review", "")
if ($aiAllowed) {
    $lines += "An AI reviewer may look at these sheets. It lists what a person should check in"
    $lines += "review-flags.md in this folder. It never changes a test verdict."
}
else {
    $lines += "For human review only: handoff/owner-consent-ai-review.txt is missing, so no AI model"
    $lines += "may look at these sheets."
}
$lines += "", "## Sheets ($($pairs.Count))", ""
foreach ($p in $pairs) {
    $lines += "- [$($p.scenario): $($p.label)]($($p.sheet)) - $($p.time), $($p.secondsApart)s apart, $($p.run) $($p.verdict)".TrimEnd()
}
if ($unpaired.Count -gt 0) {
    $lines += "", "## Screenshots with no partner ($($unpaired.Count))", ""
    foreach ($u in $unpaired) { $lines += "- $($u.run): $($u.label), $($u.role)" }
}
if ($problems.Count -gt 0) {
    $lines += "", "## Could not be read ($($problems.Count))", ""
    foreach ($problem in $problems) { $lines += "- $problem" }
}
Set-Content -LiteralPath (Join-Path $OutDir "index.md") -Value $lines -Encoding UTF8

foreach ($problem in $problems) { Write-Warning $problem }
Write-Host "REVIEW-PACK: $($pairs.Count) sheets from $($runs.Count) runs, $($unpaired.Count) screenshots with no partner."
Write-Host "  $(Join-Path $OutDir 'index.md')"
if ($problems.Count -gt 0) { exit 1 }
if ($pairs.Count -eq 0 -and $unpaired.Count -eq 0) { exit 2 }
exit 0
