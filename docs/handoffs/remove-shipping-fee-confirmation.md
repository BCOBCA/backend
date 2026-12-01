# Shipping fees no longer need manual confirmation (2026-12-01)

- `ShippingChargeRules.Fees` provides the effective amount/date for overview cost/debt totals, carrier opening/movement/closing fees, fee listings and payment validation.
- An explicit actual amount (including zero) wins. Otherwise use the recorded estimate. Checkout `estimate:` rows become fees at shipment pickup/delivery; unshipped checkout quotes remain outside payable debt. Other recorded fees use their creation date.
- Newly recorded manual fees accept one amount immediately. A duplicate outbound fee is rejected when checkout already created that fee; additional charges use their corresponding type.
- Legacy rows do not need bulk updates. Paying a legacy fee automatically persists its effective amount/date before increasing cash paid, preserving the existing DB amount constraint. Paid/offset amounts, transaction locks, proof validation, idempotency and overpayment checks remain active.
- `unverifiedShippingFees` remains zero for API compatibility. No fee-confirmation queue remains. Actual bank payment records are still separate from fee obligations.
- Existing historical shop postings are not recomputed; newly recorded shop-paid fees create their normal debit exactly once. No schema changes, production data writes, or new GHN fee/invoice integration.

## Verification
- Three regression tests first failed on the previous behavior. Five focused recording/payment tests passed after implementation, including DB constraints, partial payments, replay, competing payments, zero overrides and duplicate outbound prevention.
- Admin TypeScript/lint/tests passed. Local browser verified payable fee detail without a confirmation action and a single amount submission for an additional fee; no console errors.
- Full marketplace-finance regression: 73 tests passed. Admin regression: 62 tests passed; web export completed.
