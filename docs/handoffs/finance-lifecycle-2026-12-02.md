# Finance lifecycle audit — 2 December 2026

Status: in progress. This is not a declaration that the complete lifecycle is correct.

## Confirmed scope and policy

The [new request](../specs/marketplace-finance-audit-2026-12-02.md) supersedes the earlier 37-case audit and earlier Affiliate deferral. User confirmed: COD needs authenticated GHN delivery and actual COD amount; an internal delivered status is insufficient. User subsequently approved proportional fee reversal only after successful refund, original Affiliate rate at placement, waiting during 168 valid hours, automatic available credit, proportional clawback/debt after withdrawal. The latest message explicitly requires visible waiting funds. Shipping liability still needs the requested cause-by-cause table; remaining choices are in the [decision register](../specs/finance-policy-decisions-2026-12-02.md). Manual external review is the user's selected review step; no result from that external review has been received.

## Independent state machines

```mermaid
flowchart LR
    O[Order: pending → confirmed → shipping → completed / cancelled / returned]
    S[Shipment: ready → pickup → transit → delivered / failed / returned / incident]
    P[Payment: pending → paid → partially refunded → refunded]
    R[Refund: requested → review / awaiting return → approved → processing → completed]
    U[External outcome: unknown / proven failed / proven succeeded]
    W[Settlement: pending → protection / dispute hold → wallet credit]
    C[Bank: receivable / payable → verified receipt / payment]
    S -->|Authenticated delivered + actual COD amount| P
    P -->|Paid and eligible delivered| W
    R -->|Unresolved obligation| W
    R --> U
    U -->|Success evidence only| C
    W -->|Separate withdrawal after wallet release| U
```

Wallet release occurs after 168 hours and eligibility checks, independent of GHN remittance. A later withdrawal has its own execution state. Failed and unknown executions retain obligations; unknown results must be queried/reconciled before any retry. Cancellation never implies refund completion. A return never deletes the initial capture or collection.

## Event ownership and financial impact

Symbols: P = customer final cash obligation (goods + customer-paid shipping after vouchers); G = merchandise after shop voucher, before platform subsidy; F = original platform fee; V = platform merchandise subsidy; H = actual GHN fee; D = platform-funded shipping portion; A = eligible Affiliate commission; R = eligible customer refund; N = G − F. Each amount is allocated to its original child order/lines once.

| Event | Holder / debtor → beneficiary | Payment KPI | Platform economics | Shop entitlement | Actual platform cash | Event time / closing evidence |
|---|---|---|---|---|---|---|
| Order placed, unpaid | Customer retains funds | 0 | 0, except independently incurred fee | 0 | 0 | No payment event; reservation alone is not money |
| Online captured | Gateway holds P for platform/customer settlement | +P online | No earned sale before delivery | Not yet available | 0 until platform account actually credited | Verified capture PaidAt; stable provider event/transaction ID |
| COD internal status edit | No proven holder change | 0 | No proof of earned paid sale | No fabricated accrual | 0 | Internal edit is not collection evidence |
| GHN verified collection | GHN owes P to platform | +actual collected COD | F/V only when paid delivery is eligible | Pending N under protection | 0 | Immutable collection CollectedAt and shipment/source identity |
| Eligible paid delivery | Shop earns G; platform earns F and funds V | No repeated capture | +F revenue; +V expense; eligible A separately | Pending N | 0 | Original delivery/eligibility timestamp and original fee snapshot |
| Shipping obligation | Platform owes GHN H unless carrier absorbs it; recoveries depend on payer | No customer payment inferred | +D only for platform portion | Only explicit shop-funded liability | 0 | Actual obligation date; estimated quote alone is not an invoice |
| 168-hour wallet settlement | Platform owes shop released N | 0 | 0 additional fee/subsidy | Pending −N; available +N, adjusted for holds/debt | 0 | Verified delivery +168h, no unresolved blocking case; unique settlement reference |
| Withdrawal requested/approved | Platform retains funds with shop claim reserved | 0 | 0 | Available → reserved | 0 | Stable withdrawal key and atomic reservation |
| Withdrawal bank success | Shop receives actual verified payout | 0 | Not an operating expense | Reserved released and entitlement paid once | Out actual transferred cash | Actual execution timestamp and proven bank transaction |
| GHN remits gross COD | GHN → platform | 0 again | 0 additional revenue | 0 additional credit | In actual gross bank receipt | Actual ReceivedAt, proof/reference, allocated across collections once |
| Platform pays GHN | Platform → GHN | 0 | No second shipping expense | No second shop debit | Out actual verified fee payment | Actual execution date, exact fee allocations |
| Refund requested | Current holder retains funds pending decision | Original gross preserved | No premature reversal | Hold related entitlement | 0 | Case ID, original line quantities/allocations, applicable protection policy |
| Refund approved/eligible | Refund obligation owed to customer | Original gross preserved | Adjustment timing and reversal eligibility require confirmed policy | Related entitlement/recovery to be determined | 0 until execution | Decision and original financial links; approval is not cash |
| Refund bank success | Platform → customer R | Original gross preserved; successful refunds +R separately | Separate original-linked fee/subsidy/Affiliate adjustments according to policy | Debit entitlement/debt only once | Out proven account debit | Actual refund execution time; original refund and transfer IDs |
| Provider-held refund | Gateway-held proceeds → customer R | Original gross preserved; successful refunds +R | Gateway receivable reduced; no invented bank debit | No unearned shop credit | 0 absent actual platform account debit | Verified provider refund, separately reconciled gateway balance |
| Internal debt offset | Platform reduces shop debt against entitlement | 0 | Neither new revenue nor expense | Debt and available entitlement offset | 0 | Immutable offset reference |
| Direct debt repayment | Debtor → platform | 0 customer-order payment | Recovery is not new sale revenue | Outstanding debt reduced | In verified repayment | Actual receipt evidence |

