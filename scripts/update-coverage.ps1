# Rebuilds the coverage checklist, autotest-runs\coverage\checklist.md: what the game and the mod have
# (tools/Catalog), and which of it the test runs under autotest-runs have shown to work. Never starts the game.
# The catalog-dump scenario (suite sweep) must have run: without its ids, or with old ones, there is always something missing.
#   .\scripts\update-coverage.ps1 -Since 2026-12-27_10-00      the gate: only runs from then on count (names of
#       run folders; take the first run of the version). Exit code 1 and the names of what is not tested, unless
#       coverage\not-synced.tsv gives a reason for each. The same for a patch of the mod that never did anything
#       (coverage\never-did.tsv).
#   .\scripts\update-coverage.ps1 -Look [-Since ...]           a look in between: prints the same, exit code 0
# Results of runs that were read before are kept in autotest-runs\coverage\runs-cache.tsv.
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param([string]$Since = "", [switch]$Look)

$ErrorActionPreference = "Stop"
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)

dotnet run --project tools/Catalog
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$options = @()
if ($Since -ne "") { $options += "--since", $Since }
if ($Look) { $options += "--look" }
dotnet run --project tools/Catalog --no-build -- coverage @options
$code = $LASTEXITCODE
# What a step of a test lets differ by name, and no run ever needed (tools/SyncCompare/SaidByTheStep.cs). Told only.
if (Test-Path autotest-runs) { dotnet run --project tools/SyncCompare -- never-needed autotest-runs $Since }
# Patches that never did anything in these runs and have no reason in coverage\never-did.tsv (tools/PatchMarks): a repair whose condition is never true fails no test.
if (Test-Path autotest-runs) {
    dotnet run --project tools/PatchMarks -- list autotest-runs $Since
    if ($LASTEXITCODE -ne 0 -and -not $Look -and $code -eq 0) { $code = $LASTEXITCODE }
}
exit $code
