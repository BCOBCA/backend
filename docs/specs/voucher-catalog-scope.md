# Public voucher issuer scope

- Extend `GET /api/vouchers` with optional `scope=ALL|PLATFORM|SHOP`; default ALL preserves existing clients. PLATFORM selects `StoreId == null`; SHOP selects non-null StoreId. Existing `storeId` filter remains supported. PLATFORM with storeId is a 400 conflict in query inputs; unsupported/empty scope is 400.
- Keep existing public/private reward visibility, voucher lifecycle, claim status/eligibility, stable expiry/ID order and paging. Apply scope in database query before both Count and Skip/Take; response totals/pages describe the selected scope.
- Narrow API/service optional argument; do not add voucher-specific fields to shared CatalogQuery. No schema migration or changed money processing.
- Promotions requests PLATFORM on every page, separates cache identity from prior mixed data, and removes the client-side shop filter. Shop voucher endpoint calls remain scoped by storeId. Remove the requested level-details button.
- Plan: isolated PostgreSQL paging/validation/compatibility tests; API/service filtering; frontend request/cache/tests; focused backend/frontend checks and handoff.
- Backend tests use only SellerVerificationTests.WithDatabase, explicit localhost port 55455, random temporary databases. Never load backend/.env or use the shared application database.
