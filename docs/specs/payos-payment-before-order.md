# PayOS: payment before order placement

## Objective and acceptance
- Choosing QR only selects the method. Pressing Place order reserves a 15-minute draft and opens one QR for the entire checkout.
- Existing Orders/Payments store drafts as `AWAITING_PAYMENT` / pending payment. No schema changes, new session table or persisted QR payload.
- Drafts retain selected cart items and remain outside buyer/seller order lists. They cannot be confirmed or shipped.
- Verified full provider payment atomically changes all live drafts to `PENDING`, clears only matching purchased cart lines and exposes placed orders. Frontend never trusts redirect flags.
- Exiting or QR expiry cancels all unpaid drafts, releases stock/voucher holds, keeps the cart and returns to checkout. Late verified payments to cancelled drafts follow existing refunds, never revive the order.
- QR creation errors are retryable without duplicate drafts. Display data stays in query memory; reload recovers the original provider checkout, never silently creates a second payment reference.
- COD and wallet remain unchanged. Partial/excess payments retain existing verification/review handling.
- Re-entering checkout explicitly recovers orphaned unpaid QR drafts before fetching cart/voucher preview. Authenticated POST `/api/orders/payment-drafts/recover` is owner-scoped and idempotent; it cancels only unpaid draft groups, including legacy pending QR checkouts. Paid voucher usages remain consumed. The frontend must not repeat recovery on focus/reconnect or while displaying QR.
- The expiry worker also checks the QR's 15-minute deadline even when inventory reservation rows are missing or already released. Recovery and capture share the existing root-payment lock; late money follows the existing refund rules.

## Plan and tasks
1. Backend regression: draft/cart/list visibility, promotion after capture, expiry/abandon, replay and late callbacks. Add draft lifecycle and owner-only abandon endpoint using existing cancellation rules and payment lock.
2. Frontend regression: create/cache QR on submit, no order-success navigation before paid, expiry/back return to checkout, status polling and lost-response recovery.
3. Verify real QR rendering in synthetic browser fixtures; run focused finance and frontend tests, typecheck, lint and export. Update handoffs.

## Commands and boundaries
Backend: `../.tools/dotnet/dotnet.exe test BCOBCA.Tests --no-restore --disable-build-servers -m:1 --filter FullyQualifiedName~PayOs` with disposable PostgreSQL 127.0.0.1:55433 only.
Frontend: `npm test -- tests/payos-checkout.test.ts tests/payos-payment-view.test.tsx tests/checkout-route.test.tsx`; `npm run typecheck`; `npm run lint`; `npm run build`.
Follow existing C#/TypeScript conventions. Never write hosted financial data or use real payments as tests. Preserve unrelated pending changes. Deployment remains separate.
