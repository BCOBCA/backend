# Finance audit: 37 requested scenarios

This is a source-to-test map, not a claim that all 37 scenarios pass end to end. Paths below are relative to `BCOBCA.Tests/`. Domain tests use throwaway PostgreSQL databases at localhost:55433. PayOS/MoMo adapters remain disabled; gateway tests use a verified-result test adapter. No bank transfers or live carrier calls are proved by these tests.

Legend: **Mapped** = relevant automated cases exist; **Partial** = related cases exist but the complete requested sequence needs explicit verification; **Deferred** = previous user decision excludes affiliate changes.

| # | Requested scenario | Relevant test file(s) | Coverage boundary |
|---|---|---|---|
| 1 | Online paid and delivered | `MarketplaceFinanceFlowTests.OnlineLogic.cs`, `.Carrier.cs`, `.cs` | Partial: capture/delivery/protection tested separately; real adapters disabled |
| 2 | Online cancellation before shipping | `MarketplaceFinanceFlowTests.Cancellation.cs` | Mapped: carrier cancellation guard, refund obligation, late capture replay |
| 3 | Online failed delivery/return | `MarketplaceFinanceFlowTests.Carrier.cs` | Partial: complete verified refund after carrier return needs explicit sequence |
| 4 | COD delivered and remitted | `MarketplaceFinanceFlowTests.cs` | Mapped: `CodCreditsOnceBeforeRemittanceAndWithdrawalReservesAvailableBalance` |
| 5 | COD delivered, unremitted | `MarketplaceFinanceFlowTests.RemittanceIndependent.cs` | Mapped |
| 6 | Mature COD credits shop before remittance | Same | Mapped: `MatureCodCreditsShopAndAllowsWithdrawalBeforeCarrierRemittance` |
| 7 | Late remittance after shop credit | `MarketplaceFinanceFlowTests.cs`, `.RemittanceIndependent.cs` | Mapped: no second settlement credit |
| 8 | COD refused | `MarketplaceFinanceFlowTests.Carrier.cs` | Mapped: failed COD return, no invented collection |
| 9 | Online refused | `MarketplaceFinanceFlowTests.Carrier.cs` | Partial: return-to-sender and refund sequence together |
| 10 | Full return | `SellerWalletTests.cs`, `MarketplaceFinanceFlowTests.cs` | Partial: inspect complete verified manual execution/stock path |
| 11 | Partial return | `MarketplaceFinanceFlowTests.cs`, `.Rounding.cs` | Mapped: original amounts, holds, cumulative refunds |
| 12 | Partial refund without return | `MarketplaceFinanceFlowTests.Rounding.cs` | Mapped: three partial REFUND_ONLY executions |
| 13 | Full refund without return | `MarketplaceFinanceFlowTests.Transfers.cs`, `.OnlineLogic.cs` | Mapped: verified manual/gateway result paths |
| 14 | Complaint in protection window | `MarketplaceFinanceFlowTests.cs`, `.ComplaintHandoff.cs` | Mapped |
| 15 | Complaint beyond protection deadline | `MarketplaceFinanceFlowTests.cs` | Mapped: disputed money remains held |
| 16 | Complaint rejected | `MarketplaceFinanceFlowTests.cs`, `.Vouchers.cs` | Mapped: `ShopTimeoutAndComplaintNeverReleaseDisputedFunds` rejects the complaint then verifies settlement resumes |
| 17 | Shop does not respond in 24 hours | `MarketplaceFinanceFlowTests.cs` | Mapped: `ShopTimeoutAndComplaintNeverReleaseDisputedFunds` |
| 18 | Carrier lost/damaged goods | `MarketplaceFinanceFlowTests.CarrierIncidents.cs`, `.Reporting.cs` | Mapped: authenticated incident/review and separate compensation cash |
| 19 | Partial COD remittance | `MarketplaceFinanceFlowTests.cs`, `.Cod.cs` | Mapped |
| 20 | Batch COD across shipments | `MarketplaceFinanceFlowTests.Cod.cs`, `.Carrier.cs` | Partial: explicit multi-shipment bank batch confirmation sequence needed |
| 21 | Partial carrier fee payment | `MarketplaceFinanceFlowTests.CarrierPayments.cs` | Mapped: proof, independent cash, overpayment rollback |
| 22 | Shop cannot cover fees | `MarketplaceFinanceFlowTests.cs`, `.Transfers.cs` | Mapped: debt and later-debt behavior |
| 23 | Shop withdrawal before COD remittance | `MarketplaceFinanceFlowTests.RemittanceIndependent.cs` | Mapped |
| 24 | Withdrawal rejected | `MarketplaceFinanceFlowTests.cs` | Mapped: concurrent worker/withdrawal outcome cases; check exact release once |
| 25 | Shop bank transfer fails | `MarketplaceFinanceFlowTests.Transfers.cs` | Mapped: verified failure releases once; unknown retains reserve |
| 26 | Customer refund fails | `MarketplaceFinanceFlowTests.Transfers.cs`, `.OnlineLogic.cs` | Mapped: payable remains, verified retry |
| 27 | Duplicate/out-of-order GHN callback | `MarketplaceFinanceFlowTests.Carrier.cs`, `GhnLifecycleRulesTests.cs`, `GhnWebhookSecurityTests.cs` | Partial: verify all event/time permutations, not just terminal-state rules |
| 28 | Duplicate payment notification | `MarketplaceFinanceFlowTests.OnlineLogic.cs`, `.Cancellation.cs` | Mapped: verified replay and no synthetic bank receipt |
| 29 | Repeated settlement worker | `MarketplaceFinanceFlowTests.cs` | Mapped: concurrent workers cannot double credit |
| 30 | Restart before settlement | `MarketplaceFinanceFlowTests.RemittanceIndependent.cs` | Partial: fresh contexts/persisted state exist; process restart recovery not explicitly simulated |
| 31 | Complaint races with settlement | `MarketplaceFinanceFlowTests.cs`, `SellerWalletTests.cs` | Partial: explicit concurrent complaint creation vs credit must be demonstrated |
| 32 | Multi-shop order | `StoreSplitCheckoutFlowTests.cs`, `MarketplaceFinanceFlowTests.Carrier.cs` | Partial: checkout split/cancellation exists; prove shop-independent protection/refund/settlement across complete checkout |
| 33 | Vouchers/subsidies | `MarketplaceFinanceFlowTests.Vouchers.cs` | Mapped: original funding and partial/full reversal, legacy review |
| 34 | Affiliate commission | Existing affiliate tests | Deferred: preserve current workflow |
| 35 | Refund after affiliate accrual | Existing affiliate/refund tests | Deferred: do not expand affiliate business logic |
| 36 | Reports across reconciliation periods | `MarketplaceFinanceFlowTests.Reporting.cs`, `.Cod.cs`, `.ExecutionPeriods.cs` | Mapped: historical balances and cash by execution day; workflow-summary balances still require review |
| 37 | Admin/Seller/database parity | `MarketplaceFinanceFlowTests.cs`, `.AuditReporting.cs`, `.Rounding.cs` | Partial: domain projections covered; full real-API browser comparison still required |

Run evidence and current limitations belong in `docs/handoffs/marketplace-finance-audit.md`. A mapped file or passing subset must never be reported as full live financial verification.
