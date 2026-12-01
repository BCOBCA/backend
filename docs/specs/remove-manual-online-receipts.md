# Remove manual online payment confirmation

## Objective and acceptance
- Remove the admin receipt button, dialog mode and POST `/api/admin/marketplace-finance/receipts`.
- Verified online notifications remain the authority for payment status, including late captures and replay protection.
- Preserve `PlatformReceipt` and financial proofs: COD, cash reports and historical online evidence depend on them. No database deletion or migration.

## Plan
1. Remove the UI entry point and receipt-only state from `admin/src/screens/FinanceScreen.tsx` and `admin/src/components/finance/FinanceOperation.tsx`; verify TypeScript and admin tests.
2. Remove the controller action, ledger method and request DTO; migrate affected tests to verified webhook captures. Verify backend finance tests, including late capture/refund and voucher cases.
3. Review dependencies and document the handoff; verify the exported admin page in the browser when accessible.

## Conventions and boundaries
Use existing React Native/TypeScript and C# partial services and xUnit tests. Preserve existing style, e.g. `if(kind==='CLAIM')`. No dependencies, gateway behavior changes or schema changes. Historical receipt evidence remains readable.

## Commands and tests
- Admin: `npm run typecheck`, `npm test`, `npm run lint`, `npm run build`.
- Backend: `dotnet test BCOBCA.Tests/BCOBCA.Tests.csproj --filter FullyQualifiedName~MarketplaceFinanceFlowTests`.
- xUnit: assert retired route is absent; verified late notifications accrue/refund once without manual receipts. Keep existing webhook signature/amount/replay checks.
