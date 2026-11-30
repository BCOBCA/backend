# Complete orders on verified delivery

## Accepted behavior
GHN verified delivery completes the order immediately. Buyer flow has four stages: pending confirmation, ready, shipping, completed. Completed orders remain eligible for returns for exactly 168 hours from the verified delivery time. Completion does not imply COD remittance, settlement or withdrawal. Keep protection, receipts, disputes and finance-review settlement gates unchanged.

## Implementation plan
1. Regression tests: immediate completion with/without COD collection; last verified shipment controls delivery/return deadline; repeated callbacks preserve timestamps; completed paid order can request return within window and cannot settle early.
2. Backend: direct SHIPPING → COMPLETED, retain legacy DELIVERED input compatibility and normalize old delivered orders without waiting for protection. Use delivery timestamp for CompletedAt. Preserve stock consumption, notifications and reward idempotency. No shared database writes or schema migration.
3. Buyer: merge delivered/completed step and timestamps; retain return action/deadline after completion. Seller/admin: one completion label/filter, compatibility with old delivered records.
4. Run focused .NET/PostgreSQL scratch tests, client tests/typechecks/lint and isolated browser verification; update handoff. No application migration/deployment without separate authorization.
