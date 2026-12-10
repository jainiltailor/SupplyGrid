# SupplyGrid: Project Brief

**Owner:** Jainil Tailor
**Dates:** 11 December 2026 to 10 January 2027 at the latest
**Status:** Approved

## Problem

A fictional homeware retailer sells through its website and shops from three warehouses. Two customers can buy the last item at the same time, and staff cannot see which warehouse has stock. The result is cancelled orders and manual corrections.

## Goal

One system that shows accurate stock, reserves it safely and tracks each order until it is dispatched.

## Users

| User | Needs to |
|---|---|
| Customer website (through the API) | Check stock and place orders |
| Warehouse staff | Receive stock and dispatch orders |
| Operations manager | See stock levels and the history of changes |

## In scope

1. Products, warehouses and stock levels
2. Stock reservations that expire if not confirmed
3. Orders: place, confirm, cancel and dispatch
4. Background processing of order events
5. Login with Microsoft Entra ID, roles and an audit log
6. Monitoring and automated deployment to Azure

## Out of scope

- Customer-facing website
- Real payments and couriers
- Kubernetes (covered in WatchTower)
- Microservices

## Success measures

| Measure | Target |
|---|---|
| Overselling | 0 oversold items with 500 simultaneous requests for 100 units |
| Duplicate orders | 0 when the same order request is sent twice |
| Speed | 95% of stock checks finish in under 200 ms in the load test |
| Setup | A new developer can run it locally with one command |
| Deployment | Merging to main deploys to Azure automatically |

These are targets. Publish only results that have been measured.

## Milestones

| Release | Latest date | Outcome |
|---|---|---|
| v0.1.0 | 20 Dec | Products, warehouses and stock working locally |
| v0.2.0 | 27 Dec | Safe reservations, and login |
| v0.3.0 | 3 Jan | Orders, background messaging and audit log |
| v1.0.0 | 10 Jan | Monitoring, Azure deployment, load test and README |

## Risks

| Risk | Likelihood | Impact | Response |
|---|---|---|---|
| Christmas or coursework takes up project time | High | High | Do extra tasks on free days; cut scope in the order below |
| The v1.0.0 release is overloaded | Medium | High | Finish earlier releases ahead of their latest dates |
| Azure costs | Medium | Medium | Small service sizes, a budget alert and a script to delete everything |
| Owner cannot explain the code | Medium | High | A task is not done until its two interview questions are answered |

**Cut scope in this order:** monitoring dashboard, reservation expiry, audit log screen. Never cut tests, the overselling guarantee or the Azure deployment.

## Definition of done

- It works locally and its tests pass
- The owner has run it and reviewed the code
- The owner has written or changed one part
- The owner can answer two interview questions about it
- It is merged through a pull request

## How it was built

Designed and reviewed by Jainil Tailor, and built with AI assistance.
