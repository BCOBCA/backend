# Finance review alert drill-down — 3 December 2026

The overview counted all orders requiring financial review before the report cutoff. Its `SETTLEMENTS?status=FINANCE_REVIEW` drill-down instead selected seller settlement rows, excluded orders outside the selected creation period, required a settlement or delivered order and could prioritize NO_SETTLEMENT/PAID/CANCELLED over review status. This produced a positive badge and an empty popup.

`AdminFinanceService.Review.cs` owns the shared order predicate for the badge and its detail query. The existing route/status remains compatible. Review details are one row per order, include unresolved carryover, and need no seller settlement. Other settlement reports retain their existing behavior. Search, store/payment filters, pagination, authorization and export still use the shared records pipeline.

Each review row explains the missing original fee rate, voucher funding, verified COD/payment evidence, incomplete accrual, or an existing review flag without an identified reason. Its amount is the original order total, explicitly labeled in the explanation; this read-only query creates no financial transaction and does not clear review flags.

Regression: `FinancialReviewAlertAndDetailsIncludeTheSameOldOrdersWithoutRequiringSettlement` recreates six old orders (pending, absent seller order, missing fee snapshot, cancelled and zero settlement preview), proves badge/list equality, checks reason/search/pagination, excludes orders after a historical cutoff, and removes resolved flags from both views. Before the fix: badge 6, detail 0.

Verification: isolated PostgreSQL localhost:55433 and bundled .NET 10; `.local/finance-review-red.log`, `.local/finance-review-green.log`, `.local/finance-audit-results/finance-review-green.trx`. No live data edits or schema change.

Result: 11 focused tests passed, including the six-order reproduction, carryover settlements, payment evidence and export regressions. Reviewed authorization, one-row-per-order cardinality, cutoff consistency and read-only money semantics. Backend fix only; existing admin request path and payload decoder require no change.
