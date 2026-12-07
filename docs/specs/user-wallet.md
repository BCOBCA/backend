# User wallet and affiliate wallet separation

## Accepted behavior

- A separate user wallet receives approved customer refunds and online-paid cancellations before seller acceptance. It supports full-order checkout and bank withdrawals. User explicitly chose full-balance payment only; no wallet/online split.
- Affiliate funds remain in the affiliate wallet. Replace its withdrawal action with transfer of available, settled commission to the same user's user wallet. Preserve existing affiliate balances, pending commissions, clawbacks and legacy withdrawal requests.
- In the member profile replace the membership-points card with a user-wallet balance card and wallet icon; keep the Affiliate card separate. Move the existing withdrawal action to the user wallet.
- Existing bank accounts, fee/limit configuration, encryption and admin approval rules remain applicable. No top-up, cross-user transfer, automatic transfer of old affiliate balances or new payment gateway integration.

## Implementation order and checkpoints

1. User-wallet storage and ledger, authenticated summary/history/transfer APIs. Serializable transactions, row-version concurrency, per-user idempotency and unique ledger references; atomic affiliate debit/user credit and commission paid-allocation tracking. Verify isolated PostgreSQL tests including retry, mismatch, insufficient/unsettled funds, debt and ownership.
2. User-wallet withdrawal requests, rejected-request release and admin processing/history. Preserve legacy affiliate requests but reject new direct affiliate withdrawals. Verify holds, fees, bank ownership, duplicate requests and payout/rejection paths.
3. Full-balance WALLET checkout with existing inventory/voucher/store splitting and zero COD collection. Refund paid cancellations to the correct user wallet exactly once. Approved after-sales refunds credit the user wallet using net customer entitlement and existing reversal rules. Keep legacy externally completed refunds intact and prevent internal wallet movements from being reported as bank cash flow.
4. Profile wallet card/icon, user-wallet screen/history/withdrawal routes, affiliate transfer action and checkout wallet option. Validate account-scoped caches, amounts/errors and idempotent UI requests.
5. Admin payout visibility, regression checks and handoff. Generate additive migrations and test only against isolated localhost PostgreSQL; applying to shared/production databases is a separate final action.

## Structure and contracts

- Backend: existing BLL services/DTOs/interfaces, DAL entities/configurations and generated EF migrations, API authenticated controllers, xUnit database integration tests.
- Frontend: existing React Native/Expo wallet, checkout and member components; Vitest route/action tests. No new dependencies.
- Amounts use decimal(18,2), existing VND policy, positive validated movements and nonnegative available balances. Client amounts never determine refunds or order totals.
- New user-wallet records/ledger remain separate from AffiliateWallet and AffiliateWalletTransaction. Reuse existing withdrawal infrastructure only with an explicit wallet-source relationship; require exactly one source wallet per withdrawal.
- All money mutations run inside the existing serializable unit of work; no network calls under money locks. Idempotent keys are user/operation scoped and reject different payload reuse.

## Verification

- `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore --disable-build-servers -m:1 /nodeReuse:false --filter FullyQualifiedName~UserWallet --verbosity minimal` with explicit localhost:55439 connection environment.
- Relevant cancellation, refunds, store-split checkout, affiliate reversal and financial cash-flow regressions.
- Frontend/admin relevant tests, TypeScript, ESLint and desktop/mobile browser checks with isolated fixture writes.
- Never print secrets, rewrite financial history, weaken refund eligibility or run scratch tests against backend/.env's remote database.

## Current audit

- OrderService.CheckoutAsync currently allows COD only. Existing OnlinePaymentService supports gateway capture notifications; paid cancellation currently creates an APPROVED refund and waits for execution confirmation.
- MarketplaceLedger.ReceivedOrderIds relies on PlatformReceipts. WALLET funding must be recognized from its wallet debit without creating a fake external cash receipt.
- Affiliate withdrawals currently reference AffiliateWallet directly and are processed by FinanceService; new user-wallet payouts must be distinguished while old pending requests remain processable.
- Unrelated admin sponsorship UI and frontend referred-user-list removals are pending in their own working trees; preserve them.
