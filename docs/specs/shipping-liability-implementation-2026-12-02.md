# Shipping liability implementation — 2 December 2026

## Confirmed contract

The user's latest cause matrix supersedes the previous pending decisions. Successful delivery keeps customer shipping after applied vouchers; platform pays GHN directly. Customer refusal/unreachable/change of mind during delivery: platform bears actual outbound and return charges. After delivery, a valid change-of-mind return leaves original shipping unchanged; customer return liability requires a published policy and advance disclosure. Shop fault bears related actual outbound/return costs. Platform fault bears its related costs. Unknown fault stays unassigned without deductions. GHN loss/damage follows verified contractual waiver/compensation, with claimed, approved and received amounts separate.

Paying GHN is independent of final allocation. No carrier quote creates an actual return invoice. Every actual invoice, liability decision, debt recovery, payment and compensation receipt keeps its own effective date. Refunds/complaints block shop settlement. Replayed callbacks/commands cannot duplicate fees or debts. Locked accounting periods require append-only current-period adjustments rather than historical mutation.

## Incremental plan

1. Preserve the completed COD/payment/Affiliate verification checkpoint; finish its current regression before modifying those sources.
2. Add failing tests for unknown-liability carrier payment, quoted return fees, shop-fault recovery, customer disclosure and cross-period allocation.
3. Reuse ShippingCharges for charge identity/estimated quote/payment caps, ShopLedgerEntries for shop recovery/debt/offset, CarrierFeePayments for actual GHN payments and CarrierCompensation for its three states. Add only the durable event/period-lock structure that existing tables cannot represent: signed charge/allocation events with immutable dates, and explicit finance-period closure. Explain schema in the final handoff.
4. Separate actual carrier obligation from cost allocation. Carry forward existing explicit historical fees without repricing. Record invoice and allocation corrections as linked events. Unknown fees remain payable to GHN and excluded from assigned platform/shop/customer cost.
5. Enforce cause/evidence and customer-policy disclosure at API boundaries. Keep carrier payment and claims independent of customer money. Apply each finalized shop allocation through its existing serializable ledger once; negative net is debt recovered from subsequent settlement.
6. Integrate GHN replay protection, shared dispute eligibility, reporting periods and a single admin presentation for each amount category. Preserve fee revenue separately from shipping/recovery/compensation.
7. Verify COD and online, cancellation, failed delivery, full/partial returns, active disputes, compensation, concurrency, locks and cross-period totals; fresh adversarial review; update case matrix, SQL review, manual external-review bundle and handoff.

## Boundaries

### Scope clarified by the user on 3 December 2026

Refund execution remains manual by admin. This iteration verifies delivery, financial recognition, carrier obligations, shop/Affiliate eligibility and admin monitoring. A refund approval/reservation is not a payout; only the existing admin completion workflow with actual execution evidence records reimbursement. No background automatic refund or compensation disbursement is added. Compensation beneficiaries remain admin decisions per case; an advance-funding policy is not assumed or required for this monitoring scope.

Checkout estimates remain quotes after pickup or delivery until an actual invoice is recorded. The admin SHIPPING_QUOTES queue carries pending invoices across periods, exposes the quote as an estimate and posts zero actual fee. CHARGES contains actual fee records only. Admin separates period allocation totals from carried-forward COD receivable/GHN payable and carrier fee credits. These categories overlap by design and must never be summed as independent expenses.

Confirmed fault policy: shop/platform fault reimburses the entire original customer-paid shipping once, including partial merchandise returns. The liability workflow may prepare the approved obligation, but admin still executes and confirms the actual refund manually. Already-completed return-fee deductions that later become excessive are displayed as customer refund due for manual reconciliation; no extra automatic reimbursement is created.

Do not backfill production evidence, execute real refunds/transfers or deploy. Customer return-fee deduction is conditional on actual publication/disclosure evidence; no supplied published policy is assumed. Carrier contract outcomes must be recorded, never inferred from a lost/damaged status. Existing actual-fee history and closed amounts cannot be overwritten to install the new allocation model.
