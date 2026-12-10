# GHN monthly closing

## Objective and accepted rules
Separate COD and shipping debt frozen at a monthly closing from ongoing accrual. At the beginning of the following month admin closes the latest finished month, carrying all older unpaid balances. Receipt/payment records reduce closed debt only, without shipment allocation. Both accounts remain separate; no netting.

## Contract and structure
- Add immutable `CarrierMonthlyClosing` snapshots keyed by Vietnamese calendar month; retain closed balances and actor/time. This is a GHN statement, independent of general accounting period locks.
- POST `carrier-monthly-closings` accepts month, expected previous closing and expected COD/fee snapshot amounts shown in preview. Reject stale amounts before closing. Idempotent for the same month, serializable and ordered. The first closing includes historical debt; later closing includes old debt plus all unclosed movements through that month's end. Never close current/future months.
- GET `carrier-monthly-position` returns latest closed month, snapshot, payments since cutoff, remaining closed debt, current-month accrual, earlier unclosed adjustments/accrual, totals and next eligible closing month.
- Actual bank dates remain cash flow dates. New aggregate payments must reference the latest closed month, be on/after its next-month cutoff, and not exceed either closed debt or total outstanding at actual bank date/current time. Retries check stored identity before latest-period validation.
- Late historical corrections never rewrite snapshots: automatic GHN delivery/failure invoices and collection increments post in the open month. Manual invoice corrections must use an open month; immutable legacy baseline conversion preserves existing amounts. Historical residual differences appear in unclosed adjustments and enter the next closing. New bank records cannot be backdated across the latest closing cutoff. Legacy cash/offsets after cutoff also reduce closed debt once; source reports remain available. All old bank writers share caps and duplicate-reference guards with aggregate writers.
- COD accrues only on GHN collection evidence, including partial collections and legacy fallback once. Shipping estimates do not establish debt; confirmed immutable invoice/adjustment movements do. Carrier-borne fees do not become platform payables.

## Plan and acceptance
1. Test monthly roll-forward, partial payments, current accrual, estimates, partial COD, late corrections, retry/concurrency and bank dates against isolated PostgreSQL.
2. Add snapshot entity/configuration/migration and shared projection rules; expose authenticated API; retain historical report compatibility.
3. Show separate closed/current/pending/total balances, a preview/confirmation to close, and fixed closed-month payment metadata in admin. Preserve pending transaction replay.
4. Verify backend focused/regression tests, admin tests/typecheck/lint/build and desktop/mobile browser; update handoffs.

## Commands and conventions
Backend: `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests --no-restore -m:1 --filter FullyQualifiedName~CarrierMonthly` (workspace .NET10; disposable localhost PostgreSQL55433). Admin: `npm test`, `npm run typecheck`, `npm run lint`; Expo web export with two workers. Match existing partial services, DTO records, EF configurations, React Native components and pure TS decoders/tests. No new package.

## Boundaries
Generate additive migration; never migrate hosted database during development. Preserve existing cash/expense reporting and uncommitted changes. Do not initiate bank transfers, deploy or commit without user request. No per-shipment allocation or rewriting old accounting documents.
