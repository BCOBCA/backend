# GHN receipts and fee payments

## Objective and accepted scope
- Admin records COD already received under the existing GHN contract bank arrangement. No bank configuration or QR request is needed. Enter actual receipt date/time, bank reference, amount and shipment allocations. Partial receipts leave the balance outstanding; no shipping fee deduction.
- Admin records separate GHN fee payments for selected outstanding confirmed fees (including carryover). Enter actual payment date/time, bank reference, amount, allocations and a mandatory PNG/JPEG/WebP proof up to 5 MB. Keep actor/time/history and proof available after saving.
- Record financial facts atomically and idempotently. Reject over-allocation, duplicate bank references, unauthorised actors and invalid evidence. Preserve old records; legacy QR endpoints remain available only for existing compatibility. New admin screens use direct receipts.

## Plan and verification
1. Add direct COD receipt regression tests, including no bank/QR setup, backdated/partial receipts, retries and rollback.
2. Add fee payment storage, DTOs and endpoints with evidence, allocation validation and payment history. Generate a local EF migration; do not apply to shared databases.
3. Replace admin QR creation with receipt entry; add period fee payment entry/history with proof viewing. Remove receiving-bank configuration from finance UI.
4. Run targeted .NET/PostgreSQL scratch tests; admin Node tests, typecheck/lint and isolated browser interaction checks. Update handoff.

## Conventions and commands
Backend: existing MarketplaceLedgerService partial classes, explicit DTOs, EF transactions and AuditLog. Admin: existing React Native/Expo finance components. No new package dependencies.
Tests: `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false --filter FullyQualifiedName~MarketplaceFinanceFlowTests`; run only with scratch PostgreSQL connection override.
Admin: `npm run typecheck`, `npx eslint src/components/finance src/features/carrier-cod.ts src/screens/FinanceScreen.tsx`, `node --experimental-strip-types tests/finance.test.mjs`.
