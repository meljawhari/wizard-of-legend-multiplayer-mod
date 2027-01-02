# run-unit-tests.ps1 - game-free unit tests (project WolMultiplayer.Tests).
#
#   .\scripts\run-unit-tests.ps1                 run everything
#   .\scripts\run-unit-tests.ps1 TcpTransport    only tests whose Class.Method contains a given word
#
# Needs only the .NET SDK: no game, no BepInEx, no packages, no network download.
# With all tests it also checks that the patches of the mod fit the game's code (tools/PatchCheck). That reads the game folder
# named in local.props, starts no game and writes nothing there; without such a folder it is left out, with a line that says so.
# With all tests it runs those of tools/Catalog too.
# It runs the test of .github/scripts/thunderstore.py if Python is there (a stand-in for the site on this computer, no internet).
# It builds tools/BaselineProbe there too, for scripts/measure-baseline.ps1.
# Safe to run at any time; it never starts the game or deploys anything. It does open
# loopback TCP ports for the transport tests.
# Exit code: 0 all passed, 1 a test failed, none matched or a patch does not fit, other = a build failed.
# Adding tests: any static method marked [Test] under WolMultiplayer.Tests/tests is picked up.
# Adding a mod file to the tests: link it in WolMultiplayer.Tests.csproj.

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$root = Split-Path -Parent $PSScriptRoot
& dotnet run --project (Join-Path $root 'WolMultiplayer.Tests') -- @args
$result = $LASTEXITCODE
if ($args.Count -gt 0) { exit $result }
# They take files of SyncCompare's tests, and did not build for two versions without anybody noticing.
& dotnet run --project (Join-Path $root 'tools\Catalog\tests')
if ($result -eq 0) { $result = $LASTEXITCODE }

$python = @(Get-Command python, python3 -ErrorAction SilentlyContinue | Where-Object { $_.Source -notlike '*\WindowsApps\*' })[0]
if ($python) {
    & $python.Source -X utf8 (Join-Path $root '.github\scripts\thunderstore_test.py')
    if ($result -eq 0) { $result = $LASTEXITCODE }
}
else { Write-Host 'thunderstore_test skipped: there is no Python.' }

$local = Join-Path $root 'local.props'
$game = ''
if (Test-Path -LiteralPath $local) {
    $node = ([xml](Get-Content -LiteralPath $local -Raw)).SelectSingleNode('/Project/PropertyGroup/GameDir')
    if ($node) { $game = $node.InnerText.Trim() }
}
if (-not $game -or -not (Test-Path -LiteralPath (Join-Path $game 'BepInEx\core\0Harmony.dll'))) {
    Write-Host 'PatchCheck and BaselineProbe skipped: local.props names no game folder with BepInEx.'
    exit $result
}
Push-Location $root # PatchCheck reads coverage/ and the scenarios from the folder that it is started in
try { & dotnet run --project (Join-Path $root 'tools\PatchCheck') } finally { Pop-Location }
if ($result -eq 0) { $result = $LASTEXITCODE }
& dotnet run --project (Join-Path $root 'tools\PatchMarks') -- test (Join-Path $game 'BepInEx\core')
if ($result -eq 0) { $result = $LASTEXITCODE }
# Takes files of the mod's tests, and nothing else builds it before a measurement.
$output = @(& dotnet build (Join-Path $root 'tools\BaselineProbe') -c Release --nologo)
if ($LASTEXITCODE -ne 0) { $output | Select-Object -Last 12 | Write-Host; if ($result -eq 0) { $result = 1 } } else { Write-Host 'BaselineProbe builds.' }
exit $result
