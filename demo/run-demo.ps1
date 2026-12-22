<#
.SYNOPSIS
A one-minute tour of SupplyGrid on your own computer.

.DESCRIPTION
Starts the app with docker compose, then shows the main guarantees with real requests:
50 customers racing for 10 items, an order sent twice, dispatch, the background worker's
notifications, and the audit log. Nothing leaves your computer and nothing costs money.

.EXAMPLE
.\demo\run-demo.ps1
#>
param(
    [string] $BaseUrl = 'http://localhost:8080',

    # Use the app that is already running instead of starting it.
    [switch] $NoStart
)

$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.Net.Http

function Write-Step([string] $text) { Write-Host ''; Write-Host $text -ForegroundColor Cyan }
function Write-Result([string] $text) { Write-Host "  $text" }

function Invoke-Api([string] $method, [string] $path, [string] $token, $body = $null, [hashtable] $extraHeaders = @{}) {
    $request = New-Object System.Net.Http.HttpRequestMessage ([System.Net.Http.HttpMethod]::new($method)), "$BaseUrl$path"
    $request.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue 'Bearer', $token
    foreach ($name in $extraHeaders.Keys) { $request.Headers.Add($name, $extraHeaders[$name]) }
    if ($null -ne $body) {
        $request.Content = New-Object System.Net.Http.StringContent (ConvertTo-Json $body -Compress), ([Text.Encoding]::UTF8), 'application/json'
    }
    return $request
}

function Send([System.Net.Http.HttpRequestMessage] $request) {
    $response = $script:client.SendAsync($request).GetAwaiter().GetResult()
    $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    [pscustomobject]@{
        Status   = [int] $response.StatusCode
        Body     = if ($text) { $text | ConvertFrom-Json } else { $null }
        Replayed = $response.Headers.Contains('Idempotency-Replayed')
    }
}

if (-not $NoStart) {
    docker info *> $null
    if ($LASTEXITCODE -ne 0) { Write-Host 'Docker is not running. Start Docker Desktop, wait for Engine running, then run this again.'; return }
    Write-Step 'Starting SupplyGrid: API, worker, SQL Server and the monitoring dashboard...'
    Push-Location $root
    docker compose up -d --build --wait *> $null
    $started = $LASTEXITCODE
    Pop-Location
    if ($started -ne 0) { Write-Host 'docker compose could not start the app. Run docker compose up --build to see why.'; return }
}

$script:client = New-Object System.Net.Http.HttpClient
$website = & "$root\tools\New-DevToken.ps1" -Role Website -Name 'Shop website'
$staff = & "$root\tools\New-DevToken.ps1" -Role Staff -Name 'Sam Staff'
$manager = & "$root\tools\New-DevToken.ps1" -Role Manager -Name 'Mo Manager'

$code = 'DEMO-' + (Get-Random -Minimum 1000 -Maximum 9999)

Write-Step "1. A manager adds a product, and warehouse staff receive 10 into the North warehouse"
$product = Send (Invoke-Api POST '/products' $manager @{ code = $code; name = 'Demo mug'; price = 12.5 })
if ($product.Status -ne 201) { Write-Host "Could not create the product ($($product.Status)). Is the app running at $BaseUrl?"; return }
$received = Send (Invoke-Api POST '/warehouses/NTH/stock' $staff @{ productCode = $code; quantity = 10 })
Write-Result "$code created, and NTH now holds $($received.Body.quantity)."

Write-Step '2. 50 customers try to reserve one each, at the same moment'
$requests = 1..50 | ForEach-Object { Invoke-Api POST '/reservations' $website @{ warehouseCode = 'NTH'; productCode = $code; quantity = 1 } }
$tasks = [System.Threading.Tasks.Task[]] @($requests | ForEach-Object { $script:client.SendAsync($_) })
[System.Threading.Tasks.Task]::WaitAll($tasks)
$granted = @($tasks | Where-Object { [int] $_.Result.StatusCode -eq 201 })
$refused = @($tasks | Where-Object { [int] $_.Result.StatusCode -eq 409 })
$stock = Send (Invoke-Api GET "/products/$($product.Body.id)/stock" $website)
Write-Result "$($granted.Count) reserved, $($refused.Count) told there is not enough stock, $(50 - $granted.Count - $refused.Count) errors."
Write-Result "Stock: $($stock.Body.totalQuantity) on the shelf, $($stock.Body.totalReserved) reserved, $($stock.Body.totalAvailable) available. Nothing oversold."

Write-Step '3. The website places an order for two of them, and its retry sends the same request again'
$ids = @($granted | Select-Object -First 2 | ForEach-Object { ($_.Result.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json).id })
$key = [Guid]::NewGuid().ToString()
$order = @{ customerReference = 'WEB-DEMO'; reservationIds = $ids }
$first = Send (Invoke-Api POST '/orders' $website $order @{ 'Idempotency-Key' = $key })
$retry = Send (Invoke-Api POST '/orders' $website $order @{ 'Idempotency-Key' = $key })
Write-Result "First request: $($first.Status), order $($first.Body.id)."
Write-Result "Retry: $($retry.Status), order $($retry.Body.id), replayed: $($retry.Replayed). One order, not two."

Write-Step '4. Payment goes through, and staff dispatch the order'
$confirmed = Send (Invoke-Api POST "/orders/$($first.Body.id)/confirm" $website)
$dispatched = Send (Invoke-Api POST "/orders/$($first.Body.id)/dispatch" $staff)
$stock = Send (Invoke-Api GET "/products/$($product.Body.id)/stock" $website)
Write-Result "Order is $($dispatched.Body.status). The shelf now holds $($stock.Body.totalQuantity): two left the building."
$cancel = Send (Invoke-Api POST "/orders/$($first.Body.id)/cancel" $website)
Write-Result "Cancelling it now: $($cancel.Status), because a dispatched order cannot be cancelled."

Write-Step '5. The background worker tells the customer (usually within a few seconds)'
$messages = @()
foreach ($attempt in 1..20) {
    $messages = @((Send (Invoke-Api GET "/orders/$($first.Body.id)/notifications" $website)).Body)
    if ($messages.Count -ge 3) { break }
    Start-Sleep -Seconds 1
}
if ($messages.Count -eq 0) { Write-Result 'No messages yet. Is the worker container running? docker compose ps' }
$messages | ForEach-Object { Write-Result $_.message }

Write-Step '6. The manager reads the audit log: who did what, and when'
$audit = Send (Invoke-Api GET "/audit?productCode=$code&limit=50" $manager)
# Repeated actions in a row, such as the 10 reservations, are shown once with a count.
$groups = @()
foreach ($entry in @($audit.Body | Sort-Object id)) {
    if ($groups.Count -gt 0 -and $groups[-1].Action -eq $entry.action -and $groups[-1].Actor -eq $entry.actorName) { $groups[-1].Count++ }
    else { $groups += [pscustomobject]@{ Action = $entry.action; Actor = $entry.actorName; Details = $entry.details; Count = 1 } }
}
$groups | ForEach-Object {
    $what = if ($_.Count -gt 1) { "$($_.Count) times, such as: $($_.Details)" } else { $_.Details }
    Write-Result ('{0,-16} {1,-13} {2}' -f $_.Action, $_.Actor, $what)
}

Write-Host ''
Write-Host 'Look around:' -ForegroundColor Green
Write-Host '  API docs:  http://localhost:8080/scalar'
Write-Host '  Dashboard: http://localhost:18888 (traces of every request above)'
Write-Host "The other $($granted.Count - 2) reservations expire by themselves after 15 minutes. Stop everything with: docker compose down"
$script:client.Dispose()
