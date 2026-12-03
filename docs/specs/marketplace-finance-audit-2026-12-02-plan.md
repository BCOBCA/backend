# Finance lifecycle audit — 2 December 2026

Authoritative request: [full specification](marketplace-finance-audit-2026-12-02.md). This extends the previous 37-scenario audit to all 100 numbered ON/COD/RF cases and the unnumbered settlement, shipping, withdrawal, Affiliate, concurrency and reporting requirements. Earlier Affiliate deferral no longer limits this audit.

## Boundaries

- Preserve unrelated working changes and the current overview layout.
- Automated tests use disposable local PostgreSQL databases only. No real wallet changes, refunds, carrier status changes, transfers, shared migrations, commits or deployment.
- Maintain separate delivery, collection, payment, settlement, dispute and bank-transfer states.
- Never label a case passing merely because a related test exists. Record exact executed tests and limitations. Real PayOS/MoMo adapters are currently disabled.
- Missing policies remain decisions requiring confirmation; do not invent cancellation liability, exchange economics, fee clawback or closed-period accounting rules.

## Execution sequence

1. Preserve the complete request; inventory source/schema and current tests; run an isolated full backend baseline.
2. Record states, event ownership, dates and ledger/KPI impacts. Map all ON01–ON30, COD01–COD30 and RF01–RF40 to evidence and explicit gaps.
3. Reproduce recognition defects with focused failing tests. Correct independent payment, economic and cash sources while preserving original events and separate adjustments.
4. Audit cancellation/refund approval/execution, original voucher funding, shop/Affiliate recovery and uncertain external outcomes.
5. Audit authenticated GHN collection, fees and remittance; seven-day settlement, disputes, reservations, withdrawals and debt races.
6. Align overview/details/export and Buyer/Seller/Admin explanations with validated backend rules without redesigning the overview.
7. Execute regression, build and migration/history checks. Produce a handoff with case results, remaining decisions and operational limitations.

## Acceptance invariants

- Gross customer payments = successful online captures + actual COD collections; vouchers reduce customer obligation, not original merchant merchandise funding.
- Online belongs to PaidAt; COD to authenticated CollectedAt. An internal delivery edit cannot create actual collection. Existing authenticated GHN delivery with a valid COD amount is collection evidence, subject to the user's requested clarification.
- Fee/subsidy recognition follows earned delivery eligibility independently of seven-day wallet release. Positive original events and later negative adjustments retain their own periods.
- GHN gross remittance reduces receivable and increases actual cash once. Paying GHN fees independently reduces payable and cash once.
- Wallet credit, reservation, approval, internal debt offsets and provider-held refunds do not fabricate platform bank movements.
- Partial allocation uses original snapshots and cumulative rounding; aggregate refunds never exceed original eligible amounts.
- Seven days means 168 hours from verified delivery. Settlement and bank remittance are independent. Open disputes/refund obligations hold the related entitlement according to an explicit policy.
- Unknown external execution cannot be retried as a new payment or released as a proven failure.

## Decisions pending

User confirmed authenticated GHN delivery + valid actual COD amount as collection evidence; internal edits alone do not count. User has no established refund/fee/Affiliate/shipping-liability policy. The [decision table](finance-policy-decisions-2026-12-02.md) lists concrete unresolved choices. Dependent policy changes remain unimplemented; independent verification continues.
