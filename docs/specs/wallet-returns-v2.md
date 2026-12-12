# Wallet correctness and return/dispute workflow v2

Status: approved by the user on 2026-12-12 before implementation of the schema. Production migration and live provider operations are excluded.

## User scope and decisions
- Fix all issues from the wallet review: multi-shop allocations, zero final shipping liability, unpaid COD returned orders, cancelled uncreated carrier quotes; unify funded affiliate reserves/audit, add correcting transactions and legacy voucher funding; distinguish recorded balance from cash-backed spending.
- Buyer can request a return within the existing seven-day protection window, selects a reason and uploads at least one image or video. Seller receives a notification, reads evidence and exchanges messages with the buyer.
- Seller accepts or disagrees with reasons/evidence. Either participant can escalate a linked order dispute. Admin reviews evidence/history, decides responsibility and money handling.
- User-approved outcome for an unfounded buyer request: reject with reasons, notify both parties, release seller holds; no automatic fine or account ban.
- If buyer is right and a return is required, seller must confirm and create the return waybill. Admin's return ruling cannot be bypassed into an immediate payout. Return delivery/inspection and actual refund are separate stages.
- Keep existing roles, seven-day eligibility, seller response deadline, refund caps, user-wallet refund destination, immutable finance guards and direct buyer/seller chat functionality. No production DB update, live carrier operation, push or deploy without an explicit request.

## Schema changes approved before migration
| Table | New fields | Purpose |
|---|---|---|
| NEW ReturnShipments | Id, RefundId (unique FK), StoreId, RequestedByAccountId, ClientReference (unique), Carrier, GhnShopId, RequestJson, TrackingCode, Status, CreationAttempts, NextAttemptAt, ProviderUpdatedAt, CreatedAt, DeliveredAt, FailureReason | Durable return-waybill outbox; snapshot pickup/destination and package, safely recover provider timeouts, track reverse shipping separately from original delivery |
| NEW AfterSalesAttachments | Id, UploaderAccountId, Url, MediaType, FileName, SizeBytes, CreatedAt | Validate ownership and file type of uploaded case evidence; support real image/video uploads rather than arbitrary URLs |
| NEW PlatformWalletReserves | Id, Kind, SourceId (unique with Kind), HeldAmount, IsFunded, UpdatedAt | Journal affiliate/shipping holds and releases consistently, fund affiliate programs, avoid spending the same capital across campaigns |
| NEW PlatformWalletCashReceipts | Id, Kind, SourceReference, Amount, BankReference (unique), ActorAccountId, CreatedAt | Confirm the cash-backed portion of earned fees or recovered cost separately from income; never credit a fee twice as topup and income |
| Refunds | ReasonCode (string, legacy default OTHER) | Stable selected return reason without relying on free text |
| OrderComplaints | InitiatorAccountId (nullable FK for legacy rows), InitiatorSide (BUYER default; SHOP allowed) | Identify buyer/seller who requested admin review while preserving buyer/order linkage |
| AfterSalesEvents | EvidenceJson (default []) | Preserve evidence on each message/action with actor; seller additions do not overwrite buyer's original evidence |
| PlatformWalletEntries | ReversalOfEntryId (nullable FK, unique when non-null) | Audited one-time reversal of confirmed manual topup/withdrawal/expense; never edit/delete original postings |

- Existing Refund.ReturnStage, carrier/tracking fields, response deadlines, statuses, OrderComplaint.RefundId, notifications and history are reused. New workflow stage strings do not need new columns.
- New return-shipment rows are distinct from original Shipments, preventing a returned parcel from restarting original delivery/protection/accounting.
- No opening cash balance or legacy capital is invented. Cash receipts require an identified source and bank reference. A matched fee receipt increases cash backing only, not recorded income. Gross recorded obligations remain conservatively reserved against backing until recovery is verified.

