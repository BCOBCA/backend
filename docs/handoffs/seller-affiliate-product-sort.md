# Seller Affiliate product sorting

- AffiliateManagementService.ProductsAsync now honors existing CatalogQuery.Sort values `name`, `price-asc`, `price-desc`; default newest enrollment order retained.
- Uses effective minimum active-variant sale/regular price, falling back to product sale/base price, matching displayed price. Orders the complete owner-scoped filtered query before Skip/Take, with product ID tie-break.
- Existing authorization, shop isolation, status/category/rate filters and response shape unchanged. No migrations.
- Focused PostgreSQL test passed: name order across pages, ascending/descending price, owner rejection. Supports seller Affiliate workspace redesign.
