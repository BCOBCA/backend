# Received referral vouchers

- New authorized GET `/api/referrals/reward-vouchers` accepts CatalogQuery + periodType (default MONTHLY_TOP). Returns PageResult<ReferralReceivedVoucherDto>, one row per voucher, issuedAt descending and voucher ID tie-break.
- Joins voucher/grant/result owner and period, requires closed period and issued grant timestamp, filters exact requested period type. Returns actual frozen month/year/rank metadata. Reuses live voucher status calculation, restricted to page voucher IDs.
- Existing reward-history and rewards contracts remain available. No migration or dependency changes.
- Verified on isolated local PostgreSQL port55439: 21-unit paging (20+1), owner isolation, monthly/annual isolation in a mixed 15-voucher warehouse, live used/expired/held/revoked states. Three focused integration tests passed.
