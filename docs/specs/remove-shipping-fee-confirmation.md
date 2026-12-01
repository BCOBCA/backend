# Remove manual shipping fee confirmation

## Scope and acceptance
- Treat a recorded manual fee as payable immediately, using its amount; old unconfirmed manual fees use their recorded estimated amount.
- Checkout-generated `estimate:` charges become payable automatically when the shipment has shipped or delivered. Pending/unshipped orders must not become carrier debt merely because checkout recorded a quote.
- Preserve explicit actual amounts (including zero), historical posting dates, paid allocations, authorization, proof requirements and overpayment protection. Do not fabricate payment or duplicate shop ledger debits.
- Reports, carrier-period totals and payment candidates use the same effective fee amount/date. No schema changes or data deletion; historical fields remain compatible.
- Payment materializes the effective amount/date on legacy rows to preserve the existing DB amount constraint. Reject a second outbound fee when checkout already generated one; additional fees use their own fee type.
- Remove pending-confirmation alerts, confirm-fee controls and the optional two-stage fee form. Recording an additional fee takes one amount. Bank payment evidence remains separate.

## Plan / verification
1. Add xUnit tests for legacy manual fees, checkout fees before/after pickup, actual-zero overrides, period carryover and partial/replayed fee payments without a prior confirmation.
2. Implement one shared effective-fee query used by finance reporting/payment validation; normalize newly recorded manual fees to one amount.
3. Update admin overview/form/detail copy and actions. Run relevant finance tests with local PostgreSQL, backend build, admin tests/typecheck/lint and a local browser smoke check.
4. Record handoff in both repositories. Preserve the pending admin overview and online-receipt removal changes.

Existing stack/style: C# EF Core queries and partial services; TypeScript React Native components. No dependencies, migrations or gateway changes. Production data is not modified by this task.
