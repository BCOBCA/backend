# Shop settlement independent of carrier remittance

## Accepted rule
Verified delivered/completed orders with confirmed customer payment become eligible for automatic shop wallet credit after 168 hours, provided no active return/complaint or unresolved financial-data review remains. Carrier remittance and payment-provider cash reconciliation do not gate wallet credit or withdrawal from available balance. Customer payment confirmation remains distinct from receipt of cash by the platform.

## Implementation plan
1. Regression test: mature COD order credits once without any PlatformReceipt; money can be reserved for withdrawal while GHN receivable remains outstanding. Partial/full later remittance affects carrier balances only. Unexpired protection and unresolved disputes continue to block settlement.
2. Remove receipt gating from settlement worker, admin settlement status and seller wallet projection. Preserve waitingFundsBalance response field as zero for compatibility. Show eligible pending worker jobs as READY_TO_SETTLE in admin; retain explicit protection/customer-payment status.
3. Remove obsolete waiting-for-platform-cash controls/copy from seller wallet and admin settlement filters. Preserve COD and fee reporting separately.
4. Run scratch PostgreSQL finance/wallet regression tests, client typecheck/lint/tests and isolated browser checks. Update handoffs. No schema migration, shared data mutation or deployment.

## Commands and conventions
Use existing MarketplaceLedgerService transaction/idempotency rules and ShopLedgerEntry credits. Tests: `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false --filter FullyQualifiedName~MarketplaceFinanceFlowTests` with an explicit scratch connection override. Admin/seller: `npm run typecheck`, scoped ESLint and existing test runners. Never manufacture cash receipts to release shop funds.
