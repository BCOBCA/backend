# Marketplace finance audit — execution plan

Source of requirements: [user specification](marketplace-finance-audit-2026-11-30.md). Preserve current configuration (including the configured 12% platform fee, 24-hour shop response and withdrawal limits); no financial-data rewrite, shared migration, database reset, deployment or auto-commit is authorised by this implementation task.

## Decisions
- Latest COD clarification: authenticated successful GHN delivery confirms customer COD payment directly. Do not require a separate `is_cod_collected` flag/callback. Record the verified shipment COD amount/collection date and carrier receivable; actual GHN bank remittance stays separate. See `cod-delivery-confirms-payment.md`.
- User confirmed: successful delivery completes the order immediately. Automatic shop settlement is separate and starts after the 168-hour protection period, never gated on GHN remittance.
- GHN remits gross COD weekly; shipping fees are paid separately. Receipt posting changes cash/receivables, never repeats shop credit, fee revenue or shipping charges.
- User selected both PayOS and MoMo but explicitly requested domain logic only, with actual online payment disabled. Never activate an unsigned callback or infer payment from a browser redirect.
- Affiliate business changes are deferred at the user's latest request. Preserve existing actual bank payouts when totaling cash; do not expand affiliate commission, ranking or withdrawal workflows in this task.
- Undefined fault allocation, exchange/replacement protection and late warranty policies must remain explicit/manual review until confirmed; do not invent financial liabilities.

## Phases and acceptance
1. [ ] Audit current source, database schema/config and historical anomalies read-only. Map existing correct workflows, gaps, risks and 37 acceptance scenarios. Record evidence rather than guessing missing cash facts.
2. [ ] Delivery/payment: verify trusted GHN states and collection, source timestamps, replay/out-of-order behavior, zero-cash orders and checkout payment capability. Preserve separate delivery/customer payment/collection status; add online integration only with a confirmed provider contract.
3. [ ] Returns/complaints/refunds: early paid cancellation, failed delivery vs customer returns, partial/refund-only cases, confirmed refund cash/proofs/beneficiary, failure/unknown states, immutable/idempotent reversals and automatic decision handoff. No duplicate complaint decisions in finance.
4. [ ] Settlement/wallet: 168 hours, disputes and refund obligations, independent GHN remittance, safe replay/restart, multi-shop separation and visible pending/protection rows before actual credit. Withdrawal reservations, verified payments, uncertain transfer safeguards.
5. [ ] GHN: gross weekly receipts, carryover/partial/batch remittances, mismatch/overdue visibility, fee confirmation vs estimates, fee payment proofs and independent liabilities/compensation. Preserve bank account contract settings.
6. [ ] Reporting/API: one actual cash source, separate internal ledger, customer payment totals vs verified collections, historical unknowns, precise rounding, timezone boundaries and export parity. Include affiliate paid cash and avoid payable double counting.
7. [ ] Admin: eight clear tabs (Overview, Cash flow, Settlements, Carrier reconciliation, Store balances, Withdrawals, Refunds, Configuration). Preserve debt functions in store/carrier views; six overview groups, context-specific status labels, appropriate actions and accessible responsive tables.
8. [ ] Buyer/Seller: align payment/returns/refunds/wallet histories and protection rules; no client-side authoritative money calculation. Surface missing verification honestly.
9. [ ] Validate focused/full relevant .NET scratch tests and client tests/typecheck/lint/build; browser verification against real local API where available, isolated fixtures only for safe automated edge-case QA. Final audit/handoff covers schema/API changes, formulas, test evidence, risks, required provider/config and policies.

## Working boundaries
- Existing uncommitted buyer, seller and admin work predates this audit; preserve unrelated changes.
- Only scratch PostgreSQL may be migrated for automated tests. Shared database inspection stays read-only. Prepare migration/backfill/dry-run/rollback artifacts for review when needed.
- Use current entities and DTO patterns. Prefer focused services/components and existing ledger/transaction/idempotency constraints; no new accounting engine or redundant tables.
- Live data omissions do not justify synthetic receipts, payments, carrier collections or rewriting completed financial transactions.

## Commands
Backend SDK: `.tools/dotnet/dotnet.exe`; use `--no-restore -m:1 -nr:false -p:UseSharedCompilation=false` and explicit scratch connection overrides for tests. Admin/Seller/Buyer: `npm run typecheck`, scoped ESLint, existing Node/Vitest suites and Expo web exports with matching SDK docs. Runtime browser checks via Chromium DevTools.