## Formula and period contract

- Customer gross = online captured in period + COD actually collected in period. Successful refunds do not rewrite this gross.
- Customer net = customer gross − successful customer refunds occurring in the selected period. This is a period movement measure, not an assertion that all refunds relate to captures in that same period.
- Platform fee net = positive earned original fee events + negative eligible refund adjustments, each in its own event period.
- Recorded platform cost = platform merchandise voucher cost + platform shipping cost + eligible Affiliate cost, including their separate reversals. Gateway fees and other operating expenses cannot be silently presumed zero when unsupported.
- Operating result = fee net − recorded costs. This is management reporting, not statutory taxable profit.
- GHN receivable closing = opening receivable + actual collections − verified gross remittances ± linked corrections.
- GHN payable closing = opening payable + actual fee obligations − actual fee payments ± linked corrections. New workflows do not net COD against shipping.
- Shop pending/available/reserved/debt are balances as of the cutoff. They must not be reconstructed using only orders created in that month.
- Cash incoming/outgoing use actual platform-account movement timestamps. Internal settlement, approvals, reservations and offsets are excluded.
- Period boundaries use Vietnam UTC+7. End date is exclusive at the next Vietnam midnight. A successful delivery on the last day stays in its earned period even when the 168-hour settlement falls in the next month/year.

## Known unsupported or policy-dependent areas

1. Actual PayOS/MoMo adapters are disabled. Fake-gateway tests prove domain guards only; they do not prove production settlement, chargeback or provider-bank reconciliation.
2. Gateway remittance, retained gateway fees and provider-funded refunds need a verified account/source contract. Never infer bank cash from capture or refund status.
3. Exchanges, exchange price differences, partial cancellation after capture and one gateway charge spanning multiple child payments require explicit supported workflows; related split-order tests alone are not proof. Explicit month closure/posting guards and linked shipping corrections exist; a general open-period adjustment workflow for late refund/provider/bank cash results remains unsupported.
4. COD collection reversal/correction needs immutable signed adjustment evidence; silently editing shipment collected totals is insufficient.
5. Cause-based shipping responsibility, full original shipping reimbursement on shop/platform fault, admin-selected compensation beneficiaries and preserving closed periods are approved. Refund execution stays manual by admin. Published customer return-fee disclosure and carrier contract evidence still require real documents per case. Partial-dispute release, exchanges and voucher restoration remain policy gaps; this audit does not invent them.
6. New Affiliate placements freeze original per-line rate, capped amount and rank identity, including reservations for unaccrued orders. Legacy missing source/snapshot evidence is logged for review; verified evidence can later restore net commission after partial refunds without repeating shop/reward accrual.
7. The named order BCA46CF54C64BAA41FCAAD1 was manually completed/backdated at the user's earlier request while authenticated GHN still indicated ready-to-pick. That internal state is not actual COD evidence. Do not repair it by inventing payment, collection or bank receipts.

## Historical review and deployment boundaries

No live financial data is rewritten by this audit. Legacy paid/delivered records without collected-amount evidence need review against GHN statements. Undated collected totals need a real collection date, not order CreatedAt. Provider refund records need account-source evidence. Preexisting fee reports based on wallet settlement require a reviewed historical comparison before deployment. Existing financial transactions must remain linked and immutable.

