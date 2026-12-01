# Manual online receipts removed (2026-12-01)

- Removed admin POST `/api/admin/marketplace-finance/receipts`, `ReceiptInput` and `MarketplaceLedgerService.RecordReceiptAsync`.
- Verified `OnlinePaymentService.NotifyAsync` remains responsible for online payment status, replay protection, late cancellation refunds and accrual for delivered orders. No gateway changes.
- Retained `PlatformReceipt`: COD allocation, finance reports and historical online cash/evidence depend on it. Retained proof retrieval and historical receipts; no schema migration or data deletion.
- Replaced manual receipt scenarios with late verified webhook tests for MOMO/PAYOS, including cancellation replay and delivered-order accrual. Voucher coverage no longer creates unnecessary receipts for already-paid payments.
- Admin UI removes the payment receipt action and dialog mode; COD, shipping fees and compensation controls remain available.

## Verification
- Backend build: zero warnings/errors. Finance regression run: 70/71 initially passed; the remaining voucher test asserted legacy receipt presence. Updated it to assert no manual receipts; all 6 focused route/webhook/voucher cases then passed.
- Admin: 61 tests, typecheck, lint and production export passed. Browser verified payment list without receipt action on desktop and 390px mobile using synthetic local API fixtures; no console errors.
