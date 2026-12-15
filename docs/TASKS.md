# SupplyGrid: Task List

Work through the tasks in order, as many per day as time allows. Each task is one GitHub issue, one branch and one pull request. Task numbers match issue numbers.

**Start:** 11 December 2026
**Latest finish:** 10 January 2027
**Total:** about 22 hours of JK's time

## v0.1.0: Foundations (5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 1 | Project setup | 1 | Change the health check message | One command starts the app and the database |
| 2 | Automated checks | 1 | Break a test, see the build fail, fix it | Every pull request is built and tested |
| 3 | Products | 1 | Write the unique product code rule | Invalid products are rejected clearly |
| 4 | Warehouses and stock | 1 | Write the "never below zero" database rule | Stock can be received and viewed by warehouse |
| 5 | Database tests and API docs | 1 | Write one stock test | Tests run against a real SQL Server |

## v0.2.0: Safe reservations (5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 6 | Stock reservations | 1.5 | Write the "not enough stock" rule | Stock can be reserved and released |
| 7 | Overselling test | 1 | Remove the protection, see the test fail, restore it | 500 requests for 100 units reserve exactly 100 |
| 8 | Reservation expiry | 1 | Choose the time limit and test it | Unconfirmed stock is released automatically |
| 9 | Login and roles | 1.5 | Write one permission rule | Staff and managers have different access |

## v0.3.0: Orders and messaging (5.5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 10 | Orders | 1.5 | Write the cancellation rule | Orders go from placed to dispatched |
| 11 | Safe retries | 1 | Send the same request twice and test the result | Duplicate requests create one order |
| 12 | Background worker | 2 | Stop the worker mid-job and check recovery | No order event is lost |
| 13 | Audit log | 1 | Choose which actions are recorded | Every stock and order change shows who and when |

## v1.0.0: Cloud release (6.5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 14 | Monitoring | 1 | Cause an error and find it | Errors and slow requests are visible |
| 15 | Azure with Terraform | 2 | Review the cost and approve it | Azure can be created and deleted by script |
| 16 | Automatic deployment | 1.5 | Approve the first release | Merging to main updates the live app |
| 17 | Load test | 1 | Record the measured results | Results are published, good or bad |
| 18 | README and demo | 1 | Write the "Why I built it" section | A recruiter understands it in two minutes |

## Start the next task only when

- The current pull request is merged and its tests pass
- JK can answer the two interview questions

## Release review (JK writes one for each release)

- **Planned:**
- **Delivered:**
- **What changed and why:**
- **Hardest decision:**
- **What I would do differently:**
