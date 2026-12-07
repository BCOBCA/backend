# Separate user and Affiliate wallets

## Accepted behavior

- User wallet receives new refunds and paid cancellation refunds, pays an entire checkout only when sufficient, and supports bank withdrawals.
- Affiliate wallet holds commissions. Available, settled money transfers only to the same user's wallet. Pending funds and recovery debt block transfer. New direct affiliate withdrawals return 409.
- Profile replaces the points card/star with the user-wallet money balance/wallet icon; points accounting elsewhere remains intact.
- No top-ups, split wallet/online payments, cross-user transfers or automatic movement of existing Affiliate balances.

## Storage and money invariants

- Separate UserWallet, UserWalletTransaction and AffiliateWalletTransfer. Serializable transactions, xmin concurrency and per-user idempotency; unique ledger references prevent duplicate postings. Affiliate debit and user credit commit together.
- Transfer updates commission paid allocations, preserving later clawback/debt behavior. Existing Affiliate cash and legacy payouts remain separate.
- AffiliateWithdrawal now has exactly one nullable source: legacy WalletId or UserWalletId. User withdrawals debit WITHDRAWAL_HOLD; rejection credits WITHDRAWAL_RELEASE once; approval/payment never debit again. Bank ownership, encryption, masking, fees/configuration revision and real payout-reference checks are retained.
- WALLET checkout debits each child order atomically with inventory, vouchers, cart and payments. It requires the whole total, marks payment paid, collects zero COD and recognizes wallet ledger funding without fabricating bank receipts.
- Paid cancellation before fulfillment credits the correct user wallet once. Verified captures arriving after cancellation also auto-refund when fulfillment/settlement evidence permits; contradictory historical delivery data is retained for financial review instead of auto-refunded or dropping the verified capture.
- New after-sales/shipping/delivery-failure refunds explicitly use USER_WALLET. Completion preserves existing eligibility, return inspection, shipping deductions and seller/commission reversals, then credits net customer entitlement. No negative external payment transaction or bank cash movement is invented.
- Existing refunds default to ORIGINAL. Provider/bank transfer execution rejects USER_WALLET refunds, preventing both wallet and external reimbursement. Internal refunds are excluded from bank cash/rounding reports; customer wallet payouts are USER_WALLET_PAID, separate from Affiliate expense.

## Endpoints

- Authenticated GET /api/wallet; GET /transactions; GET /history; POST /affiliate-transfers with Idempotency-Key and {amount}; GET/POST /withdrawals.
- /api/wallet/bank-accounts and /withdrawal-settings reuse existing owned accounts and configured policy.
- Admin-only GET /api/admin/wallet/withdrawals, PUT /withdrawals/{id}/status and GET /withdrawals/{id}/bank-details. Bank detail access is audited. Legacy admin aliases remain compatible.
- Refund DTO includes destination. Existing /admin/refunds/{id}/status completes approved wallet refunds with a server-generated WALLET reference; clients must not submit external bank evidence.

## Interfaces

- Frontend /user-wallet has a red balance banner, five recent activities and available/held summaries. Both old /user-wallet-transactions and /user-withdrawals URLs redirect to /user-wallet-history; /withdrawal remains the request form.
- GET /api/wallet/history merges owned wallet postings with withdrawal lifecycle rows. Direction all/in/out, period and search apply before server pagination (20 on the full history, five in overview). Linked HOLD/RELEASE postings are suppressed; rejected requests become REFUNDED only when the exact release exists. Gross debit, stored fee/net, masked bank and owned order/refund references remain explicit. No schema or money-processing change.
- /affiliate replaces withdrawal with /affiliate-transfer. Transfer preserves the same immutable amount/idempotency key on an unknown network result and prevents concurrent button submissions.
- Checkout offers COD or user wallet; insufficient or unavailable wallet balance disables wallet ordering. Order details label WALLET in Vietnamese.
- Admin Finance has a User Wallet dialog: filter/paginate withdrawals, approve/reject, explicitly reveal audited bank data, and record an actual bank reference after payout. Approved wallet refunds are confirmed internally without bank transfer fields.

## Deployment

Apply these additive migrations before starting the new backend, then publish frontend/admin together:
1. 20261207071311_AddUserWalletLedger
2. 20261207072457_AddUserWalletWithdrawalSource
3. 20261207074317_AddUserWalletRefundDestination

Migrations were generated and tested only on isolated localhost PostgreSQL databases (port 55439). No shared/remote database was migrated, no money operation was executed remotely, and nothing was pushed or deployed. Bank encryption configuration remains required. Existing wallets are created lazily; do not backfill money from membership points or copy Affiliate balances.

## Verification

- Backend isolated tests cover transfers/retries/concurrency/ownership/debt, separate ledgers, withdrawal holds/release/payout, admin authorization/masked listing, sufficient/insufficient/zero-total split checkout, cancellation refunds and late captures.
- Legacy external-refund regression scenarios explicitly identify their fixtures as ORIGINAL; they continue exercising cash evidence, partial refunds, rounding and provider uncertainty rather than bypassing destination safeguards.
- Frontend checks cover full-balance checkout, profile replacement, withdrawal source/holds, transfer validation and Affiliate action; typecheck/lint and browser previews for mobile wallet/transfer/withdrawal and desktop/mobile admin operations.
- A broader preliminary run also encountered the existing FinanceFlowTests.CodCompletionAccruesOnceAndWithdrawalsPreserveLedgerAndEncryptBankDetails expectation: PendingBalance 10000 vs actual 0, before its withdrawal steps (line 105). That test assumes obsolete referral-commission accrual; the accrual method is unchanged by this feature. It is not counted as passing. Do not claim the entire backend suite is green.
- Local preview fixtures under .local were used with mock money only; they are outside application repositories and must not ship.

Final checks: 28 focused backend integration tests passed; frontend 645 tests passed; frontend/admin TypeScript and targeted ESLint passed; admin npm test passed. The unrelated legacy FinanceFlowTests failure above remains disclosed.
