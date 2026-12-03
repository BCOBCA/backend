# Verified completed-order dashboard GMV

The dashboard currently counts completed orders whose payment is merely not refunded, including internally completed/unpaid COD. Financial reporting requires real payment evidence. Require CarrierCollectionRules.EarnedPayments for dashboard GMV, daily merchandise values, top-product sales and platform-fee rows. Keep existing dashboard period attribution and merchandise-only GMV formula; customer payment additionally includes customer-paid shipping and is a different metric.

Plan: reproduce internal completion without COD evidence; add the shared paid-order predicate at the dashboard query boundary; update legitimate historical test fixtures with Payment/PaidAt evidence; verify focused dashboard/payment tests and review. No schema, live-data repair or manufactured collection records. Operational order counts/statuses remain counts of persisted order state.

Run isolated PostgreSQL tests via bundled .tools/dotnet with ConnectionStrings__Default explicitly pointed at disposable localhost:55433 databases. Test DashboardExcludesInternallyCompletedCodUntilAuthenticatedPaymentEvidence and AdminDashboardTests, then related finance periods.
