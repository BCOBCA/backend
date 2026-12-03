# Shipping fee detail and legacy invoice actions

ShippingChargeDetailDto appends optional Workflow metadata (order/tracking statuses, delivery timestamp, payment evidence and active after-sales state). ShippingCaseOptionDto appends ReturnReceived. Existing endpoints and positional constructors remain compatible through defaults. No database/schema changes.

Legacy invoice truth is ShippingChargeRules.RecordedFee.ActualInvoice. ShippingDetailAsync, DecideShippingLiabilityAsync, related fault charges, customer-return deduction and refund-deduction validation use that same projection; a null legacy ActualAmount cache no longer causes successful-but-ineffective allocation or rejects otherwise valid legacy return deductions. Unconfirmed estimate references remain unconfirmed.

Tests: MarketplaceFinanceFlowTests.ShippingWorkflow covers current/legacy invoices, workflow metadata, primary and related shop-fault allocation, published customer policy, reserve/refund validation/release. Relevant existing late-COD, shipping liability, return-fee and closed-period regressions also passed. 13 latest-per-case cases across .local/finance-audit-results/shipping-admin-workflow-complete.trx and shipping-admin-workflow-legacy-return.trx; .local/shipping-workflow-verification.json records the merge honestly. No real invoice, deduction, refund or bank operation executed.

Frontend changes are in the separate admin repository; both backend metadata and admin UI should be deployed together for full context-aware controls. No deployment performed.
