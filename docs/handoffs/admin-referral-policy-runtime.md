# Admin referral policy runtime

## Contract
- Admin-only `/api/admin/referral-management/policies`: GET list, POST draft, PUT `{id}` draft update; POST `{id}/publication` or `{id}/cancellation` with `expectedRevision`.
- Draft body: periodType (MONTHLY_TOP / ANNUAL_RANK), name, effectiveFrom (UTC boundary equivalent to Vietnam midnight), configuration, announcement, optional sourcePolicyId / expectedRevision.
- Response retains activeMonthly, activeAnnual, scheduled and history. Statuses: DRAFT, SCHEDULED, ACTIVE, REPLACED, CANCELLED. Revision prevents stale writes; publication freezes voucher templates.
- Initial policy can start at current boundary; actual PublishedAt prevents retrospective eligibility. Subsequent versions require a future month/year boundary. Published periods cannot be overwritten by policy publication.

## Runtime
- Existing 30-second worker runs up to 100 bounded iterations, qualifying, activating policies, creating/publishing periods, closing periods and issuing explicitly approved grants in fresh scopes.
- Annual and monthly policies version independently. Latest published historical campaign safely bootstraps a current policy; existing campaign periods/results remain unchanged. No artificial historical qualifications, policy versions or evidence are invented.
- Missing periods catch up from policy effective date. Monthly requires its annual qualification parent; parentless months are skipped so later years continue. Existing CLOSED periods never change.
- At most 10 distinct closures are attempted per tick; a failed closure is skipped for that tick, so later closures and issuance continue. Qualification drains in batches before serializable closure; permanently subminimum candidates do not block closure.
- Policy announcements and activation notices are delivered in batches of 200, to accounts existing at the event time. Serializable existence checks prevent duplicate notifications. Failed transactions retry in new scopes.
- Existing unique annual rank placement remains: at most one winner per rank, stable count/time/user ID tie breaking. No reward for zero valid referrals.

## Eligibility and rewards
- Annual policy minimum controls lifetime qualification. QualifiedOrderAmount snapshots remaining eligible merchandise amount once, alongside original qualification time/order/annual lineage.
- Monthly policy minimum independently filters that immutable amount. Unknown historical amount is excluded only when the monthly minimum is positive. Policy-backed monthly periods also exclude qualifications before their actual PublishedAt; legacy campaign semantics remain unchanged.
- Optional TopReward.Rewards supports monthly voucher bundles while the existing required Reward remains a compatibility reference. Entry/Me/reward-history TopRewards are additive. Grants freeze every template and issue each unit through existing unique grant/unit voucher indexes. User and admin histories include policyVersion.
- Policy publication derives monthly maximum liability from voucher configuration. Template fields are authoritative; policy-backed issuance preserves their minimum spend and scope. Legacy terms remain supported.

## Database
- `20261205025848_VersionReferralPolicies`: additive ReferralPolicies, nullable period PolicyId/PolicyVersion, nullable registration evidence columns; policy version/boundary/active unique indexes and period FK.
- `20261205030902_CaptureReferralQualificationAmount`: nullable numeric(18,2) qualification evidence; no historical backfill.
- `20261205033726_CaptureUserRegistrationEvidence`: nullable original registration device/IP/platform/OS for every user, including referrers without their own referral. Existing users remain NULL; no evidence backfill. User entity properties are JsonIgnore; sensitive management reads remain restricted and audited.
- `20261205034213_IndexUserRegistrationEvidence`: filtered nonnull Users registration device/IP indexes for fraud lookups; additive index-only migration with reversible index drops. Four initial policy/evidence migrations; subsequent inline-definition and manual-approval migrations are documented in referral-manual-award-approval.md.
- Downgrades refuse to discard policy, referral/user registration or qualification evidence. Full chain and subsequent upgrade verified only on isolated PostgreSQL port 55433, database referral_policy_migration_check. No live database migrated.

## Verification
- Baseline referral regression: 45 passed before final reviewer fixes.
- Expanded policies/history/bundle/migration run: 8 passed before final amount/closure/parent-gap fixes.
- Final reviewer regression run: 20 passed (policy lifecycle plus related policy cases); isolated final two regression tests: 2 passed. Includes every final review fix. Tests live in MarketplaceFinanceFlowTests.ReferralPolicies.cs and existing referral suites.
- User registration evidence migration regression: 1 passed (old identity/date/code retained, all historical evidence NULL, new evidence protected against destructive downgrade).
- Relevant cases: stale draft writes, initial bootstrap, independent scheduling/cancellation, missed periods, frozen closed configuration, idempotent notification delivery, competing workers, voucher bundle snapshot/units, downgrade guards, below-minimum closure, publication lower bound, unknown amount, parentless year, immutable qualification snapshot and skipping failed closures.

## Operational notes
- PostgreSQL serialization/unique conflicts are expected competing-worker outcomes; the worker retries in fresh scopes. Admin conflicting updates require a reload.
- Initial monthly operation requires an annual qualification policy/period. New installations must configure policies and available voucher templates; no fake policy or statistics are created.
- Isolated PostgreSQL remains running for root browser QA; root owns stopping it after QA.

## Manual approval override
Recipient vouchers require explicit Admin/SuperAdmin approval after period closure. New grants are AWAITING_APPROVAL; the worker requires ApprovedAt and ApprovedByAccountId before issuance. See referral-manual-award-approval.md for the API, state transitions, migration and tests. Policy setup stores definitions only.
