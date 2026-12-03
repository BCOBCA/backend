# Dashboard payment eligibility

AdminDashboardService now gates completed-order GMV, daily GMV, product rankings and settlement-fee revenue through CarrierCollectionRules.EarnedPayments. Internal completion or manually setting payment flags cannot replace COD collection evidence. Operational counts/status buckets remain unchanged.

GMV remains merchandise subtotal less merchandise discounts, excluding shipping. Finance customer payments include customer-paid shipping. Existing dashboard CreatedAt period attribution and settlement CreatedAt fee attribution are preserved; this change does not claim these different metrics have identical period attribution.

No schema changes, live data writes or deployment.

Regression: MarketplaceFinanceFlowTests.DashboardConsistency.cs covers unpaid internal completion, manually paid COD without collections, then sufficient collection evidence without a bank receipt, using both the collection journal and legacy authenticated shipment-event evidence. It also verifies the existing order-created-day GMV attribution. Existing dashboard boundary test now supplies legitimate online Payment records, including refunded evidence to independently verify refund exclusion.

Validation evidence: .local/finance-audit-results/dashboard-gmv-red.trx reproduces the old 95,000 GMV overstatement; dashboard-gmv-final.trx records focused verification. The intermediate green attempt exposed a missing CreatedAt in the newly authored settlement fixture; that fixture was corrected before the final run. Fresh-context adversarial review found no implementation defect and suggested the added refund/date/legacy-evidence coverage.
