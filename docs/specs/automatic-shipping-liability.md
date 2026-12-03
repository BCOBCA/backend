# Automatic shipping liability from verified outcomes

## Objective and boundaries

Admin classifies the case outcome once, without entering shipping amounts or manually repeating its allocation on each fee. Reuse immutable ShippingChargeEvents and AuditLogs for structured source decisions; no new tables or financial caches. COD and online follow identical carrier-cost rules; payment recognition, vouchers, manual refunds and bank receipts retain their separate semantics.

Verified GHN reason codes for customer unreachable/refusal/change of mind imply platform responsibility for actual failed outbound/return transport fees. Failure/lost/damage status alone never proves shop/customer fault. Lost/damage and unknown/conflicting reasons remain unassigned pending contractual/admin resolution. Parse authenticated GHN invoice components separately for outbound and actual return transport; no return expense from an estimate, absent transport or zero return component. Never trust callback fee totals; query GHN. Unknown components/ambiguous discounts remain for reconciliation.

Admin complaint/refund resolution can include a structured ShippingConclusion with cause, evidence reference and applicable published/disclosed customer-return policy. Persist it in an existing audit record. Resolved historical cases can receive the same explicit classification through an authorized endpoint. Existing free-text reasons are never interpreted as fault. Old clients may omit classification, leaving costs unassigned. Confirmed cause is immutable except upgrading UNDETERMINED/CARRIER_INCIDENT to a verified cause; repeats replay safely. SUCCESS explicitly retains valid delivered outbound voucher allocation and never assigns customer-return costs.

Background processing consumes the verified case source and actual invoice, automatically creates allocation events, recovers shop fees through existing wallet/debt logic, and prepares the existing full-original-shipping refund obligation for confirmed shop/platform fault. Actual refund execution remains manual. Customer return fees move to customer liability only with received/accepted return evidence and valid published/disclosed policy; no automatic bank transfer or arbitrary withholding. Related fees use the same case evidence; ambiguous unlinked multiple-return costs stay pending.

## Invariants

- Invoice obligation is independent of cost allocation, bank payment and COD remittance.
- No monetary movement for estimated/absent return fees; known actual fees are recorded before final liability is known.
- Manual liability overrides remain authoritative; duplicate callback/source/worker cannot duplicate costs, debt or refund obligations.
- Fees arriving after case resolution still receive the same policy automatically.
- Existing invoice amounts are never overwritten by an allocation worker. Provider corrections to owned automatic invoices are dated journal deltas; manual invoices require manual reconciliation.
- Serialized locks, immutable source ids and deterministic references protect concurrent workers.
- Closed history is preserved: adjustments post in the open period with links to source date/evidence. No seller settlement while active dispute/return remains.

## Delivery plan and checks

1. Add contract/source validation and failing domain/integration cases for structured conclusions, unknown reasons and duplicate processing.
2. Reuse the existing liability core for manual and automatic callers, preserving admin authorization at public boundaries; add source-driven allocation worker and after-sales integration.
3. Extend authenticated GHN failure reason capture and segmented actual outbound/return fee sync with retry. Verify provider state, reason provenance, no fabricated return travel and unknown-code handling against official GHN reason/callback/fee docs.
4. Add a single outcome classification control to admin complaint/refund resolution and a late-classification path for resolved historical cases. Explain automatic allocation and pending evidence; retain financial admin overrides.
5. Test COD/online, refusal/unreachable, shop/platform fault, policy-bound customer return, lost/damage/unassigned, partial returns, late invoices, repeat/concurrent workers, manual overrides, refunds in progress and closed periods. Use isolated localhost:55433 PostgreSQL through bundled ../.tools/dotnet/dotnet.exe; verify admin tests/typecheck/lint/export and synthetic browser flows. No live financial writes or deployment during tests.

Official sources: https://developer.ghn.vn/en/docs/master-data/reason-code ; https://developer.ghn.vn/en/docs/webhook/callback-order-status ; https://developer.ghn.vn/en/docs/order/fee . Reason mapping is restricted to explicit documented codes, never Vietnamese text matching.
