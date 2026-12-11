# PayOS QR checkout ? simplified storage

## Current behavior
One PayOS QR covers all shops in a checkout. After verified payment, normal order confirmation/delivery/settlement rules apply and GHN collects zero COD. User requested removal of the separate payment-session design.

## Existing storage only
- `Orders.CheckoutGroupId`: group of child orders.
- `Payments.ProviderReference`: shared numeric PayOS merchant order code, committed before provider HTTP. No QR/link is stored here. COD keeps this field empty.
- `Payments.Amount`, `PaymentMethod=PAYOS`, `Status`, `PaidAt`: existing per-order payment fields.
- `PaymentTransactions`: authenticated successful payment allocations, actual bank reference in `TransactionCode`, unique event per payment.
- `AuditLogs`: verified webhook references, unknown signed samples and amount-review evidence.

Removed the unshipped session entity, configuration, migration/designer, FK/property and model-snapshot changes. DAL matches the pre-feature schema. No new table, column or migration is required. No live database was altered.

## Flow
1. Checkout creates ordinary unpaid PAYOS orders/payments, with the same checkout group. Inventory is held for 15 minutes; confirmation requires payment, unlike COD.
2. Opening payment commits a shared provider reference under a root-payment lock, then creates or recovers the PayOS link using that reference. Multiple shops never require multiple QR payments. There are no local session counters, leases, QR records or dedicated PayOS background jobs.
3. Signed webhook checks the reference maps to exactly one owner/checkout, verifies amount/currency/link and authenticated provider bank history. Full exact money marks all child payments paid atomically through existing online capture logic. Duplicate/concurrent events do not post twice.
4. Partial money remains unpaid; excess requires existing finance review. Cancelled children paid late use the existing refund-to-user-wallet rules. Nothing invents COD collections, seller earnings before delivery or bank receipts.
5. Frontend polls local payment status. QR/bank display fields remain only in memory and are discarded for other references/checkouts. Manual checking can query PayOS. On reopening without cached QR, the provider link is recovered and the genuine PayOS page remains available. No fake/reconstructed bank QR is generated.

## API
- GET `/api/payments/online/capabilities`.
- POST `/api/payments/online/payos/orders/{orderId}/checkout` (owner).
- GET `/api/payments/online/payos/orders/{orderId}` (owner, local status).
- POST `/api/payments/online/payos/orders/{orderId}/refresh` (owner, verified provider check).
- POST `/api/payments/online/PAYOS/webhook` (signed, limited request size/rate).
- Legacy POST `/api/payments/online/PAYOS/{paymentId}/checkout` resolves the same checkout.

## Activation
Backend environment, with real merchant values:
```dotenv
Payments__PayOS__Enabled=true
Payments__PayOS__ClientId=YOUR_CLIENT_ID
Payments__PayOS__ApiKey=YOUR_API_KEY
Payments__PayOS__ChecksumKey=YOUR_CHECKSUM_KEY
App__PublicUrl=https://YOUR_CUSTOMER_WEB_ORIGIN
```
Use HTTPS for the frontend URL (loopback HTTP only for development). Register `https://YOUR_BACKEND_ORIGIN/api/payments/online/PAYOS/webhook` with PayOS, then restart/deploy backend and frontend. Return/cancel flags never establish payment. Keys must not go to the frontend. No migration is needed for this feature. Merchant keys/URL were absent when implementation began; no live PayOS request or payment was performed.

## Verification
- New schema regression first failed against the old session model, then passed after removal.
- Simplified backend run: 18/18 passed. Broader regression: 144/144 passed, including same-reference recovery, concurrent webhooks, per-child refunds, actual bank references, schema absence, GHN/COD and affiliate regressions. Runs overlap.
- Frontend: 724/724 tests passed; TypeScript, lint and web export passed. Tests cover local-only polling, in-memory QR retention, stale-reference rejection and paid/partial display.
- EF reports no model changes since the last existing migration; `git diff -- BCOBCA.DAL` is empty.
- Real browser/local mocks at 320px: five polls produced READ=5/CREATE=1/VERIFY=0 while retaining one QR. A simulated webhook update produced READ=6/CREATE=1/VERIFY=0, paid state and zero QR elements. No horizontal overflow or console errors. No production account was used.
- Tests use disposable PostgreSQL 127.0.0.1:55433 and mocked provider HTTP; no production database or money movement.
- No deployment performed.

