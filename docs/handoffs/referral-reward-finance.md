# Referral reward finance

## Annual rank / monthly Top adaptation

- Annual grants can contain a multi-template reward JSON array. History resolves it through `GrantRewards`, exposes `rewards`, authoritative `totalValue`, original `issuedAt`, and actual voucher units. A bundle with multiple templates has scalar `value=0`, summed quantity and a bundle name; each unit retains its own template face/cap. Closed annual rows expose `rankRewards`; monthly rows expose an empty rank bundle. Old object-shaped reward snapshots remain supported.
- `MarketplaceFinanceFlowTests.ReferralBundleHistory.cs` covers 2 × 20,000đ + 2 × 30,000đ, four owner-bound units, 100,000đ snapshot total, distinct grant issuance timestamp and separate actual voucher issuance finance values (no expense on issuance).

- `periodType` is returned on grant history, closed reward-history rows and finance traces. `ANNUAL_RANK` uses `YYYY`, `MONTHLY_TOP` uses `YYYY-MM`; old `LEGACY_MONTHLY` records remain intact. Expense recognition still follows original funding events.
- History uses immutable result/grant snapshots. Annual rows expose rank reward only, monthly rows Top reward only; legacy snapshot totals are preserved. Admin labels distinguish all three program kinds.
- Referral review requires the original annual qualification lineage plus `QualifiedAt` inside the closed annual/monthly range; monthly periods use their `ParentAnnualId`. Legacy referrals affect only their original legacy period, and do not carry over into annual entitlements. Restoration blockers use the same lineage and date range; legacy blockers remain FK-scoped.
- Append-only hold audits preserve original grant status/error and voucher disable metadata. Restore only workflow-owned holds; independent manual disabled/revoked/review states remain. Qualification/issuance times, snapshots and finance entries are unchanged.
- New regression source: `MarketplaceFinanceFlowTests.ReferralYearReview.cs` (cross-period blockers, original failure/manual state, history/finance period kinds). Parent owns backend migration/build/test execution. Admin typecheck and 3 finance decoder/label tests passed after adaptation.

## Existing report implementation

- Endpoint: authenticated Admin/SuperAdmin `GET /api/admin/finance/referral-rewards?from=YYYY-MM-DD&to=YYYY-MM-DD&page=1&pageSize=8&status=ALL&search=`. Uses existing finance date/page validation; event status whitelist is ALL, ISSUED, USED_SUBSIDY, REFUND_REVERSAL, EXPIRED_UNUSED.
- Implementation: `AdminFinanceService.ReferralRewards.cs`, `ReferralFinanceDtos.cs`, `AdminReferralFinanceController.cs`. No migration or new ledger. Existing AdminFinanceService registration applies.
- Scope: owned platform reward Voucher → ReferralRewardGrant → ReferralPeriod; original OrderVoucherApplication → existing platform voucher/shipping EconomicEvents. Operational VoucherUsage amounts are not accounting sources.
- Issued/expired/outstanding/held values are voucher face values or percentage caps. Expense is the actual recognized funding movement; refunds use existing immutable reversals. The report is a subset of existing voucher/shipping expense, never an additional cost.
- Goods attribution requires one matching platform merchandise source and original order-item subsidy reconciliation. Unknown imported allocations are excluded with an unallocated-funding warning. Shipping consumes cumulative existing platform cost up to the original shipping voucher discount; invoice corrections cannot multiply that cap.
- Queries restrict evidence to issuance/expiry interval, outstanding entitlements, and orders with expense movements in the requested interval. Earlier shipping movements are loaded only for those orders to establish the cumulative cap.
- Revoked vouchers do not contribute outstanding value. Review-held entitlements are displayed separately. Expense history follows immutable dates; historical unused face values are qualified by a warning because existing hold/restoration fields do not provide a complete historical state journal.
- Admin UI: `ReferralRewardFinancePanel.tsx` in existing finance overview; shared date range, event/search filters, pagination, expandable grant/voucher/order/source trace. Screen integration adds only import/render lines.
- Tests: all 3 `MarketplaceFinanceFlowTests.ReferralFinance.cs` cases passed in the parent's 71/71 PostgreSQL feature regression (`.local/referral-completion-results/completion-feature-regression.trx`), including ordinary/shop exclusions, refund reversals, mutable usage exclusion, historical basis, permissions/validation, held/revoked state, ambiguous funding, and cumulative shipping cap. Admin full test chain82/82, TypeScript and lint passed. Real HTTP/browser smoke checks verified403 for ordinary user, successful Admin report, search focus retention and expandable source trace on isolated QA database.
# Current reward-bundle handoff (2026-12-04)

UPDATE: Annual allocation was corrected after user clarification: each rank has ONE winner, each person ONE rank. Sort annual qualified counts descending / achieved-at ascending / stable ID, then assign the highest unoccupied rank whose minimum is met. Leave unreachable ranks empty. The unlimited-recipient description below is historical. See `../../../docs/specs/referral-affiliate/annual-single-winner.md`.

Annual rank is now automatic with unlimited recipients, calendar-year reset and highest-rank voucher bundles. Monthly Top50 awards exactly one voucher per eligible winner. Every awarded unit is a private voucher plus warehouse claim, and issuance adds one inbox notification per grant atomically. NotificationDto.Type is returned for routing to the warehouse. Admin monthly referral lists select annual qualification lineage within the selected month.

Full cross-repository handoff: `../../../docs/handoffs/referral-top50-annual-rewards.md`; authoritative requirements: `../../../docs/specs/referral-affiliate/reward-bundles-requirements.txt`.

Validation: 91 backend referral/Affiliate regression tests, four bundle delivery/history tests and 26 member/delivery tests after the notification contract correction passed. FE601/Admin90 tests passed. Real isolated QA confirmed Diamond+Top1 yields15 warehouse vouchers and4 inbox messages; issued-reward notification opens `/my-offers`. Production migration/deployment remain pending normal rollout. Source changes are uncommitted.
