# Voucher-only shipping support

2026-12-02. User rule: customer pays carrier shipping minus the actual applied shipping-voucher reduction. Platform cost equals that reduction, capped at carrier shipping. No voucher means zero platform support; partial/full vouchers split costs accordingly.

## Implementation

- Removed the unconditional `SponsorStandardShipping` override in `OrderService.ApplyVouchersAsync`, shared by preview and checkout. Actual carrier quotes always feed voucher eligibility/caps. A stale true configuration flag cannot waive shipping. Existing owned-voucher automatic selection remains; selecting no vouchers produces no shipping discount.
- Retained the legacy settings field for compatibility. Read returns effective false; enabling true is rejected. Omitted input defaults false. Normal configuration saves clear the legacy stored value.
- Migration `20261202022335_VoucherOnlyShippingSupport` changes the column default and singleton seed/config flag to false. No existing order/payment/shipping discount/charge is recalculated. Pricing ignores stale flags even before this migration runs.
- Existing `ShippingChargeRules` already allocates customer cost as shipping fee minus discount and platform cost as the remainder. Expanded report tests cover 42,900 carrier fee with 0 / 30,000 / 42,900 reductions.
- Customer app consumes backend preview/order totals and shipping discounts; no frontend code changes are required.

## Rollout

Deploy the updated backend and apply the new migration through the existing migration workflow. Refresh checkout previews after deployment; existing expected-total checks prevent an old free-shipping preview from silently creating an order with a different charge. Historical orders retain their original amounts. No deployment or live database writes were performed in this task.

## Validation

Regression tests run against isolated local PostgreSQL on port 55433, never backend environment database defaults. Before fixing, the stale-true checkout case and prohibited sponsorship/default case failed; the false-flag checkout case passed. Coverage includes no/product-only/shipping vouchers, partial/full caps, creation/payment totals, voucher usage, cancellation restoration, multi-store orders and migration rollback/reapply preserving historical order amounts.

Final results: 15 focused shipping/checkout/configuration/migration/report cases and 22 additional voucher/pricing/authorization/finance cases passed (37 total, no skips). API build completed with zero warnings/errors; tests rebuilt the final migration/model. `git diff --check` passed. Logs: `.local/voucher-only-shipping-red.log`, `.local/voucher-only-shipping-green.log`, `.local/voucher-only-shipping-regression.log`, `.local/voucher-only-shipping-migration.log`.

Local build initially hit NU1900 because NuGet vulnerability metadata was inaccessible. Restored cached dependencies with process-only `-p:NuGetAudit=false`; no repository package/audit settings changed. Validation does not claim a package vulnerability audit.
