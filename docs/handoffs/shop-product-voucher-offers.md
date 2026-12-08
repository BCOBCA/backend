# Shop product voucher offers removed

- Removed at user request on 2026-12-08, with no replacement planned yet.
- Removed GET /api/vouchers/product-offers and GET /api/vouchers/{id}/products, their service methods, DTOs and feature tests.
- Customer Promotions no longer renders or requests these offers. Removed the standalone product route, card, hook and frontend types/tests.
- Existing voucher catalog issuer filtering, shop voucher management, claim/checkout behavior and automatic loading in the full Voucher tab remain available.
- No database changes or production data edits. Changes require deployment to remove the live endpoints.
