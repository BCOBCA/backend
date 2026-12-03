# Automatic shipping liability — 3 December 2026

## Contract and implementation

- Specification: `docs/specs/automatic-shipping-liability.md`; policy remains `docs/specs/shipping-liability-matrix-2026-12-02.md`.
- No schema migration, new tables or balance cache. Typed `ShippingSource` snapshots live in existing `AuditLogs`; actual costs and allocation changes use immutable `ShippingChargeEvents`.
- Admin complaint/refund decisions optionally include `shippingConclusion`. The seller endpoint rejects this field. Admin can classify accepted/resolved historical cases using GET/POST `/api/admin/marketplace-finance/shipping-conclusions/{COMPLAINT|REFUND}/{caseId}`. Known conclusions are immutable; uncertain/carrier conclusions can be upgraded with a new audit source. Replays are idempotent.
- `ShippingLiabilityWorker` scans every 30 seconds, independent of carrier order-creation flag. Separate invoice allocation and original-shipping refund-entitlement jobs handle missing invoices and late verified COD payment. Failed work receives a five-minute retry marker in a fresh scope.
- Verified GHN failure callbacks capture exact documented refusal/unreachable/change-of-mind codes; unknown or damage claims do not imply shop fault. GHN detail status and timestamp authenticate callback reason; SOC authenticates amounts. Returned callbacks can preserve the last verified failure reason.
- Failed final shipments synchronize outbound and return invoice components separately. Zero/absent return components never create return charges. Owned automatic invoices receive dated correction events; manual/historical invoices require reconciliation. Recent final shipments poll every 30 minutes; old shipments remain eligible with daily polling. Failed retrieval retries after five minutes.
- Allocation precedence: explicit manual primary/related fee decisions; conclusive admin case over carrier reason; conflicting conclusive cases leave costs unassigned. Store coordination precedes charge locks. Scope ambiguity retries until case linkage becomes available.
- Shop fault uses existing shipping debit/recovery/debt ledger. Fault by shop/platform prepares full customer-paid original shipping refund once, including partial merchandise returns. **No automatic bank refund, transfer, GHN payment or invented COD bank receipt.**
- Customer return responsibility requires valid policy publication before the order, disclosure before the return request, accepted refund and received goods. Allocation does not itself deduct the customer refund; authorized deduction remains separate.
- Corrections post to the current open period, preserving original dates/evidence. Active returns/disputes and unassigned fees retain existing settlement holds.
- Concurrent invoice writers use existing `DatabaseConflicts.IsConcurrency` to recognize wrapped PostgreSQL serialization/deadlock errors. The losing transaction rolls back and retains its independent retry schedule; it is never replayed in a context carrying rolled-back changes.

## Deliberate reconciliation paths

- Unknown GHN codes, conflicting cases, missing proof of return transport and ambiguous linkage across multiple returns remain pending; admin resolves business evidence or uses the existing audited financial override.
- Combined GHN coupon discount and return transport lack a verified directional discount split: retain pending reconciliation rather than invent outbound/return costs.
- Lost/damaged compensation and beneficiary stay case-specific under existing admin workflow.
- This extends failed-shipment price synchronization. Existing delivered-fee synchronization remains unchanged; it is not a general recurring repricing service for already-recorded successful invoices.
- Legacy free text is never reinterpreted as fault. Accepted historical cases require explicit structured classification.

## Validation artifacts

Isolated PostgreSQL localhost:55433, bundled .NET 10; `.local/finance-audit-results/shipping-auto-*.trx`, `.local/shipping-auto-*.log`. Admin tests/typecheck/lint/export and synthetic mobile/desktop browser results are recorded in the corresponding admin handoff. No live order or financial state was changed during verification.

The broad initial suite was stopped after exposing a wrapped concurrency error in `ConcurrentFeeWorkersCannotPostTwoInvoices`; the targeted reproduction confirmed it and the GHN synchronizers now handle it as a retryable conflict. The final verification is the affected shipping/GHN/after-sales regression group plus explicit automatic-allocation concurrency tests, not a claimed full-suite pass.

Latest result across the focused, affected regression, final-case and real partial-return workflow reruns: **145 distinct relevant tests passed, no unresolved failure** (`.local/shipping-auto-verification.json`). The ambiguous-return fixture was replaced with the real request → receive → inspect → manual refund → second request/rejection workflow to respect refund uniqueness and cash constraints. Desktop/mobile admin verification passed alongside 74 admin tests, typecheck, lint and web export. No migration or production data write.
