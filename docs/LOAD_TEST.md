# Load test results

**Target** (from the [project brief](PROJECT_BRIEF.md)): 95% of stock checks finish in under 200 ms.

**Result:** met on a full PC up to about 1,000 stock checks a second. At the size used in Azure (0.25 vCPU), met up to about 20 a second, and overloaded at 40. The test also found that logging every SQL command was using much of the CPU, which is now fixed.

Measured on 22 December 2026 with [loadtest/run.ps1](../loadtest/run.ps1).

## How it was measured

- **Tool:** k6 2.4.0 in Docker, sharing the API container's network, so no network sits between them.
- **Load:** stock checks (`GET /products/{id}/stock`) at a fixed rate, for 50 products across 3 warehouses. At the same time, reservations are made and released at a tenth of that rate, changing the same stock rows.
- **App:** the normal `docker compose` setup: API, worker, SQL Server 2022 and the monitoring dashboard.
- **PC:** AMD Ryzen 7 5800H (8 cores, 16 threads), Docker Desktop with 7 GB of memory. k6, the API and SQL Server all share it.
- **Azure size:** the API container limited to 0.25 vCPU and 0.5 GB with `docker update`, the same as the Container App in [infra/main.tf](../infra/main.tf).

Each run lasted 45 seconds to 2 minutes. Latency is for stock checks only; errors were 0% in every run.

## Results on the full PC

| Stock checks a second | Median | 95% under | 99% under | Slowest | Target |
|---|---|---|---|---|---|
| 200 (2 minutes) | 6.1 ms | **9.2 ms** | 11.8 ms | 239 ms | Met |
| 1,000 | 5.7 ms | **13.5 ms** | 35.1 ms | 401 ms | Met |
| 2,000 | 166 ms | **360 ms** | 454 ms | 1,024 ms | Missed |

At 2,000 a second, the app completed about 1,740 requests a second and k6 had to skip the rest, so the limit on this PC is between 1,000 and 2,000 stock checks a second.

## Results at the Azure size (0.25 vCPU)

| Stock checks a second | Median | 95% under | 99% under | Slowest | Target |
|---|---|---|---|---|---|
| 5 | 9.9 ms | **197 ms** | 200 ms | 307 ms | Met, only just |
| 10 | 89 ms | **188 ms** | 194 ms | 391 ms | Met |
| 20 | 6.9 ms | **84 ms** | 131 ms | 191 ms | Met |
| 40 | 2,573 ms | **4,928 ms** | 5,659 ms | 8,232 ms | Missed: overloaded |

A quarter of a CPU completes about 40 requests a second at most. Below that, the slow requests cluster just under 100 and 200 ms: the CPU limit gives the container 25 ms of CPU in every 100 ms, so a request that needs more waits for the next period. The API used about 150 MB of its 512 MB.

## What the test found and fixed

Every SQL command was being logged at Information level: about 22,700 log lines a minute at 200 stock checks a second, each written to the console and sent to the dashboard. SQL commands are now logged only when they fail (`Microsoft.EntityFrameworkCore.Database.Command` at Warning in `appsettings.json`).

| Run | Before | After |
|---|---|---|
| Full PC, 1,000 a second, 95% under | 26.3 ms | 13.5 ms |
| Full PC, 2,000 a second, requests completed | 1,348 a second | 1,738 a second |
| 0.25 vCPU, 20 a second, 95% under | 249 ms (missed) | 84 ms (met) |

## Limits of this test

- **Not the live app:** Azure was not created, and the free allowances are better kept for real use. The 0.25 vCPU runs imitate its size, but not its network or its database.
- **The free Azure database** is serverless and pauses after 15 minutes. The first request after a pause can take about a minute while it resumes, which this test does not include.
- **One PC:** k6 competes with the API and SQL Server for the same CPU, so the full-PC numbers are a lower bound for that hardware.

## What would raise the limit

- One database query per stock check instead of three (product, stock levels, warehouses). The warehouse list rarely changes and could be cached.
- 0.5 vCPU in Azure, which would still fit the free allowance for about 100 awake hours a month instead of 200.
- More than one replica, at the cost of using the free allowance faster.

## Run it again

```powershell
.\loadtest\run.ps1
.\loadtest\run.ps1 -StockChecksPerSecond 1000 -Duration 45s
```

It starts the app with `docker compose`, runs k6 in Docker, and saves the full results to `loadtest/results/summary.json`, which Git ignores. The test products stay in the local database until `docker compose down -v`.
