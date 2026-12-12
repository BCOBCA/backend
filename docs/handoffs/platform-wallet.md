# Platform wallet — 12 December 2026

## Contract and storage
- Single VND platform wallet; Admin/SuperAdmin only, including active-account validation at service layer. Frontend spec: sibling admin repository `docs/specs/platform-wallet.md`.
- Migration `20261212050341_AddPlatformWallet`: singleton bank/revision row, immutable wallet postings, manual requests, per-voucher budget rows. No starting capital is seeded.
- `PlatformWalletService` partial files: overview/holdings, manual commands, paginated ledger, voucher funding/synchronization. `PlatformWalletController` provides GET overview/transactions, PUT bank, POST requests and confirm/cancel actions.
- Mutations use serializable transactions and lock/update the singleton revision. Command UUID is request identity; replay must match kind/amount/note. Confirmation requires a unique real transfer reference. Closed/confirmed requests cannot be cancelled or confirmed inconsistently.
- `PlatformWalletEntry` is covered by the existing append-only/closed-period guard. Request receiving-bank details are frozen at creation. Expense notes identify the external expense; own receiving bank is required only for withdrawals.

## Accounting and voucher integration
- `PlatformEconomicEvents.Query` is the unchanged canonical reporting projection extracted from `AdminFinanceService.Events`. Wallet/reporting share fees, refunds/reversals, platform voucher/shipping cost and platform affiliate cost.
- Total = canonical recognized income − cost + manual cash postings. Available = total − voucher/manual holds − committed platform affiliate − uncovered platform shipping quotes. Seller/customer principal and unremitted COD are excluded.
- Shipping quote exposure deducts the portion already held by an applied funded shipping voucher, allocated across quotes, so neither full double reservation nor dropping an uncovered fee is allowed.
- `AdminCatalogService.SaveVoucherAsync` funds issuance/update inside its transaction. Finite usage count and known maximum discount are required for active platform vouchers. Estimates remain derived; budget audit data is stored separately from Voucher.
- `ReferralService.IssueOneAsync` funds each issued reward voucher within the grant transaction. Failed funding rolls back the grant/vouchers; existing worker failure/retry mechanism remains in effect. Referral test fixtures now explicitly supply capital.
- Synchronization reduces unused voucher capacity by applied uses, keeps unrecognized order exposure, and releases unused capacity at expiry/disable. Recognizing only part of an order cannot release its entire budget. Refund/cancellation events reuse the source ledger rules.
- `PlatformWalletWorker` reconciles budget holds every minute; overview/commands also reconcile transactionally. Existing unbudgeted vouchers are flagged for review, not auto-funded. Historical obligations can result in a visible deficit; no invented opening bank balance.

## Verification and rollout
- PostgreSQL isolation used localhost:55439; integration tests create and drop unique test databases through existing `SellerVerificationTests.WithDatabase`.
- Wallet tests cover confirmed/replayed topups, duplicate bank references, missing privileges, reserve/cancel/paid withdrawal, concurrent withdrawal protection, expense recognition, voucher issuance rollback, expiry/open orders/cancellation, settled fee parity with reporting, shipping voucher/quote overlap. Referral regressions verify reward issuance with funded capital.
- Final focused verification: 13 wallet tests passed; the earlier 28-test wallet/referral regression selection also passed. API Release publish and admin typecheck/lint/148 existing tests + 4 wallet tests/web export/browser checks passed. Full backend suite was not run. Workspace logs are ignored local artifacts.
- Apply migration through the normal migration service before deploying callers. No production database was accessed or migrated, and no real bank transfers were performed.
