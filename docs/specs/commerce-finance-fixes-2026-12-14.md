# Spec and implementation plan: FIN-01 through FIN-08

User authorization: fix the eight findings in `docs/audits/commerce-finance-review-2026-12-14.md` only; preserve all unrelated behavior and pre-existing workspace changes. The existing report and remediation plan are the accepted requirements.

## Objective and boundaries

- Prevent releasing a withdrawal after successful/unknown bank payment; record successful payment despite newly arising affiliate debt; use the automatic first successful-proof confirmation time for withdrawal financial posting.
- Reconcile COD receipts, carrier control balances/detail/export, and settled platform fee/reversal dashboard reporting without changing source money movements or fabricating shipment allocations.
- Apply the existing nearest-integer VND/AwayFromZero cash rounding convention consistently to newly calculated checkout voucher savings and allocation only. Preserve fee/refund precision and old snapshots.
- Accept late authoritative first delivery after a closed period while retaining real provider delivery time and protection deadline, and posting financial events in the open period.
- Do not change POL-01 withdrawal-fee accounting, POL-02 referral rules, GHN production configuration, or unrelated legacy test failures. No dependency changes, cleanup refactors, app database migrations, production provider calls, or historical balance updates.

## Decisions and assumptions

- Bank payout results are currently reconciled manually. Approved requests can only be released after explicit verification that bank payment failed/never occurred; a successful receipt prevents rejection. Uncertain outcomes keep the existing hold.
- Debt checks belong before payout approval. Once success is evidenced, record the bank fact and retain debt independently.
- User explicitly selected automatic time from the first successful server-side proof save. No timestamp input, picker, or client timestamp in payout completion. Nullable `AffiliateWithdrawal.BankConfirmedAt` preserves that first event when proof images are replaced; `ProofUploadedAt` remains the latest file-save time. The current bank-transfer flow is manual, so this is the system proof-confirmation clock, not a provider-supplied bank execution time.
- Approval owns the bank attempt through existing `ConfirmedByAccountId`; other operators cannot obtain active transfer instructions, upload proof or release/complete that attempt. Historical APPROVED rows without an owner remain held for explicit reconciliation, never silently reassigned.
- `ProcessedAt` is the stable financial posting date: confirmation time in an open period, or an open-period linked adjustment when the confirmation period has closed. Administrative action time stays in the audit log. No historical completed rows or balances are backfilled.
- FIN-08 requires nullable `Order.DeliveryPostedAt` to distinguish financial recognition from provider `DeliveredAt`. Existing orders retain their current interpretation through a null fallback. One additive migration includes this and `AffiliateWithdrawal.BankConfirmedAt`; do not apply it to the application database.

## Structure and conventions

ASP.NET Core/EF Core/PostgreSQL code stays in existing `BCOBCA.BLL/Services`, `Common`, DTOs and DAL entities/configurations/migrations. Backend regression cases go in focused `BCOBCA.Tests` files/partials. Admin withdrawal UI/helpers/tests stay in their current modules. Use current explicit guards, decimal arithmetic, Serializable transactions and immutable ledger references, for example:

```csharp
if (withdrawal.ProofUploadedAt != null)
    throw new BusinessException("Khoản chuyển đã có chứng từ thành công; cần đối soát trước khi xử lý.", 409);
```

## Ordered tasks and acceptance

1. FIN-01 withdrawal release guard and Admin controls. Pending rejection stays unchanged; approved rejection requires verified failure/no debit and no success evidence; concurrent success/rejection cannot release transferred money. Verify focused backend wallet cases and Admin helper/UI cases.
2. FIN-02 approval-time debt check and bank-success recording. Existing debt blocks starting payout; new debt does not erase/release a successful payout. Verify balances, hold, debt, cash and idempotency.
3. FIN-03 automatic proof clock/UI/period behavior. Backend owns the timestamp; receipt replacement and status retry cannot move it. Verify cross-month, closed-period, legacy-proof fallback and absence of manual date controls/payload fields.
4. FIN-04 include confirmed period COD receipts in matching overview/export totals exactly once. Verify legacy, period and mixed sources.
5. FIN-05 incorporate period receipts/payments in control trend and present unapportioned credits separately in detail. Global detail totals must reconcile; shop filtering never attributes unassigned carrier cash to a shop. Verify partial/full and cutoff cases.
6. FIN-06 use canonical settled-fee/reversal economics for dashboard. Verify pre-settlement, partial/full refunds and cross-month movements.
7. FIN-07 integer checkout voucher savings/allocation. Verify 100001 VND at 10%, fractional fixed/cap, multiple stores, COD/PayOS/WALLET, and unchanged original fee/refund functions.
8. FIN-08 add posting timestamp, narrow guard transitions, financial date projection. Verify first authoritative late COD/online delivery, existing delivery late collection, replay/polling, closed snapshots and true protection deadline.

Independent slices may run in parallel; schema/migration ownership is exclusive to FIN-08. Shared file edits must be coordinated. Root serializes .NET builds and controls the isolated test server.

## Verification commands

Use the repository .NET SDK (`.tools/dotnet/dotnet.exe`), `DOTNET_ROOT`/`DOTNET_CLI_HOME` under the workspace, and only PostgreSQL localhost:55433. Set `ConnectionStrings__Default` and `BCOBCA_TEST_POSTGRES_PORT` to that isolated server; disable actual PayOS/GHN fulfillment/push.

```text
.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 --filter <focused-regression-filter>
.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-build --no-restore -m:1 --logger trx --results-directory .local/commerce-finance-fix-results
node --experimental-strip-types --test tests/user-withdrawals.test.mjs
npm run typecheck
npm run lint
npm test
```

For each bug: add a reproduction, observe its failure, implement the narrow change, then run related existing cases. At completion run the full backend suite once and compare against the recorded 945-case baseline (931 passed, 14 failed); do not hide baseline failures by skipping or weakening unrelated tests. Run relevant Admin tests/typecheck/lint and UI runtime verification for changed payout controls. Review final diffs against the task-start snapshot; add a technical handoff with test results and migration instructions.
