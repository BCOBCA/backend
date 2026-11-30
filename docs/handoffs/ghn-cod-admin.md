# GHN COD receipts in Admin — 30/11/2026

## Delivered behavior
- Admin → Tài chính → Đối soát vận chuyển → Nhận COD / QR. Create a request for selected shipment COD, gross amount and Vietnam date period. Configure platform bank in Tài chính → Cấu hình. No buyer/seller changes.
- Account, bank BIN, holder, amount, transfer content and VietQR payload are immutable snapshots. QR is encoded/rendered locally using explicit `toqr@0.1.1`; PNG export includes account details. No QR service receives banking data and no message is sent to GHN automatically.
- `PENDING → CONFIRMED` requires private image evidence, exact amount, unique bank reference, actual received timestamp and explicit employee bank-credit attestation. Only confirmation atomically creates gross PlatformReceipts/CarrierReconciliation. Request creation, QR export and evidence upload do not reduce receivables or release seller money.
- `PENDING → CANCELLED` releases reserved allocations. Confirmed transactions are immutable. Same create ID/body, evidence ID/content and confirmation details replay safely. Revisions, shipment coordination writes and serializable transactions prevent double allocation/receipt. HTTP 409 means retry the entire operation after refresh.
- Append-only history records actor account ID/email, timestamp, action, reason and linked evidence. Creation/export/upload/view/confirm/cancel also write AuditLogs. Evidence remains private and is read through authorized APIs; PNG/JPEG/WebP signatures, 5 MB/image, 10 images/request, SHA256 deduplication, 8 MB JSON request bound.
- COD transfers and carrier fees are separate. New reconciliations reject fee netting; old offset records remain unchanged and explicitly labeled historical. Old direct POST carrier-reconciliations returns 409 directing admins into the evidence-backed workflow.
- `/carrier-period` reports opening/collected/received/closing COD independently from opening/confirmed-fees/paid/closing fees, plus historical offsets. Uses all rows and Vietnam calendar cutoffs, independent of list paging. Collection ledger captures verified partial/delayed GHN collections; paid-order status alone is no longer the receivable source.

## Main files and API
Backend: `CarrierCodRules`, `CarrierCodDtos`, `MarketplaceLedgerService.Cod`, `AdminFinanceService.Carrier`, `CarrierCodController`; DAL `CarrierCodTransfer/Line/Evidence/Event/Collection` and configurations. Existing GHN callback appends dated collection increments. Existing settlement protection rules remain the cash-release gate.

Under `/api/admin/marketplace-finance`: GET/PUT `carrier-bank-account`; GET `carrier-period`; POST `cod-transfers`; GET `cod-transfers/{id}`; POST `/{id}/export-qr`, `/{id}/evidence`, `/{id}/confirm`, `/{id}/cancel`; GET `/{id}/evidence/{evidence}`. New records sections `COD_TRANSFERS`, `COD_SHIPMENTS`. All require active Admin/SuperAdmin and no-store responses.

Admin: `features/carrier-cod.ts`, `components/finance/CarrierCodPanel.tsx`, `screens/FinanceScreen.tsx`; reuses existing finance visual controls and session client. File selection/PNG download target the browser admin. Bank confirmation time picker uses Vietnam local time.

## Verification
- Backend build clean. 32 focused Marketplace tests passed after migration update; added concurrency test passed separately; 11 GHN lifecycle rule cases and 11 automatic shipping regression cases passed. Includes actual PostgreSQL serializable races, image/QR rules, request/evidence/confirmation gates, immutable bank snapshots, cancellation, period carry-forward, independent gross COD and fees. All database fixtures use isolated PostgreSQL on 127.0.0.1:55433.
- Admin all test files passed; TypeScript and ESLint passed; web export completed. Existing node test runner subprocesses are sandbox restricted, so test files were run directly with `node --experimental-strip-types`, retaining node:test assertions.
- Chrome isolated local fixture verified request form/allocation, QR PNG export/history, image selection/upload, confirmation gate, final status/history and period update; no console errors. Desktop and narrow viewport inspected. Fixture data never enters the app database and does not call the deployed API.

## Deployment and limitations
- Additive migration `20261130013128_GrossCarrierCodReceipts` creates five private workflow/collection tables and receiving-bank fields. It snapshots stored legacy collected COD using existing shipment/payment timestamps; old collection dates may be approximate. Preserves all legacy receipts, fees and offsets. Down deletes the new workflow/evidence tables; do not use on shared databases.
- Migration was exercised on scratch databases only, NOT applied to application databases. Deploy backend/schema together with Admin, then enter the real platform bank BIN/account/holder before creating requests. No default bank account is seeded.
- Bank validation is manual. Screenshot upload alone does not prove funds arrived. No bank API, OCR or automated GHN remittance verification is claimed.
- Historical orders with multiple shipments remain a manual review boundary: one selected shipment per order per request, conservative aggregate payment receipt/reservation checks; no invented item-to-shipment allocations.
- Fees are reconciled by selected period and paid against individual confirmed charges using the existing audited payment action; no fee is deducted from a new COD receipt. Legacy offset data is retained only for historical reconciliation.

Spec: [ghn-cod-admin](../specs/ghn-cod-admin.md). Primary QR encoding references: https://github.com/subiz/vietqr and https://github.com/kitten/toqr.
