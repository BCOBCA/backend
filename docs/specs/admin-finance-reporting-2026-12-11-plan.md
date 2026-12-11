# Admin finance reporting implementation

The attached specification in admin-finance-reporting-2026-12-11.md supersedes
the earlier request to filter payments by current delivery status.

## Scope
Only Admin read/report services, DTOs, report exports, UI and tests/docs. No schema,
transaction workflow, wallet, payment provider, shipping or scheduled-job changes.

## Sources and recognition
| Metric | Existing source | Date |
|---|---|---|
| Payment | Payment paid evidence / CarrierCodCollection + authenticated legacy shipment events | PaidAt / CollectedAt |
| Refund | Refund status COMPLETED | CompletedAt |
| Settled platform fee | SellerSettlement recorded FeeAmount and refund allocation | SettledAt; legacy PAID PaidAt; later adjustment date |
| Voucher cost | SellerSettlement.PlatformVoucherSubsidy and allocations | Existing valid accrual/adjustment date |
| Shipping cost | ShippingChargeRules.Movements platform responsibility | Movement date |
| Affiliate | AffiliateBudgetEntry or legacy wallet-backed commission | SETTLE / reversal date |
| Shop wallet settlement | ShopLedgerEntry SETTLEMENT_CREDIT | CreatedAt |
| Cash | PlatformReceipt, withdrawals and existing confirmed payments | ReceivedAt / successful execution date |
| Debts/balances | Existing dated movements and allocations | As of report cutoff, including opening balances |

## Ordered tasks
1. Preserve paid-before-delivery and refund history. Add settled-fee reporting basis,
   traceable payment details and deterministic cross-period regression tests.
2. Audit pending shop earnings, withdrawal reservations and historical reconstruction;
   fix only read queries, disclose unsupported historical reconstruction.
3. Complete UTC+7 presets, metric cards, refunds/debts, two financial charts,
   read-only detail filters and XLSX export with matching snapshot metadata.
4. Add multi-sheet overview workbook using existing XLSX writer. No dependencies.
5. Verify focused local PostgreSQL integration suites, UI logic/typecheck/lint/build,
   browser desktop/mobile and exports. Review diff for operational code changes.

## Validation
Use local disposable PostgreSQL 127.0.0.1:55433 only. Force
ConnectionStrings__Default and BCOBCA_TEST_POSTGRES_PORT=55433 for every .NET test.
Run `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj
--no-restore --disable-build-servers -m:1 --filter FullyQualifiedName~AdminReporting`.
Admin: `npm.cmd test`, `npm.cmd run typecheck`, `npm.cmd run lint`,
`npm.cmd run build`; browser QA mocks only in .tools, never product code.

## Limits to report
No complete bank opening-balance or provider remittance feed; payment gateway and
other operating expense ledgers absent. No inferred bank balance/net profit.
Per-period unsettled fees remain distinct from accrued fees in existing audit views.
