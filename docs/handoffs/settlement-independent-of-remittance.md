# Settlement independent of carrier remittance

## Current business rule
- Delivery completes the order immediately. After 168 hours from verified delivery, confirmed customer payment and no active return/complaint permit automatic shop wallet credit. Existing financial-data review and missing-store safeguards remain.
- PlatformReceipt and GHN remittance are NOT settlement prerequisites. Neither partial nor missing carrier remittance blocks available shop balance or withdrawal from that balance. Carrier COD receivable and fee payable accounting remain independent.
- Customer payment is still required: PAID/PARTIALLY_REFUNDED refers to payment by the customer, including COD paid to GHN. Do not manufacture receipt records or change customer-payment status to release a wallet.
- The existing MarketplaceProtectionWorker processes eligible pending orders every 30 seconds, at most 100 iterations per cycle. Deploy/restart with updated backend for existing mature pending settlements to be picked up; do not manually insert duplicate credits.

## Implementation/API
- MarketplaceLedgerService.Settlement removes ReceivedOrderIds from eligibility. Existing transactional settlement timestamps and unique settlement ledger reference protect against duplicate credits, including after late remittance.
- Admin settlement rows: READY_TO_SETTLE (eligible, awaiting worker), PROTECTION, WAITING_PAYMENT (customer payment not confirmed), RETURN_HOLD, FINANCE_REVIEW and SETTLED. No new WAITING_FUNDS settlement rows.
- Seller wallet pending rows remain PENDING until worker credit; available credit comes from ShopLedgerEntry. WaitingFundsBalance remains zero in the API for compatibility; old WAITING_FUNDS filters return no new rows.
- Admin/seller explanatory text and controls no longer tie available wallet money to GHN bank transfers. Actual COD receipts and fee payment proof workflows are unchanged.

## Verification/deployment
- PostgreSQL finance + wallet regression run: 37 passed; the one outdated remittance-gate assertion was updated and its targeted rerun passed (38 cases covered).
- New regressions cover credit and withdrawal before any receipt, outstanding COD preservation, partial/full later remittance without duplicate credit, protection and unresolved complaints, and eligible/held admin statuses. Both COD and ONLINE payment fixtures cover maturity independently of platform receipts.
- Admin: typecheck, scoped ESLint, 7 finance tests. Seller: typecheck, scoped ESLint, 3 wallet tests.
- Isolated real-browser checks passed for admin statuses/filter, separate outstanding GHN COD, seller available wallet/policy and 390 px layout; fixture data only.
- No schema migration is needed; no shared data was mutated and no deployment was performed for this change.
