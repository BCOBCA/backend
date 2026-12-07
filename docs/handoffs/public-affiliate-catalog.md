# Public Affiliate catalog

- GET `/api/affiliate/products` explicitly allows anonymous access while its controller retains the Authorize default. Resolves optional authenticated user; `IAffiliateCatalogService.ProductsAsync` accepts nullable user ID.
- Guests use the existing eligible V2 product scope/paging/search/category filters. They always receive isAdded=false and never query personal selections or write data. Authenticated catalogs retain personalization and legacy behavior.
- Selections, link creation, orders and wallet remain authenticated. No schema changes.
- Verification: guest controller resolution without auth service, authorization metadata, PostgreSQL guest scope/paging/filtering/personalization/no-write regression, existing authenticated and legacy product flows; five focused tests passed. The final controller also keeps its default Authorize attribute as a safeguard for future actions.
