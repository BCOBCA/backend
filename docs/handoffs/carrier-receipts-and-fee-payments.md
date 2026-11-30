# GHN COD receipts and separate fee payments

## Current workflow
- GHN remits COD to the bank account registered in its contract. Admin records an actual receipt (`POST /api/admin/marketplace-finance/cod-receipts`): period, exact amount, actual receipt timestamp, bank reference, shipment allocations, note and bank verification. No bank configuration, QR or incoming proof image is required.
- The direct receipt reuses CarrierCodTransfer/Line and PlatformReceipt atomically; it creates a confirmed receipt with empty bank/QR fields. Partial allocations preserve the outstanding COD. Duplicate ID/payload retries post once; changed payload, duplicate bank reference and over-allocation fail. Actual receipt time cannot precede delivery/collection.
- COD receipt lists filter on ReceivedAt; outstanding COD and fee pickers include carryover before the selected period. The two period balances remain independent, with no COD fee deduction.
- `POST /carrier-fee-payments` records a separate actual outgoing payment: period, PaidAt, exact amount, unique bank reference, selected confirmed fee allocations, reason, explicit bank verification and mandatory PNG/JPEG/WebP proof (5 MB). Unassigned/carrier-absorbed fees cannot be paid. Sorted row locks and a serializable transaction protect remaining amounts; failures roll back all allocations and cash entries.
- Fee payment history/detail and evidence are available through `GET /carrier-fee-payments/{id}` and `/evidence`. Metadata queries exclude image bytes. Actor and recording timestamp are immutable; evidence views write AuditLog. Cash ledger dates use PaidAt for period reporting, independently of document CreatedAt.
- Old no-proof `shipping-charges/{id}/payment` HTTP endpoint returns 409 directing callers to the proof workflow. Legacy QR services/records remain compatible but are no longer used by admin; outstanding legacy QR reservations can be cancelled with a reason before recording a direct receipt.

## Storage/deployment
- Migration `20261130063547_CarrierFeePaymentProofs` adds CarrierFeePayments, a unique bank reference, immutable proof bytes and allocation snapshots. No old records are deleted.
- Migration generated locally and tested only against scratch PostgreSQL on localhost:55433. Shared/application databases have not been migrated. Apply pending finance migrations and this migration as a separate deployment action before using the feature against an existing database.

## Verification
- MarketplaceFinanceFlowTests: 32 passed, including receipt/fee payment scenarios, legacy compatibility, settlement and reconciliation gates.
- Final targeted receipt/fee tests: 3 passed after adding report/date/carryover assertions; includes invalid/missing proof, unauthorised actor, partial payment, replay, overpayment, transactional rollback and concurrent fee payments.
- Admin typecheck, scoped lint, all existing Node test files passed; finance tests: 7 passed.
- Isolated Chromium checks passed: direct receipt without QR/bank setup; fee confirmation blocked until proof upload; saved proof/detail/history; actual request amounts/allocations; desktop and 390 px layout. No real bank/GHN calls or credentials used.
