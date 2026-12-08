# User withdrawal management

## Accepted scope
- Dedicated admin /withdrawals page, menu entry, status/search filters and 20-row server paging. Existing authenticated wallet request creates a PENDING item immediately.
- Confirm PENDING -> APPROVED (display “Đã xác nhận” on both clients). Then open a payout dialog with audited decrypted recipient, local VietQR using exact net payout and request reference, amount/fee/net, receipt upload and bank transaction reference.
- New user-wallet payouts require a validated receipt already stored on the same AffiliateWithdrawals record before APPROVED -> PAID (“Hoàn thành”). Preserve legacy Affiliate payouts and historical paid rows. No new tables, public receipt storage, payment gateway or automatic bank execution.
- Store image bytes/type/upload timestamp and actor, confirmation timestamp/actor, rejection reason and processing actor as additive columns. Max 5 MB JPEG/PNG/WebP; strict server validation and admin-only receipt read/write, no image sent to external services. Receipt upload only while APPROVED; terminal evidence cannot be replaced.
- Reject PENDING/APPROVED only with a nonempty reason (max 1000). Existing held gross amount returns to the owned user wallet exactly once. User notification includes reason and history shows the rejection/refund reason. Notify user for confirm/complete/reject, and active admins when a new user request arrives; idempotent replays do not duplicate notifications.
- Preserve existing status codes, fee/net accounting, debt checks, admin database-role verification, audited bank reveal, concurrency and per-user idempotency. QR is generated locally; unknown legacy bank names show manual recipient details with an explicit unavailable-QR state.

## Plan and verification
1. Backend DTO/entity columns, focused red tests, proof/rejection/state/notification implementation and additive migration.
2. Admin list + confirmation/payout/rejection dialogs; local QR and private receipt picker/preview; no completing without server proof.
3. User history reasons/status labels, notification destinations and balance/history refresh.
4. Run isolated localhost PostgreSQL integration tests (port 55439), admin/frontend tests, typecheck/lint and local browser previews. Never migrate the shared database, send actual transfers, deploy or commit without separate authorization.
