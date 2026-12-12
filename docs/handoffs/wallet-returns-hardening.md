# Wallet / returns hardening — 2026-12-12

Approved scope: `docs/specs/wallet-returns-hardening.md` (10 reproduced findings). No new tables. New migration `20261212083255_HardenWalletReturns` adds `Refunds.StageDueAt` and `ReturnShipments.AttemptNumber`; replaces unique refund-waybill index with attempt history and one active waybill per refund.

## Behavior and contracts

- `POST /api/admin/refunds/{id}/complete-wallet` accepts `{reason}`; admin only, approved USER_WALLET refund, no open order complaint. Existing payment lock, refund caps, inventory reversal and wallet ledger run in one transaction. Retries do not credit/restock twice. General status endpoint still rejects direct COMPLETED requests.
- Buyer refund DTO now forwards `reasonCode`. Owned evidence and reason allowlist remain enforced.
- Admin approval persists `RestockReturnedItems`; it can be changed while APPROVED before a bank execution starts. Completion uses the saved decision for current return cases; LEGACY_FULL retains its historical contract. Return detail now exposes the saved flag and `shipments[]` (attempt number, carrier/code, status, failure, dates).
- Stage deadlines are separate from the original shop response deadline. Receipt starts a fresh inspection period; in-transit time has no shop-response countdown. Waiting creation/pickup can escalate for admin verification. Migration preserves reliable receipt deadlines and escalates legacy cases with unknown milestones.
- Carrier worker reloads refund state after external calls and ignores older provider versions. ESCALATED/evidence decisions are preserved. Temporary `delivery_fail` continues polling. `exception` and uncertain legacy failures require reconciliation. Replacement requires verified terminal history and renewed admin/shop confirmation; stable client reference per attempt prevents duplicate creation on network retries.
- Rejection cancels unsent work immediately. Sent/uncertain work becomes CANCEL_PENDING/CANCEL_REQUESTED; keep funds held until authoritative cancellation. A delivery or non-cancellable pickup during rejection returns the case to admin. Neither a cancellation request nor a timeout is proof of cancellation.
- Verified invoices for delivered, cancelled and failed return waybills are recorded once by physical attempt. All transport legs for that return waybill remain unassigned until the liability workflow resolves them. Fee processing no longer starves behind outbound jobs.
- Legacy voucher funding reserves remaining unused/open-order exposure, not the full already-consumed issuance budget.
- Affiliate reversals restore book budget but future commitments require actual cash backing and funded remaining reserve. Partial recovery supports only the recovered amount. Checkout coordinates on the platform wallet row and rechecks funded headroom per line; shop-funded commission is preserved when platform sponsorship cannot be granted.
- Manual expense/withdrawal reversal changes the book only. `POST /api/admin/platform-wallet/cash-receipts` additionally accepts MANUAL_RECOVERY or MANUAL_CORRECTION, with original entry GUID as sourceReference, amount, unique bankReference, evidenceReference and note. Both kinds share one cap equal to the reversed outflow. Actor/time/source/proof/reason are audited. History includes isReversed and verifiedRecovery. Existing FEE/COST_RECOVERY remain available.

## Operations

- Migration and tests use isolated PostgreSQL on port 55439 only. Production database has not been migrated.
- Before deployment, apply the reviewed migration through the normal release procedure. Legacy FAILED waybills become RECONCILE_REQUIRED; they cannot be replaced until verified. No carrier calls occur in migration.
- Downgrade refuses to discard multiple-waybill history. Restoring an approved backup is required for that rollback scenario.
- No live bank/carrier operation, push or deployment was performed. Browser verification uses local synthetic data; backend tests use real isolated PostgreSQL and fake carrier responses.

## Verification

- **121 distinct affected backend cases passed**, combining the 114-case regression run and final source-build reruns/additional cases. Baseline was 113/114: its old partial-return fixture selected restock only at completion. The fixture now saves admin approval before execution, retaining the original stock assertion; both later reruns pass. No unresolved failures remain in the affected set. The full repository backend suite was not completed.
- Final suites: 21/21 hardening/carrier cases; 4/4 cancellation, stale-provider and partial-return cases; 7/7 execution/authorization/restock guards. These overlap the 121 distinct total and must not be added again. Evidence is under workspace `.local/wallet-review/test-results/`; `verification-summary.json` orders source-build reruns after the older baseline assembly.
- HTTP/Kestrel test verifies 401/403, open-complaint 409, successful completion and idempotent repeat against real isolated PostgreSQL. Two simultaneous completions credit/restock once. Fake GHN verifies creation timeout, admin decision during external call, cancellation/delivery race, replacement, stale update and invoice idempotency.
- Migration upgrade/downgrade/legacy backfill test passed. EF reports no pending model changes. Release publish passed; all three web exports, TypeScript and lint passed. Buyer 740 tests, seller 337 tests and admin wallet 4 tests passed. Frontend Vitest used threads because the environment's default fork worker failed; direct ESLint completed successfully after Expo CLI lingered.
- Browser uses imported production components with synthetic API data: recovery payload contains amount, source, bank/proof/reason; saved restock=true reaches approval request; two waybill attempts remain visible; responsive detail has no horizontal overflow. No real bank/provider operation was exercised.
- Test sources: `MarketplaceFinanceFlowTests.HardeningFinanceApi.cs`, `.HardeningReturns.cs`, `.HardeningHttp.cs`. Existing timeout fixture advances the current stage deadline. `git diff --check` passed in all four repositories.
