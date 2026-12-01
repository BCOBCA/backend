# Admin finance redesign: audit and implementation

Source of requirements: [accepted brief](admin-finance-redesign-brief.md). Preserve all existing uncommitted fee/overview changes. Configuration UI, services, DTOs, entity and policies are frozen; saved SHA256 checks verify this boundary.

## Audit
- Existing entities: Payment/PaymentTransaction, CarrierCodCollection/Transfer/Line, PlatformReceipt, ShippingCharge/CarrierFeePayment, SellerOrder/Settlement, SettlementRefundAllocation/Adjustment/Recovery, ShopLedgerEntry/Withdrawal, Refund/RefundLine/complaints, OrderItem/OrderVoucherApplication, AffiliateCommission/WalletTransaction/Withdrawal. Existing migrations and immutable cash/ledger records are reusable.
- Existing workflows already separate COD collection from remittance, settle eligible shops before remittance, preserve monetary snapshots, use serializable transactions and references, handle partial refunds, retained withdrawals on unknown execution and signed gateway notifications. Keep them and run their regression suites.
- Defect: overview customer-paid and daily payment totals include legacy COD PAID flags without evidence. Fix verified online + actual COD collections, with legacy gaps shown separately.
- Missing: grouped finance navigation, unified classified events, performance statement and series, shop finance portfolio, report catalogue and actual XLSX exports, focused filters for withdrawal/refund status groups, actionable finance alerts and clear unsupported-data states.
- CSV export already escapes formula prefixes but is not XLSX. Add a minimal native OpenXML writer with numeric money cells, formula-safe text and complete filtered results capped at 50,000 rows.
- No supported bank/provider remittance feed, opening bank balance, remittance due-date policy, standalone payment/operating-fee ledger, or Accountant role exists. Do not invent thresholds, balances, events, role grants or costs; expose data limitations and use existing Admin/SuperAdmin controls. No external integration or new financial settings.

## Ordered slices
1. Tests: confirmed customer receipts, as-of balances, independent fees/vouchers, event classifications and safe XLSX. Keep config hashes.
2. Backend: correct payment totals; add scoped economic/event/report/portfolio read models, daily series and alerts; reuse existing transactional writes. Add read-only endpoints with existing authorization and validation. No schema changes needed for supported sources.
3. Admin: nine finance destinations within the finance menu, existing operational drilldowns, focused transaction/status tabs, performance/report pages and portfolio; retain configuration component byte-for-byte. Add Vietnam yesterday/current-week presets without changing other presets.
4. Connect all official pages to authenticated APIs; no fixture data in application source. Add accessible metric explanations and skeleton/error/empty states.
5. Verify: focused and existing finance/voucher/cancellation/split-order/security tests; admin tests, typecheck, lint, export, real-browser checks against local test API; reconcile exported totals with the same sources; verify config hashes. Document actual results, formulas, API map, 24-case coverage and limitations.

## Commands
Backend: workspace `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj` with the appropriate finance filter; local PostgreSQL on 55433. Admin: `npm test`, `npm run typecheck`, `npm run lint`, `npm run build`.

## Confirmed scope clarification
User confirmed no Accountant role is needed; Admin handles all finance operations. Keep existing Admin/SuperAdmin permissions and configuration access unchanged.

## Completed verification

Backend/admin read models and UI shipped in working trees. Shipping expense now separates customer pass-through using order snapshots; active queues include carryover. Build, 110 relevant backend regressions, later focused checks, 64 admin tests, typecheck, lint, web export and real-service Chrome desktop/mobile/error/retry/filter/paging/export checks passed. Five configuration guards unchanged. Full details: `../handoffs/admin-finance-redesign.md`. No schema migration, deployment or new commit for this slice.
