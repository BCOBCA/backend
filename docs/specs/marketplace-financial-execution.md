# Marketplace financial execution contract

Implementation slice of the finance audit. No bank calls, actual online activation, shared migration or historical data rewrite is included. Affiliate workflows are deferred by the user.

## Existing boundaries

- Merchant withdrawal: encrypted beneficiary snapshot, PENDING reserves funds, APPROVED authorises processing, PAID records actual cash. Existing FAILED from APPROVED releases the reservation without bank proof; this needs correction.
- Refund: APPROVED is a payable obligation. COMPLETED posts actual cash/reversals. A reference alone currently suffices in the manual API; this needs correction. Trusted gateway execution is separate and remains disabled for production PayOS/MoMo adapters.
- All current holds query withdrawal PENDING/APPROVED and refund PENDING/APPROVED. Preserve these economic states while a bank transfer is processing or unknown; do not weaken those queries by adding a new unrecognised hold status.
- Existing bank encryption and validated private carrier images should be reused. Do not make buyer/seller banking depend on affiliate registration.

## Proposed records and endpoints

1. Marketplace beneficiary: immutable encrypted bank details, owner account, optional store, purpose SHOP_WITHDRAWAL or CUSTOMER_REFUND, masked number, PENDING/VERIFIED/REJECTED/REVOKED verification, verifying admin/date/reason and private proof. Editing details creates a new unverified record; verification must never carry over silently. Bank information is shown only to its owner and authorised finance admins, with audited full-detail access.
2. Financial execution: subject WITHDRAWAL or REFUND, exact obligation amount, beneficiary ID and immutable encrypted bank snapshot, PROCESSING/UNKNOWN/VERIFIED_FAILED/SUCCEEDED, stable execution ID/idempotency hash, reference, actual execution date, preparing/confirming actors and private evidence. Only one PROCESSING/UNKNOWN/SUCCEEDED execution per subject. Verified failure closes an attempt; a completed execution cannot be edited or started again.
3. Private financial proof: validated image bytes, SHA256, subject/execution binding, original name/content type, uploader and creation date. Authorised download only; no public asset URL or financial data in logs. Do not overwrite/delete financial proof or repeat cash because a proof is downloaded/replaced in the UI.

Contracts should extend existing DTOs or introduce one coherent execution endpoint, not fork unrelated payout implementations. API completion routes must use the verified execution service so the old status endpoint cannot bypass the new proof checks. Domain refund reversal remains reusable by trusted gateway execution.

## State invariants

- Start requires an approved obligation and verified owner/beneficiary. For shop withdrawal, bank details must match the existing requested snapshot; financial staff cannot silently substitute a recipient. Check debt/eligibility before preparing a transfer. No actual cash entry is posted by preparation.
- UNKNOWN keeps withdrawal APPROVED/refund APPROVED, all reservations and payable obligations intact. Block another execution until a bank result is checked. Repeated clicks/restarts must return the same attempt or conflict safely.
- VERIFIED_FAILED requires a bank outcome check and evidence, not merely an error/timeout. Shop withdrawal may then move to FAILED and release its reservation once. Refund remains APPROVED/payable and can be retried through a new attempt. Failed refund never releases a dispute/return hold.
- SUCCEEDED requires exact amount, transaction reference, actual execution date and private proof, or verified original-method gateway evidence. Confirm shop cash/refund reversal once in the same transaction as execution state. Existing account revocation/new debt after preparation must not erase an already verified bank payment; preserve actual cash and flag a discrepancy if necessary.
- Approval, upload and a screenshot alone never prove actual bank credit/debit. The authorised operator must explicitly attest checking the bank result. Store actor, check time, reason and evidence.
- Already completed historical obligations remain immutable; no automatic creation of proof or verified bank ownership for legacy rows. Prepare a separate reconciliation/backfill review report.

## Required tests before adoption

- Wrong owner/admin, unverified/revoked or substituted beneficiary, malformed proof and unauthorised proof download fail closed.
- Withdrawal reserve → approve → prepare → unknown retains hold; repeat start cannot pay twice; verified failure releases once; verified success posts one cash event and uses actual execution date.
- Approved refund → unknown/failed remains payable and keeps holds; verified success completes once; retry and concurrent confirmation do not duplicate refund/reversals.
- Tampered amount/date/reference/idempotency payload, changed target, replay of evidence from another subject, stale revision and duplicate bank reference are rejected.
- New debt/beneficiary revocation after a transfer was actually executed is disclosed without hiding the actual bank transaction.
- Migration up/down and constraints run only against scratch PostgreSQL, followed by existing finance/GHN/checkout regressions and browser checks for actual owner/admin flows.

This contract is a plan, not evidence that these safeguards have been implemented. Track implementation and remaining scenarios in the audit handoff.

## Continuation: execution cash reporting period

The execution summary's Paid metric must use the actual CompletedAt instant of a PAID withdrawal or COMPLETED refund, independent of request creation. Use actual rounded cash (legacy book fallback only for existing records), the same half-open Vietnam reporting interval and store ownership filter as CASH. Completed records without a completion timestamp are excluded from verified period cash; do not infer a date or rewrite them.

Tasks, in order:
1. Reproduce old-request/current-payment and current-request/later-payment errors for both obligation types. Include both midnight boundaries, missing timestamps, actual/book variance and store filtering in scratch integration tests.
2. Separate the cash query's execution-date filter from the request-cohort query used for workflow counts; preserve the existing API contract and database schema.
3. Verify regression tests, cash-list parity and the existing finance suite with `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false`. Update the handoff with evidence and unresolved historical-balance limitations.

Receipt replay checkpoint: normalize a verified receipt's instant to UTC and PostgreSQL microsecond precision before persistence and idempotency comparisons. UTC and +07:00 representations of the same instant must replay the same immutable receipt after a fresh read. A changed amount or a different stored microsecond must still conflict. Assert one receipt, one capture and one private proof; do not rewrite old transactions.
