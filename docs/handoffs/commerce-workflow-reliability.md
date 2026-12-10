# Commerce workflow reliability — 2026-12-10

Scope: the first three findings from the commerce audit. No referral verification policy or GHN environment change.

## Durable GHN creation

- `GhnFulfillmentService.Creation.cs` commits `CreationAttempts` and a two-minute `NextAttemptAt` lease before calling GHN. The attempt number is the ownership generation; stale workers cannot finalize a newer attempt.
- Requests retain the order's stable `client_order_code`. A retry first uses authenticated `detail-by-client-code`, checking shop and client code. Only GHN's explicit HTTP 400 “Đơn hàng không tồn tại” permits another create call. Permission/transport/malformed responses retain the pending attempt.
- Existing cancellation checks now see the durable attempt even after interruption, preventing local cancellation while the external result is unknown. Recovered tracking codes use the existing cancellation and carrier-status workflows.
- Recovered advanced statuses remain `PENDING` until the callback workflow succeeds, so failures can retry. This requires `Shipping:Ghn:FulfillmentEnabled`, as before. No new schema is needed.
- Previously cancelled orders whose tracking code was already lost cannot be inferred from local data; investigate such historical incidents against GHN rather than automatically changing their financial history.

## Late verified COD

- Authenticated incremental collections use the immutable `CarrierCodCollections` journal. A collection whose provider date belongs to a closed finance month or closed carrier month posts in the current open month.
- `LATE_COD_POSTED` audit entries link the collection ID to provider time, posting time, tracking code and amount. Delivery timestamps remain unchanged.
- `FinancePeriodGuard` permits only an increasing shipment COD cache that exactly matches persisted plus newly appended collections, with carrier/order/delivery timestamps unchanged. Historical edits remain rejected.
- New seller settlements may use the first immutable COD threshold crossing as their earning date. Existing settlement rewrites remain blocked by their original delivery month. Admin fee/payment projections already use verified collection eligibility.
- This records customer payment held by GHN; it does not create a bank remittance or platform cash receipt.

## Unaccrued sponsorship on returned COD

- The existing protection worker also closes commitments for `RETURNED` orders with a returned shipment, pending COD payment, no payment date and no commission for the line.
- Paid returns continue through refunds; delivery failures/in-transit returns retain commitments.
- Remaining release equals the frozen platform sponsorship less prior `RELEASE` entries. The existing unique `CANCEL_RELEASE` marker is shared by both terminal paths, preventing another release after retries/status changes. Sponsor totals and the marker commit in one serializable transaction.
- Eligible old returned orders are picked up by the same worker; no data migration is required.

## Verification

- PostgreSQL 18 at `127.0.0.1:55433`, temporary databases, explicit local connection override; all GHN HTTP responses mocked. No hosted database or real carrier calls used for this implementation.
- Initial three regression cases reproduced the original failures; the first repaired run passed all three.
- `workflow-regression.trx`: 119/119 passed, covering GHN APIs/webhooks, delivery/COD, monthly closing, seller reads and concurrent sponsorship funding.
- `workflow-final.trx`: 26/26 passed, including recovered picked/delivered shipments, stale lease ownership, period locks and carrier cancellation guards.
- The existing online-creation fixture now clears its tracking code when representing an uncreated pending shipment; an existing tracking code intentionally triggers recovery instead of another create.
- `workflow-completion-retry.trx`: 19/19 passed on the final sources, covering legacy partial COD, paid-return exclusion, concurrent budget release, partial refunds and atomic affiliate/shop settlement. Runs overlap; these counts are not a unique-test total.
- Review: creation commits precede external effects; cancellation remains blocked for unknown outcomes; closed-period exceptions require immutable journal backing; existing financial mutations remain rejected. `git diff --check` passed.
- No migrations or deployment included in this change.
