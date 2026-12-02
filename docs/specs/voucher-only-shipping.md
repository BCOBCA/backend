# Voucher-only shipping support

Confirmed 2026-12-02: customer pays the full shipping fee without an applied shipping voucher. With a voucher, platform shipping support equals the actual eligible voucher reduction, capped at the carrier fee. Customer pays the remainder. Product vouchers cannot reduce shipping. No unconditional free-shipping configuration is permitted.

Plan:
1. Reproduce unconditional support with the legacy sponsorship flag enabled; test preview, order creation, actual payment and voucher usage for no, partial and full support.
2. Remove the sponsorship override from shared preview/checkout pricing. Preserve real voucher selection/eligibility, ownership, caps, automatic selection of valid owned vouchers, stock/concurrency and idempotency checks. Keep the legacy settings field for compatibility, report it disabled and reject attempts to enable it.
3. Migrate the configuration default/seed/existing flag to false, without changing existing orders, payments, shipping charges or recorded voucher allocations. Runtime pricing must ignore even stale true flags before migration.
4. Run focused checkout/voucher/split-order/shipping-cost tests, configuration/migration tests and backend build. Document deployment/migration requirements.

Acceptance: for merchandise 95,000 and shipping 42,900, no voucher totals 137,900; a 30,000 shipping reduction totals 107,900 with customer shipping 12,900 and platform cost 30,000; full reduction totals 95,000 with platform cost 42,900. Never record the full carrier fee as platform cost when the customer paid part of it.
