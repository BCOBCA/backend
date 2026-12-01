# Admin finance workspace

Date: 2026-12-01. Requirements: `../specs/admin-finance-redesign-brief.md`; decisions: `../specs/admin-finance-redesign-plan.md`.

## Scope and findings

- Nine admin finance destinations; only the finance sidebar group changes. Existing operational services remain authoritative. Admin/SuperAdmin handle finance; user explicitly declined an Accountant role.
- Removed manual confirmation of online customer receipts earlier in commit `33682f1`. Retain shared PlatformReceipt records for COD and historical bank evidence. No table can be dropped safely for this removal.
- Removed the shipping-fee confirmation dependency. Checkout estimates become payable on pickup/delivery; explicit additional fees become effective immediately. Bank payout still requires evidence and cannot exceed outstanding fees.
- Fixed customer-paid totals that previously included legacy COD PAID flags without carrier collection evidence. Such gaps remain visible separately.
- Fixed platform shipping costs: bank payer PLATFORM does not imply the platform bears the entire checkout fee. Customer shipping contribution comes from immutable order amounts. Additional return/surcharge fees require an explicit responsibility selection.
- Fixed actionable queues hiding pending items from earlier periods. Pending settlements and active withdrawal/refund queues include carryover through the selected end date. Ordinary activity lists retain the selected period.
- Added classified transaction events, daily economic series, actionable alerts, shop portfolio/detail, refund allocation detail and ten report types with actual XLSX export.

## Database and configuration

No new tables, columns, migrations or packages. Reuse Payment, CarrierCodCollection, PlatformReceipt, ShippingCharge, CarrierFeePayment, CarrierChargeAllocation, SellerSettlement, SettlementRefundAllocation, ShopLedgerEntry, ShopWithdrawal, Refund and affiliate ledger entities.

Configuration components FinanceSettings, FinanceSettingsUI and FinanceBankVerification match the saved pre-change SHA256 hashes. MarketplaceLedgerService SettingsAsync/ConfigureAsync block and MarketplaceFinanceConfiguration match their saved hashes. Settings methods also match the committed version. No configuration policy, rate, role grant or settings API was changed. Financial calculations use order snapshots, never today's configured fee rate to reconstruct old orders.

## Read API additions

All routes below are relative to `/api/admin/marketplace-finance`, require Admin/SuperAdmin both at controller and service boundaries, and return the existing response envelope.

| Route | Data |
| --- | --- |
| GET insights | Consistent transactional overview, performance, daily series, alerts, limitations |
| GET shops/portfolio | Paginated shop sales, discounts, fee, entitlement and as-of wallet balances |
| GET reports/{section} | Paginated report records or summary metrics |
| GET reports/{section}/workbook | Full filtered XLSX encoded as base64, filename and MIME type |
| GET refunds/{id}/financial-breakdown | Original merchandise/vouchers/rate, actual customer pay, recorded reversals, current shop debt and fee responsibility split |

Existing records endpoint adds EVENTS, PAYMENT_EVENTS, ONLINE_PAYMENTS, COD_PAYMENTS, INTERNAL, ADJUSTMENTS, ECONOMICS, REVENUE, COSTS, VOUCHER_COST, SHOP_PAYMENTS and CARRIER_DEBTS. Existing CASH remains actual cash only. Legacy CSV routes remain compatible.

FinancePeriod retains its contract: Vietnam calendar From/To, page/pageSize, search, status, store, direction, transactionType and paymentMethod. Range is inclusive dates with an exclusive UTC end; at most 366 days, no future end date, page size at most 50. XLSX export ignores pagination, preserves filters, caps at 50,000 rows and writes FINANCE_EXPORT audits, including summary exports. Money cells are numeric; untrusted strings are inline text, never executable formulas. Export has frozen headings and autofilter.

## Metric formulas and event times

