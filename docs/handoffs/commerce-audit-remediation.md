# Commerce audit remediation

## Behavior
- PayOS: server worker with root payment lock and durable backoff. Active drafts retry after 30s, recent ended/paid groups after 5m, historical groups daily; wakes every 15s. HTTP runs outside transactions. Capture/allocation reuse existing verified/idempotent paths. Expiry excludes referenced QR sessions; recovery/abandon/customer cancellation verify provider facts first. On-time full payment places an expired draft only while all inventory holds remain intact. Cancelled/missing-hold drafts refund. Expired sessions that cannot be verified create one admin/customer alert and show REVIEW; inventory remains held for verification/manual investigation. A reference saved before failed link creation uses this review path too: generic provider errors do not establish absence of payment.
- COD: delivery requires the full expected amount. Mismatch creates investigation without partial collection, payment completion or inventory consumption. The existing filtered unique Shipment.OrderId index enforces one GHN creation payload per order; the creation fixture verifies that constraint and full one-time collection. Sparse legacy multiple-waybill records require admin review, never inferred partial collections. GHN remittance to platform remains separate and can arrive in batches. Historical collections stay immutable.
- Affiliate: recover available Affiliate funds, then UserWallet funds, then record debt. Separate ledger entries/notifications. Checkout and withdrawals reserve outstanding debt; payout rechecks remaining coverage.
- Points: cumulative reversal excludes bank overpayment and shipping-only refunds; no negative incremental reversal.
- GHN: update_fee and periodic delivered invoice checks; positive/negative deltas in open periods; preserve admin liability. Manual invoice mismatch creates one review alert. Unpaid/disputed invoices keep periodic checks; cleared contributions allocate immediately.
- Referral: live standings exclude disputed/invalid original orders. Revalidation holds/restores qualification or resets it for the next successful order. Approval/issuance check fresh facts. Closure drains/scopes revalidation and refuses unfinished changes. Closed snapshots and issued vouchers remain intact; unissued awards become REVIEW_REQUIRED with audit/admin alerts. Existing approval restores automatic holds only when live standings exactly match frozen results. Permanently changed closed rankings require a business correction decision; no silent reranking or revocation of spent benefits.
- Returns: unchanged carrier status does not extend transit deadlines. Overdue records escalate once and keep provider reconciliation; timeout never establishes refund/restock.

## Configuration
No new schema/dependencies. Existing environment provider conventions:
- Shipping__Ghn__DeliveredFeeRecheckHours=24 (1..168).
- Shipping__Ghn__DeliveredFeeRecheckDays=90 (1..365).
- Returns__NoProgressHours=72 (1..720).
- Returns__InTransitMaxHours=168 (1..2160).

## Verification
New tests: MarketplaceFinanceFlowTests.CommerceAuditPayOs, CommerceAuditCod, CommerceWalletRecovery, CommerceShippingAudit, CommerceReferralAudit. Disposable localhost PostgreSQL through SellerVerificationTests.WithDatabase; stub PayOS/GHN responses, no production connection.

Final verification:23/23 wallet/COD/PayOS cases passed after the last source edits; the additional regression selection passed61 cases covering invoice corrections, closed periods, referrals and returns. The obsolete multiple-waybill fixture conflicted with the existing filtered creation index; its replacement verifies that index and full single-waybill collection and passed in the final23. Full frontend TypeScript/ESLint and44 scoped tests passed (see frontend handoff).

RED tests confirmed the original faults before fixes. Expanded regression also exposed an expired historical draft without inventory holds (placement guard added) and three old reward-delivery fixtures without platform capital. Only their test funding was corrected (pagination11m,bundle1m,Diamond10m); production budget guards/assertions remain unchanged. Verification artifacts are in the workspace `.local/commerce-audit-remediation` folder. No live PayOS/GHN or authenticated browser verification was performed.

No automatic commit, migration, production backfill or deployment. Historical incorrect points/debts require separate evidence-based reconciliation; never rewrite completed ledger entries.