No new tax treatment is asserted. The responsible accountant must confirm recognition policy, period closure/reopening, gross-versus-net presentation, voucher treatment, shipping invoices, gateway fees, withholding and Affiliate obligations.

## Voucher funding provenance and deployment review

New checkout records immutable `ORIGINAL_FUNDING_CAPTURED` evidence in the existing `AuditLogs` table, including original fee and per-line funding amounts. Documentary legacy correction records the existing `AfterSalesEvents.LEGACY_VOUCHER_FUNDING_REVIEW`; neither action creates bank cash or wallet credit.

The existing legacy migration marked unknown discounted funding with `FinanceReviewRequired`. Unflagged pre-marker checkout allocations keep their existing meaning and cannot be repriced. Unknown, uncredited flagged funding is excluded from recognized fee/subsidy and pending shop earnings until verified. An unrelated incomplete-accrual, COD-evidence or duplicate-capture audit never establishes who funded a voucher.

Pre-marker records carrying both a funding hold and an operational review are ambiguous: they may be legacy unknown funding or modern known checkout funding. The funding endpoint returns `AMBIGUOUS_FUNDING_PROVENANCE`, retains the hold and refuses to reprice either. The read-only review script lists candidates; documentary classification and a separately reviewed correction are required before deployment/release of affected historical records. No automated backfill or fabricated original proof was performed. Settled/paid settlements and completed refunds retain closed history.

## Schema and runtime scope

Migration `20261202055547_AffiliatePlacementSnapshots` adds four nullable columns to `OrderItems`: original Affiliate rate, amount, rank ID and rank name, plus a validity constraint. Its rollback/reapply was tested against a disposable database containing an existing wallet/commission. Funding provenance uses existing audit/event tables.

Migration `20261203013741_ShippingLiabilityAndCustomerRefunds` adds `ShippingChargeEvents` (append-only invoice/allocation/deduction history) and `ClosedFinancePeriods` (explicit month locks), plus `Refunds.ShippingDeductionAmount` and `Refunds.ShippingRefundAmount`, associated constraints and indexes. Existing ShippingCharges, ShopLedgerEntries, CarrierFeePayments and compensation records remain in use. No tables are dropped and no historical wallet/COD proof is fabricated. This migration has not been applied to production.

Scope clarification, 3 December: admin executes refunds manually. Approval or a reserved return-fee deduction does not count as cash paid. Existing completion/evidence guards remain; no automatic refund or compensation payout is added. Admin monitoring now separates actual invoices, pending invoice quotes, cost allocation, carrier payable, COD receivable and carrier fee credits. Full original customer shipping for shop/platform fault is reserved once even for partial returns. A later excessive completed return-fee withholding remains a visible manual reconciliation obligation.

GHN card follows the user's three groups: **COD collection**, **service/shipping fee**, and **outstanding debt**. Debt is split into COD GHN owes the platform and service fees the platform owes GHN. Each has separate opening/current totals; no netting. `COD_DEBTS` lists only collection receivables, `CARRIER_FEES` shows remaining unpaid fee (original invoice/paid amounts available separately), while `CHARGES` lists dated signed movements that match period fees, including corrections to prior-period invoices. `SHIPPING_QUOTES` carries pending invoices across periods and shows estimate separately from zero recorded actual fee. Assigning responsibility alone cannot turn a quote into an actual invoice.

Verification checkpoint, 3 December: complete backend run 543 cases (541 passed, two old expectations corrected to confirmed shop-fault/full-goods-refund behavior); focused corrections 9/9; final shipping regression 54/54. Latest result per case is 543/543, not a claim of one pristine full run. Admin 65/65, TypeScript/scoped ESLint/web export passed. Desktop/mobile synthetic browser checks passed without overflow or console errors. All migrations plus read-only history queries passed against a newly created/disposed localhost:55433 database. No production migration, money execution, commit or deployment. Full 100-scenario evidence remains 10 PASS_DOMAIN, 76 PARTIAL, 14 UNSUPPORTED; manual refund scope does not resolve those broader gaps.

Affiliate waiting funds are distinct from available/withdrawable funds. Rate and capped amount are captured at placement. After verified delivery plus 168 hours, release requires verified payment, no unresolved blocking case, valid account/profile and complete delivery evidence. Release is automatic and independent of shop settlement/GHN bank remittance; refunds reverse corresponding pending/available commission and record debt when already withdrawn. New earned commission offsets outstanding recovery debt before becoming withdrawable.
