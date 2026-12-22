# Demo

[demo/run-demo.ps1](../demo/run-demo.ps1) shows SupplyGrid's main guarantees in about ten seconds once the app has started, with real requests against the app running on your computer. This is what it printed on 22 December 2026. The product code and order id change on every run.

```powershell
.\demo\run-demo.ps1
```

```text
Starting SupplyGrid: API, worker, SQL Server and the monitoring dashboard...

1. A manager adds a product, and warehouse staff receive 10 into the North warehouse
  DEMO-6467 created, and NTH now holds 10.

2. 50 customers try to reserve one each, at the same moment
  10 reserved, 40 told there is not enough stock, 0 errors.
  Stock: 10 on the shelf, 10 reserved, 0 available. Nothing oversold.

3. The website places an order for two of them, and its retry sends the same request again
  First request: 201, order 01a29dc9-c3f7-7b47-b336-24af21e50b22.
  Retry: 201, order 01a29dc9-c3f7-7b47-b336-24af21e50b22, replayed: True. One order, not two.

4. Payment goes through, and staff dispatch the order
  Order is Dispatched. The shelf now holds 8: two left the building.
  Cancelling it now: 409, because a dispatched order cannot be cancelled.

5. The background worker tells the customer (usually within a few seconds)
  We have received your order WEB-DEMO.
  Your order WEB-DEMO is confirmed.
  Your order WEB-DEMO has been dispatched.

6. The manager reads the audit log: who did what, and when
  ProductCreated   Mo Manager    DEMO-6467, Demo mug, price 12.50
  StockReceived    Sam Staff     10 x DEMO-6467 into NTH
  StockReserved    Shop website  10 times, such as: 1 x DEMO-6467 in NTH
  OrderPlaced      Shop website  WEB-DEMO: 1 x DEMO-6467 from NTH, 1 x DEMO-6467 from NTH
  OrderConfirmed   Shop website  WEB-DEMO: 1 x DEMO-6467 from NTH, 1 x DEMO-6467 from NTH
  OrderDispatched  Sam Staff     WEB-DEMO: 1 x DEMO-6467 from NTH, 1 x DEMO-6467 from NTH

Look around:
  API docs:  http://localhost:8080/scalar
  Dashboard: http://localhost:18888 (traces of every request above)
The other 8 reservations expire by themselves after 15 minutes. Stop everything with: docker compose down
```

## What each step proves

| Step | Guarantee |
|---|---|
| 2 | Stock is never oversold, even when many customers ask at once. The refused requests get 409, not an error |
| 3 | A retried order request returns the first order, so customers are not charged twice |
| 4 | Orders only move forward: a dispatched order cannot be cancelled |
| 5 | Each order change reaches the customer through the background worker |
| 6 | Every change records who made it. The refused cancellation is not recorded, because nothing changed |
