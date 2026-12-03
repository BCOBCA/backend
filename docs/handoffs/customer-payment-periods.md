# Finance overview customer payment periods

**Historical checkpoint, superseded by the user's later clarification.** COD reporting now requires actual collection evidence. The delivery-only projection and named-order read result below describe an earlier draft, not the current implementation. The manually completed named order must not appear as paid without GHN collection evidence. See [current handoff](finance-lifecycle-2026-12-02.md) and [100-case matrix](finance-case-matrix-2026-12-02.md).

2026-12-02. Explicit user rule: customer-payment totals include final merchandise plus customer-paid shipping after vouchers. Online is recognized at `Payment.PaidAt`; COD at successful delivery, regardless of order creation, seven-day protection, merchant settlement or carrier bank-remittance dates.

`AdminFinanceService.PaymentEvents` now projects COD once per Payment/order using the latest delivery timestamp across all active shipments. All active shipments must be delivered with a timestamp; cancelled shipments are ignored. A separate collection row or a PAID flag is not required for this delivery-based customer-payment report. Late/duplicate collection evidence does not move or multiply the customer payment. Online retains successful paid/refunded-state filtering and its PaidAt timestamp; refunds remain separate from gross customer receipts.

Overview `customerPaid`, `onlinePaid` and `codCollected` now use the same event source as payment drilldowns/daily customer-payment points. Existing store/payment-method filters apply. Actual `CarrierCollections`, carrier receivable balances, bank cash, payment flags, settlement execution and all financial rows are unchanged. This read-model correction does not confirm or execute a bank transfer or change any order date.

Regression coverage: cross-month creation/delivery; pending legacy COD with no collection row; actual net shipping with zero/partial/full vouchers; late collection and protection/settlement changes; online payment before delivery and gross reporting after refund; Vietnam midnight boundaries; multiple/partial/cancelled shipments; no writes to collection/bank ledgers. Five COD cases failed before the fix; three online cases already passed.

The named test order BCA46CF54C64BAA41FCAAD1 has a deliberately backdated delivery on November 25, so its customer-payment report belongs to November. This correction does not redate it into December. Admin Finance tooltip was updated to explain these dates and the inclusion of shipping.

Verification: 20 initial date/legacy cases plus 18 additional reporting, cash, online, remittance and multi-shipment cases passed (38 total, no skips). Both API/test compilation and the read-only inspection build succeeded. Admin TypeScript/scoped ESLint passed; diff checks passed. Read-only execution of the new report against the configured database returned exactly one matching November COD row for BCA46CF54C64BAA41FCAAD1 at 137,900 and no matching December row. Original payment remains PENDING with no collection/receipt rows; those facts were not mutated.

Deploy updated backend for the changed reporting rule to appear in the running admin. No migration, deployment or commit was performed in this task. Logs: `.local/customer-payment-periods-red.log`, `.local/customer-payment-periods-green.log`, `.local/customer-payment-periods-regression.log`.
