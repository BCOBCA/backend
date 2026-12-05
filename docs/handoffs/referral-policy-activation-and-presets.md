# Referral activation and standard reward presets

Superseded for reward creation/issuance by `referral-manual-award-approval.md` and `admin/docs/handoffs/referral-reward-json-and-approval.md`: presets now store inline JSON definitions, create no catalog vouchers, and require explicit award approval. The obsolete enrollment table is also removed by the latest migration. The implementation/results below document the earlier iteration.

## Diagnosis
- User configured monthly Top only and received publication/activation notices dated 01/12. Fresh public hosted API reads returned UNPUBLISHED for both MONTHLY_TOP 2026-12 and ANNUAL_RANK 2026.
- Reproduced on isolated PostgreSQL: monthly-only policies can activate and notify without a monthly period, because period creation requires an annual qualification parent. Three regression cases failed before the fix.
- Buyer live/native notification handlers did not invalidate referral caches, and policy notifications had no inbox destination.

## Changes
- Monthly publication now requires published annual policy coverage (or a compatible existing annual period). Runtime skips blocked monthly activation while allowing annual setup to proceed; activation notices require a published period. Previously ACTIVE blocked monthly policies recover once annual coverage is configured. No historical snapshots are rewritten.
- New Admin POST `/api/admin/referral-management/policies/presets` creates/reuses two drafts plus private reward templates using existing standard reward definitions. Atomic transaction, existing authorization/audit, repeated calls preserve matching drafts. Effective dates avoid published/scheduled policies and published periods. No notifications, public policies or recipient vouchers are created by this action. No migration required.
- Admin button “Tạo sẵn Top tháng & Rank năm”; monthly-without-annual state is explained with a direct annual setup action. Review and publish annual policy before monthly policy. Existing published monthly-only policy resumes after annual policy setup.
- Buyer cache invalidation covers referral programs, standings, personal results, reward history and owned vouchers. Inbox/native policy notifications open `/info/referral`; inbox navigation refreshes policy caches even for an older notice.

## Standard tables
- Monthly Top 1/2/3/4–10/11–20/21–30/31–50: 500k/400k/300k/200k/150k/100k/50k, one voucher per winner, 30-day validity, no voucher order minimum.
- Annual thresholds: 10/50/150/300/600. Bundles and 180-day validity follow `ReferralRewardDefaults.Annual`; order minima are twice each voucher's value. Five exclusive annual winners remain unchanged.
- Presets create 16 private templates (separate monthly and annual terms) without browsing the general voucher catalog. Future custom flow recommendation: create a dedicated reward template inside the bundle editor; optional existing-template lookup must be searched/paged on the server. Current catalog picker still has the existing 1000-row limit; it has not been redesigned in this change.

## Verification
- 27 backend policy/preset/activation regressions passed (includes the eight focused cases), zero failed/skipped. Covers blocked monthly recovery for both SCHEDULED and already ACTIVE records, repeated preset calls, preservation of edited drafts and published periods, private-only templates and Admin authorization.
- 32 buyer notification/cache/inbox/stream tests passed. Admin and buyer typecheck, targeted lint and web exports passed.
- Real QA API/browser: button created both drafts, existing active and scheduled policies stayed unchanged; both drafts visible under their policy type, no console errors. Mobile controls verified at 320px.
- Only the isolated QA database was changed. Hosted API checked read-only; no production setup/publication, deployment, commit or push performed. Apply the backend and both UI updates together; the earlier four migrations are still prerequisites if not yet deployed.
