<#
.SYNOPSIS
Runs the SupplyGrid load test on this computer and saves the results.

.DESCRIPTION
Starts the app with docker compose, makes development tokens, and runs loadtest/stock-checks.js
with k6 in Docker, so nothing needs installing and nothing costs money. The results are saved to
loadtest/results/summary.json, which Git ignores; docs/LOAD_TEST.md records the numbers.

.EXAMPLE
.\loadtest\run.ps1
.\loadtest\run.ps1 -StockChecksPerSecond 400 -Duration 1m
#>
param(
    [ValidateRange(1, 5000)]
    [int] $StockChecksPerSecond = 200,

    [ValidateRange(0, 1000)]
    [int] $ReservationsPerSecond = 20,

    [ValidatePattern('^\d+[sm]$')]
    [string] $Duration = '2m'
)

# Not 'Stop': Windows PowerShell treats docker's progress messages on stderr as errors. Each step checks its exit code instead.
$root = Split-Path $PSScriptRoot -Parent

docker info *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker is not running. Start Docker Desktop, wait for Engine running, then run this again.' }

Push-Location $root
try {
    Write-Host 'Starting SupplyGrid with docker compose...'
    docker compose up -d --build --wait
    if ($LASTEXITCODE -ne 0) { throw 'docker compose could not start the app.' }
    $api = docker compose ps -q api
    if (-not $api) { throw 'The api container is not running.' }
} finally { Pop-Location }

# Development tokens only work against an API running in Development, like this one.
$website = & "$root\tools\New-DevToken.ps1" -Role Website -Name 'Load test website'
$staff = & "$root\tools\New-DevToken.ps1" -Role Staff -Name 'Load test staff'
$manager = & "$root\tools\New-DevToken.ps1" -Role Manager -Name 'Load test manager'

$results = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force $results | Out-Null

Write-Host "Running: $StockChecksPerSecond stock checks and $ReservationsPerSecond reservations a second for $Duration..."
# k6 shares the api container's network, so it reaches the API directly as localhost.
docker run --rm --network "container:$api" `
    -v "${PSScriptRoot}:/scripts:ro" -v "${results}:/results" `
    -e BASE_URL=http://localhost:8080 `
    -e WEBSITE_TOKEN=$website -e STAFF_TOKEN=$staff -e MANAGER_TOKEN=$manager `
    -e STOCK_CHECKS_PER_SECOND=$StockChecksPerSecond -e RESERVATIONS_PER_SECOND=$ReservationsPerSecond -e DURATION=$Duration `
    grafana/k6:2.4.0 run --quiet /scripts/stock-checks.js
$exit = $LASTEXITCODE

Write-Host ''
switch ($exit) {
    0 { Write-Host 'Target met: 95% of stock checks finished in under 200 ms, with under 1% errors.' -ForegroundColor Green }
    99 { Write-Host 'Target missed: see the thresholds marked as failed above.' -ForegroundColor Yellow }
    default { Write-Host "k6 stopped with exit code $exit before finishing." -ForegroundColor Red }
}
Write-Host "Full results: $results\summary.json"
Write-Host 'The load test products stay in the local database. docker compose down -v removes everything.'