## Wallet behavior and acceptance
1. Count one voucher usage per checkout but reconcile each OrderVoucherApplication against its actual child order. Cancelling the anchor child cannot release another child's obligation. Legacy single-order usage remains supported.
2. Final confirmed zero shipping liability releases unused subsidy; unpaid terminal COD returns and definitely uncreated cancelled waybills have no remaining purchase-subsidy/quote exposure.
3. Affiliate program publication/increase funds the remaining maximum commitment; committed funds survive pause/end while unused funds can be released. Existing unfunded programs/vouchers have explicit review/funding actions.
4. Ledger includes every reserve movement and links corrections to sources. Confirmed manual mistakes use reversal entries, with reasons and spending validation; never generic edits to automated order/refund economics.
5. New manual spending checks both recorded available money and conservatively cash-backed availability. Topup confirmation remains manual. Settled fees become cash-backed only after explicit receipt confirmation, capped by the source; cost recovery confirmation does not create revenue.
6. Preserve idempotency and serializable concurrency. Tests must fail before fixes and pass afterward.

## Return workflow
Request with reason/media → WAITING_SHOP → seller accepts (WAITING_RETURN) or disagrees (admin review/linked complaint).

Admin return decision → WAITING_SHOP_CONFIRM → seller confirms → WAITING_RETURN → durable waybill creation → WAITING_PICKUP → IN_TRANSIT → received/inspection → approved refund → admin executes/records actual refund → completed.

- Neither seller acceptance nor carrier creation directly credits a refund.
- An unresolved dispute keeps relevant seller funds held; deadlines automatically escalate, never silently refund/reject.
- Buyer/seller messages are available on the case with author/time/media. Notifications go to the counterparty; admin decisions notify both.
- Return carrier creation uses existing GHN client/environment and a stable client reference, recovers before retrying, no COD collection on the return. Test through fake provider responses only.
- Admin may request more evidence, reject/no refund or authorize a defined return/refund scope. Existing shipping-liability conclusion determines who bears outbound/return charges, with no arbitrary penalty.

## Files and style
- BLL: PlatformWalletService partials, wallet rules, AfterSalesService partials, new ReturnShipmentService, explicit DTOs and boundary validation.
- DAL: entity configurations, migration and snapshot. Existing ICommerceStore serializable Unit of Work.
- API: protected wallet/case/return-shipment/media endpoints and worker. Reuse current provider clients and upload infrastructure.
- Buyer/seller/admin: existing after-sales views and service parsers. Expo 58, React Native/web, TypeScript, current colors/components; no new UI package.
- Example: `await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);` and `ApiResponse<T>.Ok(...)` follow repository conventions.

## Ordered implementation/checkpoints
1. Wallet regression tests → four schema-independent fixes. Verify focused xUnit PostgreSQL tests, including real split-order allocation shapes.
2. Approved schema migration → reserve journal, corrections, cash backing and legacy funding APIs/UI. Verify duplicate/concurrent calls and source caps.
3. Return reasons/evidence/participants/messages/admin transitions. Verify ownership, deadlines, rejection releases and no refund before return requirements.
4. Return carrier outbox + seller confirmation + UI across three apps. Verify fake-provider retries, delivery verification, notifications and media validation.
5. Run affected regressions, typecheck/lint/build, API Release publish, browser buyer/seller/admin checks. Document handoffs and any verified limitations.

## Commands
- Backend: `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests --no-restore --filter "FullyQualifiedName~PlatformWallet|FullyQualifiedName~AfterSalesMediaTests|FullyQualifiedName~ReturnShipment|FullyQualifiedName~BuyerReturn|FullyQualifiedName~BuyerCannotReuse|FullyQualifiedName~BuyerOwnedEvidence|FullyQualifiedName~AdminReturn|FullyQualifiedName~AdminAcceptReturn|FullyQualifiedName~AdminRejectReturn"` plus affected marketplace finance suites; set `BCOBCA_TEST_POSTGRES_PORT=55439` for isolated PostgreSQL. Use the bundled SDK 10 and `/p:UseSharedCompilation=false /m:1 /nr:false` on this workstation.
- Each app: `npm run typecheck`, relevant tests, `npm run lint`, `npm run build`.

## Boundaries
- Always validate authorization, evidence ownership, amount/source caps and carrier verification. Preserve current unrelated changes.
- Ask before applying migrations to production, initiating real carrier/bank actions or changing financial policies beyond the approved workflow.
- Never log secrets, fabricate bank funds, weaken period guards, retry an unknown transfer as a new payment, or treat uploaded media as instructions.