| Metric | Source / formula |
| --- | --- |
| Customer paid | Successful online Payment with PaidAt + actual verified carrier collections in period |
| Online paid | PAID/PARTIALLY_REFUNDED/REFUNDED online Payment.Amount at PaidAt; original payment flow, with refunds shown separately |
| COD collected | CarrierCodCollection; historical shipment collection only when no collection ledger exists |
| Actual cash | Canonical CashRecords: bank receipts, carrier compensation and actual outgoing shop/refund/carrier/affiliate bank events; excludes wallet credits, holds and offsets |
| Cash net | Actual incoming minus actual outgoing; neither bank balance nor profit |
| COD receivable | All collections before as-of minus matched COD receipts before as-of; unaffected by shop credit or customer refund |
| Carrier payable | Effective full carrier fee minus dated cash payments and historical offsets; never netted against COD |
| Shop entitlement | Original settlement net minus dated refund allocations; includes platform-funded merchandise subsidy |
| Shop balances | Ledger entries, dated recovery, withdrawal reservation and dispute holds through as-of; pending is separate from credited available balance |
| Shop sales / shop voucher | Paid order item UnitPrice*Quantity / DiscountAmount-PlatformVoucherSubsidy in period |
| Platform fee revenue | Original fee recognized at SettledAt, reduced by pre-settlement fee allocations; later reversals appear as separate negative events |
| Platform voucher cost | Original subsidy recognized at SettledAt, reduced by prior allocations; subsequent subsidy reversals are negative cost events |
| Effective shipping amount | ActualAmount when explicitly present, otherwise EstimatedAmount; explicit zero remains zero |
| Checkout shipping effective time | Actual effective date if present; otherwise ShippedAt or DeliveredAt for estimate rows |
| Customer shipping contribution | max(0, Order.ShippingFee-Order.ShippingDiscountAmount) from snapshot |
| Checkout platform shipping cost | max(0, effective outbound fee-customer contribution); customer cost is min(fee, contribution). Applies only to generated estimate rows with PLATFORM bank payer |
| Additional platform shipping cost | Full explicitly PLATFORM-assigned fee; SHOP/CUSTOMER/CARRIER fees are not platform expenses |
| Affiliate cost | Original commission pending credits minus refund recovery events; independent of affiliate bank payouts |
| Recorded total cost | Platform merchandise voucher cost + platform shipping cost + affiliate cost |
| Tentative operating result | Net platform fee revenue minus recorded total cost |
| Cost/revenue ratio | Recorded total cost / net fee revenue * 100; unavailable when revenue is zero |

Stock balances include carryover; period events use their actual business event date. Daily charts use Vietnam dates. Pending operational queues show current processing status, including carryover, rather than reconstructing a historical status log.

## Workflows preserved

Online: verified provider/webhook result changes customer payment once. It does not create a second manual customer confirmation or invent a bank remittance. Original bank receipts remain historical cash evidence.

COD: authenticated collection creates customer-paid evidence and carrier receivable. Bank remittance reduces that receivable. Carrier fees are recorded and paid separately. Eligible shops can settle and request withdrawal before carrier remittance.

Settlement: paid, delivered, protected orders without disputes use their existing deadline/snapshot. Worker retries cannot duplicate credits. Missing original financial snapshots enter finance review.

Refund: original line allocations reverse only refundable customer cash, original subsidy and original commission. Before settlement they reduce entitlement; after credit they recover held/available money and record remaining shop debt. Carrier receivable survives refunds until actually remitted. Financial detail distinguishes the carrier's bank payer from ultimate platform/customer shipping cost.

Withdrawal: request reserves available balance, rejection releases once, bank execution uses existing verified beneficiary/evidence workflow. Unknown/failed executions do not falsely post successful cash or allow duplicate payment. Alerts separate refund and withdrawal failures and ignore older attempts superseded by a newer execution.

## Verification

- Backend build: 0 warnings/errors. Relevant finance, money, platform-fee, shipping-voucher, checkout split, cancellation, wallet and GHN security/lifecycle regression: 110 passed. Later focused workspace/carryover/scoped-carrier checks: 8 passed; refund allocation/export-audit checks: 4 passed; final execution-filter/carryover checks: 3 passed (overlapping runs, not additive unique totals).
- Corrected the existing platform-fee test fixture to capture the order's original fee rate, as required by the current accrual contract; no production settings changes.
- Admin: 64 tests, TypeScript and ESLint passed. Expo web export completed. `git diff --check` clean.
- All ten report APIs exercised against real application services on disposable local PostgreSQL fixtures. Actual XLSX summary contains 22 metric rows, frozen header, autofilter and a valid ZIP/XML package. No formulas generated.
- Chrome: desktop and 390px mobile layouts, real overview and transaction data, withdrawal drilldown, report selection, portfolio/detail, date/store filter persistence, empty states, workbook download, report pagination and offline error/retry recovery. Local runtime fixture lives only in workspace `.local`, outside application repositories. No mock records added to official UI/API code.

