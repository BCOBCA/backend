# Wallet and returns v2

## Approved scope
Specification: `docs/specs/wallet-returns-v2.md`. User approved the schema and rejection policy on 2026-12-12. No production migration, deployment, live carrier creation or bank transfer was performed.

## Schema
Migration `WalletReturnsV2` creates ReturnShipments, AfterSalesAttachments, PlatformWalletReserves and PlatformWalletCashReceipts. It adds Refund.ReasonCode, OrderComplaint.InitiatorAccountId/InitiatorSide, AfterSalesEvent.EvidenceJson and PlatformWalletEntry.ReversalOfEntryId. Existing rows receive compatible defaults. Foreign keys restrict deletion; source/reference indexes prevent duplicate funding, receipt, correction and waybill records.

## Wallet
- Voucher reconciliation follows actual child-order allocations while counting usage once per checkout. Cancelled anchors cannot release another child's exposure. Final zero shipping invoices, unpaid returned COD and definitely uncreated cancelled shipments release the appropriate exposure.
- Shipping and funded affiliate reserve movements have immutable wallet entries. Affiliate publication/increases require cash-backed funding; pause/end retains committed money. Existing unfunded programs cannot supply new platform sponsorship until funded.
- Admin can review/fund legacy vouchers/programs, confirm capped fee/cost-recovery cash receipts and reverse confirmed manual cash entries once. Automated order economics cannot be edited with this correction API. Reporting nets manual corrections in the posting period.
- Book balance is separate from cash-backed availability. Confirmed topups/manual movements plus verified receipts, less gross costs and fee reversals, conservatively determine spending capacity. Receipts do not create duplicate book income. Bank references cannot be reused across manual confirmations and receipts.
- New endpoints below `/api/admin/platform-wallet`: `funding/{kind}/{id}`, `cash-receipts`, `entries/{id}/reverse`. Overview adds CashAvailable and Funding; history includes CASH_RECEIPT and REVERSAL.

## Returns and disputes
- Buyer request requires a supported ReasonCode and at least one owned uploaded image/video. Existing seven-day eligibility, quantity/refund caps, COD verification and idempotency remain enforced.
- Upload: authenticated `POST /api/after-sales/attachments`, JPEG/PNG/WebP up to 5 MiB or MP4/WebM up to 25 MiB. Validate content signatures/MIME and provider HTTPS/resource type/format. Store owner metadata only after provider success. New case proof cannot reuse another actor's files or arbitrary URLs.
- Evidence belongs to each actor/event. A message no longer overwrites the buyer's original proof. Buyer/seller notifications accompany decisions, messages, inspections and escalation. Admin receives disputed/overdue case notifications.
- Seller can accept/disagree, exchange messages and open a linked complaint. Complaint details include linked return evidence/history and identify the initiating side.
- Admin ACCEPT_RETURN requires WAITING_SHOP_CONFIRM, then seller confirms WAITING_RETURN and requests a return waybill. An existing return ruling cannot be bypassed into immediate refund before receiving the return. Rejection releases RETURN_HOLD, resolves linked open complaints and notifies both parties without account penalties.
- Seller endpoints: `POST returns/{id}/confirm`, `POST returns/{id}/complaints`, `POST returns/{id}/shipment` under `/api/seller/stores/{storeId}`. Existing decision/inspection/message endpoints remain.
- Reverse waybill snapshots reverse the original pickup/delivery addresses; a complete registered active shop return/pickup branch can fill a missing original destination. Carrier creation uses a durable lease and stable RF client code, reconciles unknown results before retrying and sets COD=0. Buyer cannot supply arbitrary tracking codes.
- Verified reverse delivery enables inspection, while original order/shipment delivery and the protection clock remain unchanged. Actual refund execution remains a separate admin finance operation into USER_WALLET. Overdue shop stages escalate without silently paying or rejecting.
- Reverse delivery fees are fetched separately and recorded once as CUSTOMER_RETURN with UNASSIGNED liability against the original order. Existing shipping conclusion/reconciliation processing determines who bears the real charge. No estimated fee is treated as a final invoice.

## Operations and boundaries
- Apply the migration before starting the new API/workers. Migration was exercised only in disposable PostgreSQL databases on local port 55439 and the synthetic preview DB.
- Return processing follows existing `Shipping:Ghn:FulfillmentEnabled`; fee/delivery retries run in CommerceDeliveryWorker. Existing GHN client still uses its configured test/staging environment. A real carrier/storage integration has not been exercised.
- Legacy orders without trustworthy buyer address/package snapshots cannot invent them; the API asks for verification. The seller must maintain a complete registered receiving branch when the original shop address snapshot is missing.
- Backend changes cover the approved wallet/return workflow, migration and regression tests. Existing system-error and compact admin layout changes in the separate client repositories were preserved.

## Validation
- Red-to-green: six wallet allocation/shipping/COD regressions.
- Focused PostgreSQL tests cover funding/cash backing/correction caps, return proof ownership, bilateral disputes, admin transitions/release notifications, fake-provider timeout recovery and reverse fee idempotency.
- All three clients passed TypeScript and built web bundles. Buyer: 740 existing tests; seller: 337 existing tests. Admin existing suites and wallet tests passed.
- Browser: synthetic admin login, wallet balances/legacy funding controls, manual correction form and corrected book/cash/reporting values. No browser claim is made for a live buyer/seller/provider round trip.
- Final PostgreSQL/media verification: **98 distinct cases passed** (87 focused wallet/returns/media/affected finance cases plus 11 original wallet flow/rule cases). Three legacy fixture expectations were corrected to reflect complaint auto-resolution and explicit historical ORIGINAL refund destinations; their reruns and the new tracked-budget regression passed. The final return-stage/fee query guard and carrier tests passed on the latest build. Full repository backend suite was not run.
- Latest API Release publish succeeded. Final web exports succeeded for buyer, seller and admin; TypeScript and lint passed for all three clients. `git diff --check` passed in all four repositories.
- Browser verified 1440px desktop and 320px mobile wallet; document/body width stayed 320px without horizontal overflow. A synthetic 100,000 VND topup reversal changed book/cash availability and net topups by exactly 100,000 VND.
- Releasing a dispute hold preserves the order's independent original protection period; it does not grant an early withdrawal before normal settlement eligibility.
