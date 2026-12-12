# Order, delivery and bank money hardening

Approved specification: `docs/specs/order-flow-hardening.md` (12 December 2026). Implementation follows backend baseline `010c01a`.

## Money

- `OnlineBankReceipts` records each verified PayOS transfer once by provider/reference, independently of order capture. Evidence, amount, owner and bank timestamp cannot change through refresh.
- `PlatformReceipts.OnlineBankReceiptId` allocates that source across paid child payments. Cash reporting counts the bank source once, excluding its allocation rows.
- Unallocated money after expiry/abandonment, or an overpayment after full capture, creates a source-linked `UNALLOCATED_PAYMENT` refund. Pending/approved/completed refunds reserve that money against reuse. Admin approves, then credits the buyer wallet once. No inventory, payment status, order revenue or seller entitlement is created by this refund.
- Source-linked refunds are excluded from ordinary order refund caps and seller disputes. Shop cannot read their detail; bank proof is admin-only.
- Bank facts dated in a closed period are posted in the current open period; the original bank timestamp remains available. Existing legacy ONLINE cash receipts without source links stop automatic ingestion for manual reconciliation rather than counting cash twice.

## Delivery

- GHN `exception` opens a review case and allows a later verified delivery. It is no longer a final shipment result.
- Authenticated lost/damage/scrap before delivery allows an admin incident decision. Paid orders can be refunded without inventing a delivery. Held inventory is written off, never restored as saleable stock. Unpaid COD has no customer refund. The failed order uses `DELIVERY_FAILED`; carrier compensation remains a separate verified process.
- Worker polling recovers missed outbound callbacks, leases work for two minutes and backs off five minutes on provider failure. Delivered COD awaiting collection continues polling. Active shipments older than 72 hours and conflicting final results open a review case without automatic money decisions.
- `POST /api/admin/shipments/{id}/recheck` requires an active admin, queues verification without calling the carrier during the request, writes timestamped audit evidence and limits repeat requests to 30 seconds.

## Schema and rollout

Migration: `20261212095432_OrderFlowBankReceiptsAndPolling`. Adds the bank receipt table; nullable source FKs on allocations/refunds; nullable system actor on allocations; next/last status check timestamps and scheduling index. Up schedules existing active GHN tracking. No historical bank facts are fabricated. Down refuses to discard bank history or system allocation actors.

Only disposable databases on local PostgreSQL port 55439 were migrated/tested. No production database, live bank or carrier was changed. Deploy backend plus clients with the approved migration before enabling the new flows; reconcile legacy unlinked ONLINE receipts separately.

## Verification

Regression tests cover immutable transfer facts, partial/extra money, repeated and concurrent wallet completion, cancelled/late capture, free child orders, source privacy, missed/stale delivery callbacks, provider backoff and pre-delivery stock loss. Additional real HTTP tests verify authorization/rate limits; migration tests verify upgrade, reversible empty schema and rejection of history loss.

Final results: 189/189 backend regression cases; 5/5 targeted cases rerun after the audit timestamp correction (including HTTP authorization/rate limiting); 1/1 migration roundtrip/history-loss guard; 1/1 closed-period bank posting. This covers 192 distinct backend cases. Buyer 741/741, seller 337/337 and admin 148/148 tests passed. All three client typechecks, ESLint runs and web exports passed. Release backend publish passed. Synthetic browser preview checked closed partial payment, admin approval/wallet completion and GHN recheck at narrow/desktop widths, without console errors. Git whitespace checks passed in all four repositories.
