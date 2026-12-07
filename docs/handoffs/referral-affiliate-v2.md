# Monthly referrals and product Affiliate V2

## Behavior

- Monthly referrals use Vietnam calendar boundaries and qualify once per
  referred account after valid payment/delivery, seven-day protection,
  order-value conditions and resolved reviews. Cancelled/full-return orders
  do not consume qualification. Pending referrals survive month rollover.
- Published periods freeze five rank definitions, Top ranges and voucher
  terms. The highest eligible rank reward and one Top reward can stack.
  Participation capacity and worst-case reward liability guard publication.
- Results, grants and issued voucher units have unique keys. Issuance is
  transactional with bounded retries; vouchers are private to their owner.
  Closed results stay immutable when a referral needs review or restoration.
- Product Affiliate rates come from shop enrollment (maximum15%) and one
  eligible platform sponsorship (maximum10%), independently of referral rank.
  Tracking uses opaque sessions and last valid click per product.
- OrderItem snapshots freeze beneficiary, source, policy and both funding
  shares. Sponsorship reservations and shop/Affiliate settlement share the
  existing transaction/ledger infrastructure. Refunds reverse each funding
  source; shop funding is excluded from platform marketing expense.
- COD collection evidence remains separate from actual platform cash.
  Online checkout integration was explicitly excluded from this delivery.

## Migrations and activation

Apply both migrations through the normal deployment process after backup:

- `20261204022743_SeparateReferralAndProductAffiliate`
- `20261204030736_BalanceAffiliateRefundAllocations`

Historical balances and snapshots are not recalculated. New columns default
to legacy-safe values. Do not downgrade after V2 financial activity exists.

The product Affiliate program is open by default when `Affiliate__V2__EffectiveAt`
is absent/empty. Existing explicit UTC cutover schedules remain supported for
legacy deployments; they are not required for normal operation. Optional
`Affiliate__V2__AttributionDays` defaults to7 (valid range1..90).
New clients request `program=v2`; an explicitly scheduled future cutover still
keeps the new offers/links closed until that time.
Default-open regression: 12 focused tests passed on isolated PostgreSQL port55439,
including catalog/selections/link creation/tracking without activation settings,
product enrollment rules, commission arithmetic, and explicit legacy flow.
Keep `App__PublicUrl` aligned with the actual frontend domain/deep link.
Shops must confirm V2 enrollment/rates; legacy caps are not shop commitments.
Admin must configure and publish real referral rewards/budgets and sponsors.

## API boundaries

- `/api/referrals/*`: program, leaderboard, participation, invitation,
  personal progress, referral history and reward history.
- `/api/admin/referral-periods/*`: draft configuration, publication,
  closure, results and grants; referral reviews/grant retries are audited.
- `/api/affiliate/*`: product discovery, selections, links/tracking,
  per-item orders and existing monetary wallet/history endpoints.
- `/api/seller/affiliate/*`: owned products, enrollment/bulk, summary/orders.
- `/api/admin/affiliate/*`: products/stores, suspension, target pickers,
  sponsorship configuration and financial summaries.

## Verification and limits

.NET10 build passed. A full627-case run passed626 cases; its historical
schema-fixture failure was fixed and verified in the38/38 regression rerun.
The final policy/wallet checks passed10/10. Across the full run and corrected
reruns,628 distinct cases have passing results, with no unresolved failures.
This is combined evidence, not a claim that the earlier full run was green.

PostgreSQL checks covered migration roundtrips, monthly boundaries/ties,
reward stacking/privacy/idempotency, funding concurrency, immutable rates,
COD, settlement/refunds/recovery and SQL filtering/pagination.
Tests used an isolated local cluster; no operational database was migrated.
Set both `ConnectionStrings__Default` and `BCOBCA_TEST_POSTGRES_PORT` to an
isolated local PostgreSQL instance before running integration tests.

Rare partially refunded orders missing original accrual evidence retain the
existing `INCOMPLETE_ACCRUAL` review guard: original membership-point policy
must not be invented. Spent referral vouchers flagged after month close need
an audited adjustment decision, not automatic Affiliate-wallet deductions.
