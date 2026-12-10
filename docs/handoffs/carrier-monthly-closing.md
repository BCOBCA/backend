# GHN monthly statements — 2026-12-10

## Current behavior
- `CarrierMonthlyClosing` stores immutable month-end COD and shipping balances. Admin previews and closes the latest ended month via `carrier-monthly-closings`; expected previous month and both expected balances reject stale previews. Repeat same month safely. Current/future closing rejected. GHN closing is independent of general `ClosedFinancePeriod`.
- `carrier-monthly-position` exposes the latest snapshot, settlements after its cutoff, remaining closed debt, earlier unclosed balances/adjustments, current-month accrual, total outstanding, next closing preview/carry and latest 24 snapshots. Vietnam midnight is converted to UTC; next-month midnight is excluded from prior snapshot at PostgreSQL microsecond precision.
- Aggregate bank forms reference the latest closed month and include older carried debt. Cash must occur from next-month start, be verified, and stay within closed and total balances both at bank date and now. Bank dates remain cash flow dates. UUID/hash replay precedes latest-month validation so a receipt can be retried after another closing.
- Legacy allocated receipt/payment, reconciliation and single-charge payment writers share caps and duplicate-reference checks. Aggregate cash never assigns a shipment/shop or mutates per-shipment payment caches.
- COD projection uses GHN collection events once, supports partial amounts, and falls back to a delivered legacy shipment only when no collection ledger exists. Multiple payment attempts do not multiply legacy shipment collections. Non-GHN collections are excluded.
- Fees use immutable invoice/adjustment deltas, exclude estimates and carrier liability. Late automatic delivered/failed/returned invoices and COD increments use the open month after GHN closing. Manual GHN fee corrections cannot backdate into a closed statement. Baselines preserve legacy projection once. Paying fees creates cash outflow, not another expense.

## Example
October closes COD100,000/fees30,000. November bank receipt60,000/payment20,000 leave40,000/10,000 old debt. November accrues COD100,000/fees25,000. December closing yields prior debt140,000/35,000. December COD100,000 accrues separately, so total COD240,000. Receipt100,000 reduces closed COD to40,000; current remains100,000; total140,000.

## Rollout
Apply additive `20261210035226_AddCarrierMonthlyClosings` after existing `20261210025742_AddCarrierPeriodPayments`, then deploy backend/admin together. First close captures historical unpaid balances. Migration files and disposable local PostgreSQL only were used; the configured hosted database was not migrated. No bank operation, deployment or commit performed for this change.

## Verification
Focused monthly/invoice/COD/legacy integration tests, serializable partial-payment concurrency and migrated disposable PostgreSQL55433. Admin pure contract/persistence tests, full Node suite, TypeScript, ESLint and web export. Real browser uses `.tools/carrier-check` synthetic ledger for closing, COD/fee partial payment, proof upload and 320px layout. See local monthly logs for final counts.
