# Customer payment reporting periods

**Superseded draft.** During the full audit on 2 December, the user explicitly confirmed that COD requires authenticated GHN delivery plus actual COD amount. Internal delivery alone must not contribute payments. Current requirements and implementation evidence: [full audit](marketplace-finance-audit-2026-12-02.md), [handoff](../handoffs/finance-lifecycle-2026-12-02.md). The earlier plan below records the abandoned delivery-only proposal.

Confirmed 2026-12-02: the Finance overview payment block reports the amount the customer pays, including merchandise and customer-paid shipping after applied vouchers. Online belongs to the successful payment date; COD belongs to the successful delivery date. Creation date, seven-day protection expiry, merchant settlement and bank remittance must not move this payment between periods.

Plan:
1. Add regression tests for COD created last month/delivered this month, an internally completed COD with pending payment/no collection ledger, online payment before delivery, voucher-adjusted shipping, late collection records and Vietnam month boundaries.
2. Make payment totals, daily customer-payment points and read-only drilldowns use one reporting source. A successfully delivered COD contributes its final payment amount once per order, even with multiple shipments; incomplete delivery contributes zero. Retain actual collection evidence and cash sources for carrier receivables/bank cash and all existing execution checks.
3. Update existing evidence-specific tests to distinguish delivery-based customer payment totals from collection-ledger balances. Verify focused and broader finance/report tests, API build and the named order's read-only report in both months. Update the Finance tooltip.

No payment/collection/receipt rows are written and no existing order dates are changed by this reporting correction. No schema change. Gross customer payments remain reported separately from refunds and platform revenue.
