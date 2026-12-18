<#
.SYNOPSIS
Makes a development login token for the SupplyGrid API running on your own computer.

.DESCRIPTION
Signs the token with DEV_TOKEN_SIGNING_KEY from the .env file, the same key docker compose gives
the API. These tokens only work while the API runs in the Development environment. A deployed API
uses Microsoft Entra ID instead.

.EXAMPLE
$token = .\tools\New-DevToken.ps1 -Role Staff
Invoke-RestMethod http://localhost:8080/warehouses/NTH/stock -Headers @{ Authorization = "Bearer $token" }
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Website', 'Staff', 'Manager')]
    [string] $Role,

    [string] $Name = 'Local user',

    [ValidateRange(1, 24)]
    [int] $Hours = 8
)

$ErrorActionPreference = 'Stop'

$envFile = Join-Path $PSScriptRoot '..\.env'
if (-not (Test-Path $envFile)) { throw 'No .env file found. Copy .env.example to .env first.' }
$line = Get-Content $envFile | Where-Object { $_ -match '^\s*DEV_TOKEN_SIGNING_KEY\s*=' } | Select-Object -First 1
if (-not $line) { throw 'DEV_TOKEN_SIGNING_KEY is missing from .env. See .env.example.' }
$key = [Convert]::FromBase64String(($line -split '=', 2)[1].Trim())

function ConvertTo-Base64Url([byte[]] $bytes) {
    [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

$now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$header = [ordered]@{ alg = 'HS256'; typ = 'JWT' }
$payload = [ordered]@{
    iss   = 'supplygrid-development'
    aud   = 'supplygrid-api'
    sub   = [Guid]::NewGuid().ToString()
    name  = $Name
    roles = @($Role)
    nbf   = $now
    iat   = $now
    exp   = $now + ($Hours * 3600)
}

$encoding = [Text.Encoding]::UTF8
$unsigned = (ConvertTo-Base64Url $encoding.GetBytes(($header | ConvertTo-Json -Compress))) + '.' +
            (ConvertTo-Base64Url $encoding.GetBytes(($payload | ConvertTo-Json -Compress)))

$hmac = New-Object System.Security.Cryptography.HMACSHA256 -ArgumentList (, $key)
try { $signature = ConvertTo-Base64Url $hmac.ComputeHash($encoding.GetBytes($unsigned)) } finally { $hmac.Dispose() }

$unsigned + '.' + $signature
