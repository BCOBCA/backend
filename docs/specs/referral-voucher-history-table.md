# Referral received voucher history

Match the supplied reward-history reference: gift hero, referral/wallet links, received-voucher table with issue time, reward period, name/code/copy, value, expiry, live status and shopping action. Responsive layout uses compact voucher cards on narrow screens.

Add authenticated GET `/api/referrals/reward-vouchers?page=1&pageSize=20&periodType=MONTHLY_TOP|ANNUAL_RANK` returning `PageResult<ReferralReceivedVoucherDto>`. One row per issued voucher, newest issue first with stable ID tie-break. Only vouchers owned by the authenticated user and matching their grant/result and requested period type; use existing voucher status calculation. Retain the period-based reward-history contract. No schema changes or new dependencies.

Routes: `/referral-rewards` shows Top months only; `/referral-rank-rewards` shows annual Rank only. Wire the two referral dashboard history buttons to their respective route. Share the presentation component, use distinct query keys by type, and show the actual reward month/year rather than issuance month/year.

Plan: (1) owner-scoped backend paging and regression covering 21 vouchers and live statuses; (2) frontend table, copy feedback and 20-row pagination; (3) typecheck/lint, focused local PostgreSQL tests and browser preview. Verify next/previous boundaries and responsive layout. Never seed user data for this change.

Commands: frontend `npm run typecheck`, targeted `npx eslint`; backend bundled dotnet test with explicit isolated PostgreSQL connection/port.
