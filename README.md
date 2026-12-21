# SupplyGrid

[![CI](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml)

Inventory and order platform built with .NET, SQL Server and Azure

## Run it locally

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/).

1. First time only: copy `.env.example` to `.env` and set a password in it.
2. Start the API, the background worker and the database:

   ```powershell
   docker compose up --build
   ```

3. Open http://localhost:8080/health

## Log in locally

Most endpoints need a login token with a role: **Website** (check stock and reserve), **Staff** (also receive stock) or **Manager** (everything, including creating products). `/health` and the product list are public.

A deployed API uses Microsoft Entra ID. Locally, make a free development token instead. It uses `DEV_TOKEN_SIGNING_KEY` from `.env` (see `.env.example`):

```powershell
$token = .\tools\New-DevToken.ps1 -Role Staff
Invoke-RestMethod http://localhost:8080/warehouses/NTH/stock -Headers @{ Authorization = "Bearer $token" }
```

A request without a valid token gets 401, and a token without the right role gets 403.

## API docs

While it runs locally, open http://localhost:8080/scalar to see every endpoint and try it in the browser. To call a protected endpoint, paste a token from `tools/New-DevToken.ps1` into the page's authentication box. The OpenAPI description is at http://localhost:8080/openapi/v1.json.

## Background worker

Every order change saves an event in the same database transaction. A separate worker container turns each event into a customer notification, usually within a few seconds. See an order's messages at `GET /orders/{id}/notifications`.

If the worker stops in the middle of an event, the event is taken over 30 seconds after it was started, so it is not lost. An event that fails five times is left in the `OrderEvents` table with its last error.

## Audit log

Every change to the catalogue, the stock or an order records who made it, when, and what changed, in the same database transaction as the change. Managers can read it, newest first:

```powershell
$token = .\tools\New-DevToken.ps1 -Role Manager
Invoke-RestMethod "http://localhost:8080/audit?productCode=MUG-001" -Headers @{ Authorization = "Bearer $token" }
```

Filter with `productCode` or `orderId`. A database trigger refuses to change or delete entries.

## Run the tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Docker Desktop running. The database tests start their own SQL Server in Docker and remove it afterwards.

```powershell
dotnet test
```

To run only the quick tests that do not need Docker:

```powershell
dotnet test --filter "Category!=Database"
```
