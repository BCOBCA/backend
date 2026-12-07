# Affiliate wallet history

- Show one read-only list: transfers to the user's wallet, credited commissions, pending commissions, unsuccessful commissions. Remove bank-withdrawal tabs and raw internal ledger movements from this UI.
- User correction: pending status is only “Đang chờ về”. Do not show delivery/7-day steps or a countdown. Existing release/return rules are unchanged.
- New authenticated GET /affiliate/wallet-history, paginated with period/search/kind=all|transfer|credited|pending|failed. Preserve old transaction/withdrawal APIs for historical compatibility.
- Project one commission row per owned attributed order item, using checkout snapshots before a commission exists. Actual CREDIT evidence determines success; time alone cannot imply credited money. Cancelled/refunded/reversed commissions fail. Reflect partial reversals and recovery without exposing buyer identity or mutating money.
- Transfers require committed transfer and matching source-wallet debit; exclude legacy bank withdrawals and duplicate pending/debt ledger rows. Apply ownership/filters before pagination, deterministic date/id ordering.
- Frontend displays status and estimated pending/failed amounts without a misleading plus sign or available balance. Keep real bank withdrawal history in the user wallet.
- Validate PostgreSQL projection, ownership, filters/pagination, no duplicate commission rows, pre-delivery pending, post-window still-pending, failures and actual transfers. Verify frontend rendering, tests, typecheck/lint and browser layout.
