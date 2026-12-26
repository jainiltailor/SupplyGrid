# SupplyGrid

[![CI](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/jainiltailor/SupplyGrid/actions/workflows/ci.yml)
[![Deploy](https://github.com/jainiltailor/SupplyGrid/actions/workflows/deploy.yml/badge.svg?branch=main)](https://github.com/jainiltailor/SupplyGrid/actions/workflows/deploy.yml)

An inventory and order API for a retailer with three warehouses, built so that two customers can never buy the same last item.

.NET 10 · ASP.NET Core · SQL Server · Entity Framework Core · xUnit and Testcontainers · OpenTelemetry · Docker · Terraform · Azure · GitHub Actions

## In two minutes

**The problem:** a homeware retailer (fictional) sells online and in shops from three warehouses. Two customers buy the last item at the same moment, a website retry creates a second order, and staff cannot see which warehouse has stock. The result is cancelled orders and manual fixes.

**What SupplyGrid does:** shows stock in every warehouse, reserves it safely, takes each order from placed to dispatched, tells the customer at each step, and records who changed what.

**What is proved,** by tests that run on every pull request or by measurement:

| Guarantee | Result | Checked by |
|---|---|---|
| No overselling | 500 simultaneous requests for 100 units: exactly 100 reserved, 0 oversold | [OversellingTests](tests/SupplyGrid.Tests/Database/OversellingTests.cs) |
| No duplicate orders | The same order sent twice, or 20 copies at once: one order | [DuplicateOrderTests](tests/SupplyGrid.Tests/Database/DuplicateOrderTests.cs) |
| No lost messages | Worker stopped mid-job: the event is finished after a restart, and the customer is told once | [WorkerRecoveryTests](tests/SupplyGrid.Tests/Database/WorkerRecoveryTests.cs) |
| Speed | 95% of stock checks under 200 ms, up to about 1,000 a second on a laptop | [Load test results](docs/LOAD_TEST.md) |
| One-command setup | `docker compose up` starts the API, worker, database and dashboard | [compose.yaml](compose.yaml) |
| Automatic deployment | Every merge to main publishes the image, then deploys to Azure after approval | [deploy.yml](.github/workflows/deploy.yml) |

229 automated tests, most of them against a real SQL Server in Docker. The Azure setup is written and checked, but not running yet, to keep the cost at zero: see [Azure](#azure).

## How it works

```mermaid
flowchart LR
    website[Customer website] --> api
    staff[Warehouse staff] --> api
    manager[Operations manager] --> api
    subgraph app[One .NET application]
        api[API<br/>Catalogue · Inventory · Orders · Audit]
        worker[Background worker]
    end
    api --> db[(SQL Server<br/>stock, orders, events, audit log)]
    worker --> db
    api -. logs, traces, metrics .-> dash[Aspire dashboard]
    worker -.-> dash
```

- **Stock can't be oversold:** a reservation is one SQL update that only succeeds while enough stock is available, and a database rule backs it up. No locks held in application code.
- **Retries are safe:** the website sends an `Idempotency-Key` with each order. The same key returns the first order instead of creating another.
- **Messages aren't lost:** each order change saves an event in the same transaction as the order (an outbox). The worker turns events into customer notifications, and takes over an event if a worker stops mid-job.
- **Login and roles:** Microsoft Entra ID in Azure, free development tokens locally. Website, Staff and Manager roles, and an audit log that can't be edited.
- **No passwords in Azure:** the app signs in to its database with a managed identity, and GitHub deploys with OpenID Connect, so no secret is stored anywhere.

## Why I built it

I wanted a project that shows I can handle the problems real backend systems have, not just screens that save and load data. Stock looks simple until two customers buy the last item at the same moment, a retry creates a second order, or a crash loses a message. I picked those problems on purpose, wrote down measurable targets before any code, and proved each one with a test or a measurement.

I planned it like a real project: a brief, 18 tasks, a GitHub issue and pull request for each, and four releases. I designed the system, reviewed every change, and made every commit, merge and release myself. The code was written with AI assistance, and every task ended with two interview questions I had to answer, so I can explain each part. SupplyGrid is the first of six portfolio projects.

## Try it in one minute

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/).

1. First time only: copy `.env.example` to `.env`, and set the password and signing key as it explains.
2. Run the demo. It starts everything with `docker compose`, then shows 50 customers racing for 10 items, an order sent twice, dispatch, the customer's notifications and the audit log:

   ```powershell
   .\demo\run-demo.ps1
   ```

   See [what it prints](docs/DEMO.md).
3. Explore the API at http://localhost:8080/scalar, and the traces of every request at http://localhost:18888.

To start the app without the demo, run `docker compose up --build` and open http://localhost:8080/health.

## How it was built

- **Plan:** [project brief](docs/PROJECT_BRIEF.md) with goals and targets, and [18 tasks](docs/TASKS.md) across four releases, v0.1.0 to v1.0.0.
- **Process:** one GitHub issue and pull request per task. CI builds, runs every test, builds the Docker image, checks the Terraform and checks the migration SQL for risky changes with [DbPilot](https://github.com/jainiltailor/DbPilot) before anything merges.
- **Credit:** designed and reviewed by Jainil Tailor, and built with AI assistance.

## Details

### Log in locally

Most endpoints need a login token with a role: **Website** (check stock and reserve), **Staff** (also receive stock) or **Manager** (everything, including creating products). `/health` and the product list are public.

A deployed API uses Microsoft Entra ID. Locally, make a free development token instead. It uses `DEV_TOKEN_SIGNING_KEY` from `.env` (see `.env.example`):

```powershell
$token = .\tools\New-DevToken.ps1 -Role Staff
Invoke-RestMethod http://localhost:8080/warehouses/NTH/stock -Headers @{ Authorization = "Bearer $token" }
```

A request without a valid token gets 401, and a token without the right role gets 403.

### API docs

While it runs locally, open http://localhost:8080/scalar to see every endpoint and try it in the browser. To call a protected endpoint, paste a token from `tools/New-DevToken.ps1` into the page's authentication box. The OpenAPI description is at http://localhost:8080/openapi/v1.json.

### Background worker

Every order change saves an event in the same database transaction. A separate worker container turns each event into a customer notification, usually within a few seconds. See an order's messages at `GET /orders/{id}/notifications`.

If the worker stops in the middle of an event, the event is taken over 30 seconds after it was started, so it is not lost. An event that fails five times is left in the `OrderEvents` table with its last error.

### Monitoring

`docker compose up` also starts the free Aspire dashboard at http://localhost:18888. It shows the logs, traces and metrics of the API and the worker, sent in the OpenTelemetry standard, so a deployed app can send the same data to Azure later.

- **Errors:** a server error returns 500 with a `traceId`, such as `00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01`. The middle part is the trace id. Search for it under **Traces** or **Structured logs** to see the full error and every database call in that request. `docker compose logs api` shows the trace id on each line too.
- **Slow requests:** a request slower than one second is logged as a warning, such as `Slow request: GET /orders/{id:guid} took 1500 ms`, and counted in the `supplygrid.http.slow_requests` metric. Change the limit with `Monitoring:SlowRequestAfter`.
- **Worker:** each order event is its own trace, with counts of processed and failed events.

The dashboard keeps data in memory only, so it is empty again after a restart.

### Audit log

Every change to the catalogue, the stock or an order records who made it, when, and what changed, in the same database transaction as the change. Managers can read it, newest first:

```powershell
$token = .\tools\New-DevToken.ps1 -Role Manager
Invoke-RestMethod "http://localhost:8080/audit?productCode=MUG-001" -Headers @{ Authorization = "Bearer $token" }
```

Filter with `productCode` or `orderId`. A database trigger refuses to change or delete entries.

### Azure

[infra/](infra/README.md) holds Terraform that creates SupplyGrid in Azure using only free allowances, and deletes it again, with one script each. See its README for what each resource costs.

Every merge to main that passes CI publishes the image to GitHub's container registry and, after approval, deploys it to Azure and checks it is healthy. See [Deploy](infra/README.md#deploy).

### Load test

95% of stock checks finish in under 200 ms up to about 1,000 a second on a laptop, and up to about 20 a second at the 0.25 vCPU used in Azure. See [the results](docs/LOAD_TEST.md), and run it again with `.\loadtest\run.ps1`.

### Run the tests

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Docker Desktop running. The database tests start their own SQL Server in Docker and remove it afterwards.

```powershell
dotnet test
```

To run only the quick tests that do not need Docker:

```powershell
dotnet test --filter "Category!=Database"
```