## Review
No schema addition or alternative session storage remains. Provider identity is committed to existing payments before HTTP; duplicate callbacks are serialized through an existing payment row and guarded by existing unique payment events. Actual bank reference, amounts, owner and checkout mapping are verified before any paid status or wallet refund. Unrelated frontend work is preserved.

## Webhook activation diagnostics
ExceptionMiddleware logs each PayOS webhook request's method, HTTP status, exception type and trace ID, including 4xx rejections. It does not log payloads, headers, query strings or exception messages. A PayOS dashboard confirmation error 400 alone does not identify the downstream webhook status. Search Render logs for `PayOS webhook` after retrying confirmation. No signature verification has been relaxed; deployment and the actual failing PayOS callback remain necessary to diagnose production activation.

The PayOS client now logs fixed parser field paths and exception types when malformed callbacks produce HTTP 400 (for example, `success` or `data.orderCode`). No payload values, signatures, keys or exception messages enter these logs; public error responses and verification rules remain unchanged. Regression tests cover signed malformed payloads and log redaction.

Live investigation: merchant `confirm-webhook` returned HTTP 200/code `00` for channel BCA/MBBank and the configured Render URL, while the dashboard returned code `222`/HTTP 400 for the same submitted URL. Subsequent deployed diagnostics identified `PayOS webhook malformed at success; failure KeyNotFoundException`: the dashboard validation request omits the envelope `success` field. The parser accepts an absent `success`; if present it must be boolean true. Signature validation still runs first, both envelope/data codes must be `00`, currency must be VND, and downstream bank-history/amount validation is unchanged. Regression cases cover missing/true success, explicit false/null/string/number, invalid signatures, failure codes and non-VND currency. Deploy this parser fix and retry the actual dashboard confirmation; merchant API success alone does not prove dashboard activation.


## Payment before order placement (2026-12-11)
- New QR checkouts use existing Orders/SellerOrders with AWAITING_PAYMENT. Cart items remain until verified exact full payment; drafts are excluded from buyer/seller order lists and cannot enter fulfillment.
- PayOS capture promotes live drafts to PENDING, posts placement notifications and removes only unchanged matching cart lines in the same root-payment transaction. Partial payments do not place orders; duplicate callbacks do not promote twice.
- Owner POST /api/payments/online/payos/orders/{orderId}/abandon cancels all unpaid drafts under the same payment lock as capture. Expiry also cancels the group and releases holds. Paid cancellation races retain the paid order; late funds on cancelled/expired drafts follow existing wallet refunds and return REFUNDED rather than placed-success status.
- No tables, columns or migration. Deploy backend before frontend. Live payment/deployment verification remains separate.
- Tests cover multi-shop capture, retained/edited cart, abandon/replay/ownership, expiry, late callbacks and cancelled-child refunds. SellerReadTests now rejects non-loopback database connections after an older test loaded hosted configuration; its temporary test database cleanup completed, and the test passed with the explicit local connection.

Final local validation: 39 backend PayOS/cancellation/wallet/seller cases passed. Frontend full suite 733/733 passed, then focused final label/navigation checks passed. TypeScript, source lint, web export and synthetic browser QR states passed. No deployment for this change.


## Recover voucher holds after lost login / abandoned QR
- Root cause: an expired login clears frontend query state and prevents authenticated abandon; APPLIED voucher usage remains held until backend expiry, so a new checkout could not reuse it.
- Owner POST /api/orders/payment-drafts/recover closes unpaid QR groups (AWAITING_PAYMENT and legacy PENDING) with the existing root-payment lock/cancellation flow. It restores voucher usages/owned availability only after all beneficiaries cancel. Paid usages and other users remain protected; late funds retain existing refunds.
- Checkout runs recovery once per entry/user before cart and voucher preview; it blocks placement until recovery succeeds and invalidates held cart/voucher data. Focus/reconnect never restart recovery. No schema migration or new dependency; deploy backend before frontend.
- Expiry now also uses the 15-minute QR deadline without requiring HELD inventory rows. Local regression covers missing holds, multi-child vouchers, retry/reuse, real paid usage and owner scope.
- Synthetic browser: RECOVERING has no cart/preview reads; recovery completes before VOUCHER AVAILABLE. Focus/reconnect keeps recovery at one call. No real payments or hosted database tests.

Final recovery validation: 46 backend PayOS/voucher/store-split cases and 735 frontend tests passed; TypeScript, targeted lint, web export and the real-query synthetic browser flow passed. Updated the older store-split refund test to use the existing wallet refund reference contract rather than a bank reference; no refund implementation change. No deployment.
