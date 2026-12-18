# SupplyGrid

[![CI](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml)

Inventory and order platform built with .NET, SQL Server and Azure

## Run it locally

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/).

1. First time only: copy `.env.example` to `.env` and set a password in it.
2. Start the API and the database:

   ```powershell
   docker compose up --build
   ```

3. Open http://localhost:8080/health

## API docs

While it runs locally, open http://localhost:8080/scalar to see every endpoint and try it in the browser. The OpenAPI description is at http://localhost:8080/openapi/v1.json.

## Run the tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Docker Desktop running. The database tests start their own SQL Server in Docker and remove it afterwards.

```powershell
dotnet test
```

To run only the quick tests that do not need Docker:

```powershell
dotnet test --filter "Category!=Database"
```