### Required scenario coverage

| # | Scenario | Regression evidence |
| --- | --- | --- |
| 1 | Online success | OnlinePaymentLogicVerifiesBeforePostingAndNeverInventsBankReceipts |
| 2 | COD delivered before remittance | ProtectionControlsCreditIndependentlyOfPlatformReceipt |
| 3 | COD reconciliation | LegacyCodRequestOnlyPostsCashAfterVerificationIndependentlyOfShopCredit |
| 4 | Automatic shop credit | ProtectionCompletionCreditsShopWithoutInventingCarrierCash |
| 5 | Complaint blocks settlement | WalletAndReturnsAreScopedIdempotentAndKeepDisputedMoneyHeld |
| 6 | Failed delivery / refused order | OnlineShipmentNeverCollectsMerchandiseAgainAndFailedCodReturnReleasesHeldInventory |
| 7 | Return shipping fee | RecordingManualFeeUsesOneAmountAndDebitsShopOnlyOnce |
| 8 | Refund before settlement | PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy |
| 9 | Refund after settlement | AdminExceptionHoldsAlreadyCreditedFundsAndReleasesOnceOnRejection |
| 10 | Shop voucher | StoreVoucherPricingTests |
| 11 | Platform voucher | PlatformVoucherIsAnExpenseAndDoesNotNetOffCommissionRevenue |
| 12 | Both vouchers | ShopVouchersStackWithPlatformAndShippingWithoutCrossingStores |
| 13 | Sponsored shipping | ShippingPassThroughIsNotAPlatformExpense; ShippingVoucherFlowTests |
| 14 | Multiple items/stores | StoreSplitCheckoutFlowTests |
| 15 | Partial refund | PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy |
| 16 | Successful withdrawal | PreparedWithdrawalRecordsVerifiedCashDespiteLaterDebtOrReleasesOnlyVerifiedFailure |
| 17 | Rejected withdrawal | ConcurrentWorkersAndWithdrawalRequestsCannotDoubleCreditOrOverspend |
| 18 | Failed / unknown bank execution | UnknownShopTransferRetainsReservationAndVerifiedCashPostsOnceWithActualDate; VerifiedRefundFailureKeepsItsObligationAndAllowsANewAttempt |
| 19 | Repeated worker | ProtectionControlsCreditIndependentlyOfPlatformReceipt |
| 20 | Duplicate webhook | OnlinePaymentLogicVerifiesBeforePostingAndNeverInventsBankReceipts; carrier collection cases |
| 21 | GHN mismatch | CarrierDifferenceDoesNotPostAndFullFeeRemainsPayableRegardlessOfCod |
| 22 | Insufficient shop recovery | PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven |
| 23 | Withdraw before COD remittance | CodCreditsOnceBeforeRemittanceAndWithdrawalReservesAvailableBalance |
| 24 | Reports agree | ReportsUseAllRowsBeforePagingAndHistoricalBalancesExcludeLaterEntries; ExecutionCashUsesActualPaymentDayAndMatchesCashFlowAcrossRequestPeriods; workspace tests |

## Explicit data limitations

- Production bootstrap still registers unavailable online gateway adapters. Existing signed-payment service behavior is tested, but enabling a real provider requires its adapter/credentials; this task does not silently enable one.
- No complete provider-to-bank remittance ledger, opening bank balance, contractual due dates, payment processing fee ledger or general operating-cost ledger. UI exposes this coverage; unsupported costs are nullable, result is tentative, no fabricated overdraft/overdue warnings.
- Shared/multi-store bank batches and affiliate payouts cannot always be allocated to a single shop; canonical cash attribution stays unassigned instead of inventing per-store splits. Shop wallet balances remain consolidated across payment methods.
- Old rows lacking original snapshots/verified collections need the existing evidence-review workflow; no bulk data repair, destructive SQL or production migration was run.
- No deployment/push performed. New changes remain reviewable in backend/admin working trees, alongside the prior authorized shipping-fee work.
