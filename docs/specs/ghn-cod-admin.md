# Admin GHN COD receipts and separate carrier fees

## Objective and accepted behavior
User requested this change in Admin only. GHN remits gross collected COD; carrier fees are separate payables, never deducted from new COD receipts. Existing historical offsets remain unchanged and explicitly labeled legacy.

Admin creates an immutable receipt request with amount, Vietnam date range, selected shipment allocations, bank-account snapshot and unique transfer content. The system generates VietQR locally. Creating/exporting QR or attaching evidence never posts cash. An administrator verifies the actual bank credit, enters bank reference, received date and exact amount, attaches image evidence and confirms. Only this confirmation creates reconciliations/receipts, once. Cancellation releases pending allocations. Images and history remain available to authorized administrators; every mutation/export records actor, time and reason. No automatic transfer or OCR confirmation.

Platform receiving bank account is configured in Admin with optimistic concurrency. Missing configuration blocks creation; no invented bank account. QR snapshot is unchanged by later bank configuration edits. Pending requests reserve shipment COD allocations without reducing receivables. Confirmation checks remaining collected COD again under serializable transactions. Mismatched amounts and reused bank references cannot post. Confirmed transactions cannot be edited/deleted.

## Period reconciliation
Selected Vietnam calendar dates show opening COD receivable, collected COD, confirmed receipts and closing receivable; separately opening carrier payable, actual fees, payments and closing payable. Legacy offsets are shown separately. Partial receipts/payments carry forward. Actual verified shipment collections, including partial collections, are the COD source; estimates/uncollected orders are excluded.

## Plan and checks
1. Add failing rule/flow tests for gross receipts, independent fees, request/evidence/confirmation gates, access, repeated/concurrent confirmation and historical periods.
2. Add entities/configuration/additive migration, local VietQR payload, protected image storage, request service/API and period report. Preserve prior migrations and financial history.
3. Integrate Admin finance requests, QR export, image selection/upload, confirmation, cancellation, actor history, bank configuration and period balances; preserve current visual conventions.
4. Run focused .NET tests on isolated PostgreSQL 55433, backend build, Admin tests/typecheck/lint/web export and real browser fixture checks; review correctness/security and update handoff.

## Structure and commands
Backend Common/CarrierCodRules.cs, Services/MarketplaceLedgerService.Cod.cs, DTOs/CarrierCodDtos.cs, DAL entities/configurations/migrations and API controller. Admin components/finance and features/carrier-cod.ts. Existing decimal money, explicit DTOs and SERIALIZABLE repository conventions.

PowerShell: `$env:DOTNET_CLI_HOME="$PWD/.local/dotnet-home"; ./.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests --no-restore --filter FullyQualifiedName~Marketplace`; `npm --prefix admin test`; `npm --prefix admin run typecheck`; `npm --prefix admin run lint`; `npm --prefix admin run build`.

## Boundaries
Authorized: source changes, additive migration, image upload handler and test fixtures. Never apply migrations to application/shared databases, transmit real bank data/evidence to QR providers, send messages to GHN, or rewrite historical offsets. No buyer/seller screens changed. Manual confirmation attests the employee checked the bank; an uploaded screenshot alone is insufficient. Images JPEG/PNG/WebP, max 5 MB each, max 10 per request, stored privately in database, immutable. QR encoded locally using installed toqr renderer (explicit dependency).

## References
VietQR merchant-presented TLV format (NAPAS GUID A000000727, QRIBFTTA, VND 704, CRC16-CCITT-FALSE). Primary implementation https://github.com/subiz/vietqr and encoder https://github.com/kitten/toqr. No bank API integration.
