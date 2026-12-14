# Commerce audit remediation

## Objective and accepted policy
Implement the six remedies approved in the conversation: server-side PayOS reconciliation before expiration, affiliate recovery across wallets, merchandise-only point reversal, GHN invoice deltas, referral revalidation after exceptional refunds, and return transit escalation. Preserve immutable financial history, serializable transactions, provider verification, and idempotency.

User clarification: successful COD delivery means the customer paid the full checkout amount at delivery. Never record partial customer COD collections. If authenticated GHN delivery detail has a different COD amount, create a review case and do not complete payment/inventory from those conflicting facts. GHN bank remittances to the platform remain a separate reconciliation flow and may arrive in batches.

## Structure and conventions
Business logic: `BCOBCA.BLL/Services` and existing ledger helpers. Background orchestration: `BCOBCA.API/Services`. PostgreSQL regression tests: new partials of `MarketplaceFinanceFlowTests`. Use existing compact C# conventions, for example `await using var tx = await store.BeginTransactionAsync(ct);`. No new dependencies or production database operations.

## Ordered tasks and acceptance
1. PayOS: query authenticated provider facts without a DB transaction; apply through the existing capture path. Sweep referenced sessions fairly with persisted retry timestamps. Do not expire a referenced QR before verification. A full on-time transfer places a still-held draft even when verification arrives after expiry; already cancelled drafts never resurrect. Verify lost/late/duplicate webhook, provider outage, and retry behavior.
2. Wallet recovery: affiliate balance, then user wallet recovery, then debt. Never debit a different user's funds; ledger every recovery once. Checkout and withdrawals use available funds less unrecovered debt. Verify partial recovery, retries, and insufficient available balance.
3. Points: derive cumulative reversals exclusively from returned merchandise; exclude unallocated bank refunds and shipping fees. Verify overpayment plus partial return and repeated returns.
4. GHN: verify updated invoice; post only the delta in an open period, preserve admin liability, and support fee decreases. Verify callback replay and periodic recheck.
5. Referral: hold outstanding awards when qualification is disputed; re-evaluate valid remaining orders after refund. Closed-period changes require audit/admin review; never silently revoke spent vouchers or create debt. Verify full/partial exceptional refunds and replacement orders.
6. Returns: retain configurable transit deadline, escalate once with notifications, continue carrier reconciliation, and never infer refund/restock from timeout. Verify overdue versus progressing shipments.

## Verification and checkpoints
Write regression tests before each slice. First checkpoint: PayOS and wallet money invariants. Second: points and shipping invoices. Final: referral, return deadlines, focused regressions and build, then code review and handoff.

Commands from `backend` (workspace SDK .NET 10):
```
..\.tools\dotnet\dotnet.exe test BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 -nodeReuse:false --filter "FullyQualifiedName~CommerceAudit|FullyQualifiedName~CommerceRecovery|FullyQualifiedName~CommerceShippingAudit|FullyQualifiedName~CommerceReferralAudit" --verbosity minimal
..\.tools\dotnet\dotnet.exe build BCOBCA.sln --no-restore -m:1 -nodeReuse:false
```
Integration tests use only `SellerVerificationTests.WithDatabase`, localhost and disposable databases; external services are HTTP stubs. Run broader affected regressions after focused tests pass. No automatic commit, deployment or historical ledger rewrite. Document operational configuration and remaining limits in `docs/handoffs/commerce-audit-remediation.md`.
