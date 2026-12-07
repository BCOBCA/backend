# Public Affiliate catalog

Guests can browse, search, filter, paginate and open Affiliate product details on Collaboration. Clicking Add while signed out navigates to login without sending a mutation. Signed-in Add remains unchanged, including duplicate-click protection.

Make only GET /api/affiliate/products anonymous. Resolve optional authenticated user for personal isAdded; anonymous listings use the same approved product scope and return isAdded=false without querying selections. Keep selections, links, orders and wallet authenticated. Preserve legacy authenticated catalog behavior and existing product DTO/paging/filter contracts. No schema changes or enrollment side effects.

Plan: regression for guest browse/Add and logged-in Add; nullable owner service + anonymous GET; guest enabled product query with separate cache identity; owner/privacy and product filtering integration tests plus authorization checks; frontend checks/build and browser verification.
