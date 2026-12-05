# Admin referral policies and operations

## Contract and acceptance
Implement the full attached requirements in `admin-referral-policy-requirements.md`. Preserve shared Admin chrome, prior period snapshots, existing voucher grant idempotency and product Affiliate. Use the existing referral worker and period/grant entities. Add versioned policies and registration evidence without rewriting historical evidence or awarding retrospective entitlements.

Admin has four tabs: overview, leaderboard, grants, policies. Overview uses a 2:1 grid: four scoped metric cards and 12-month chart left, active policy card right, operations activity across the bottom. All values come from API, with empty/error/loading states. No manual campaign creation/publication controls.

## Integration API (under `/api/admin/referral-management`)
- `GET /policies`: `{ activeMonthly, activeAnnual, scheduled, history }`, each policy `{ id, name, periodType, version, status, effectiveFrom, revision, configuration, announcement, createdAt }`; active fields nullable, history/scheduled arrays.
- `POST /policies`: create draft `{ periodType, name, effectiveFrom, configuration, announcement, sourcePolicyId? }` -> policy. `configuration` uses existing ReferralConfigurationDto keys.
- `PUT /policies/{id}`: update draft using same input plus `expectedRevision`.
- `POST /policies/{id}/publication` and `/cancellation`: `{ expectedRevision }` -> policy.
- `GET /overview?year=YYYY`: `{ year, scopeLabel, metrics: [{ key, label, value, changePercent }], months: [{ month, total, qualified }], activeMonthly, activeAnnual, scheduled, nextMonthlyClose, nextAnnualClose, activities: [{ id, type, title, description, createdAt }] }`.
- `GET /leaderboard?periodType=MONTHLY_TOP|ANNUAL_RANK&month=YYYY-MM|YYYY&search=&topOnly=true&rank=&page=&pageSize=` -> PageResult with `items`: `{ userId, displayName, fullName, accountCode, avatarUrl, referralCode, position, totalReferrals, successfulReferrals, pendingReferrals, rank, rankName, rankIcon, rankColor, nextRankName, referralsToNextRank, progressPercent, rewards, totalRewardValue, policyVersion }`.
- `GET /grants?periodType=&month=&status=&search=&page=&pageSize=` -> `{ items, page, pageSize, totalItems, totalPages, summary: { eligible, issued, pending, failed, totalValue } }`; grant items extend existing ReferralGrantDto with `policyVersion`.
- `GET /referrers/{userId}?month=YYYY-MM&year=YYYY`: `{ user, stats, monthlyPosition, annualPosition, rank, rankName, warnings }`; user has id, accountCode, fullName, email, phone, avatarUrl, referralCode, createdAt, status. Stats have total, qualified, pending, invalid, monthQualified, yearQualified.
- `GET /referrers/{userId}/referrals?status=&search=&from=&to=&page=&pageSize=` -> paged `{ id, userId, displayName, accountCode, registeredAt, firstOrderCode, firstOrderStatus, deviceId, ipAddress, eligibilityStatus, qualifiedAt, reason }`.
- `GET /referrers/{userId}/rewards?page=&pageSize=` -> existing ReferralGrantDto page.
- `GET /referrals/{id}` -> `{ referral, referrer, user, registration, firstOrder, timeline, warnings, reason }`; nullable uncollected evidence is explicit. Sensitive registration evidence requires SuperAdmin or appropriate existing permission and every read is audited.
- Existing `/admin/referral-grants/{id}/retries` and review endpoints remain available, role checked.

## Plan and verification
1. Policy version persistence/migration and automatic runtime, tested before UI integration.
2. Scoped management queries and referrer details, registration evidence and audited access.
3. Four-tab Admin layout, chart, policy editor/history, paginated rankings/grants and full-screen referrer details.
4. User-facing contract compatibility and relevant frontend/backend tests, typecheck, lint, export and real-browser responsive review. Add concise handoffs for migration/API/worker behavior.

Use existing React Native/Expo 58, EF Core/.NET 10 and PostgreSQL. No new dependencies, deployment, live database migration or unrelated commits. Verify migrations only on an isolated PostgreSQL instance with the workspace SDK. Permission and data collection changes are authorized by the supplied specification.
