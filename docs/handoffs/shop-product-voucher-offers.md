# Shop product voucher offers

- Public GET `/api/vouchers/product-offers?page=1&pageSize=4` (max 12). Filters public shop FIXED/PERCENT vouchers with explicit product targets and available stock before counting/paging; excludes general/category-only, platform, private, expired, upcoming, exhausted and inactive shops.
- Public GET `/api/vouchers/{id}/products?page=1&pageSize=20` (max 50). Returns the same voucher/shop metadata and its eligible products. Stable expiry/id voucher ordering and name/id product ordering. Three preview products per voucher; product counts and pages run in SQL. Preview query count is bounded by the voucher page size.
- Price estimates use the cheapest active in-stock variant and `CommerceRules.Discount`. Below the minimum, `priceAfterVoucher` is null and `missingAmount` shows the shortfall. Checkout remains authoritative.
- Existing member voucher discovery predicate is shared without changing issuer scope behavior. Claim endpoint and schema unchanged; no migration.
- Customer All offers tab places reusable `ShopProductVoucherCard` after redemption, two columns on wide screens and one on narrow screens. Product previews scroll horizontally. View All opens `/voucher-products/[id]`.
- `Page.onEndReached` reports proximity within 240px and short content. Consumers gate requests by next-page/fetch/error state and disable cancellation of in-flight requests. Full platform vouchers and shop/product lists load automatically; featured platform vouchers stay capped at 12.
- Validation: isolated PostgreSQL API tests and issuer regression tests; frontend unit suite, TypeScript, targeted ESLint, browser preview with read-only fixtures. No live claims or production data changed.
