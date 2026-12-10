# PayOS checkout using existing Payments

## Objective
User requested removal of the PayOS session table. Keep one QR for a multi-shop checkout, then verified online capture before fulfillment. COD and wallet behavior stay intact. No new entity, table, column or migration.

## Storage and contract
- Existing `Orders.CheckoutGroupId` groups child orders.
- Existing `Payments.ProviderReference` holds the same numeric PayOS merchant order code for every payment in that checkout. It is not a URL, QR payload or bank transaction reference. COD leaves it empty.
- `Payments.Amount`, `PaymentMethod`, `Status`, `PaidAt` remain authoritative per order.
- Existing `PaymentTransactions` holds successful allocations and the authenticated bank transaction reference. Existing audit logs retain webhook/review evidence.
- QR, hosted URL and merchant bank display fields are returned by PayOS and held only in the frontend query cache, not in DB or browser storage.

## API and flow
Authenticated owner POST `/api/payments/online/payos/orders/{orderId}/checkout` commits one common reference to existing payments, then calls PayOS outside the DB transaction. Retries reuse that reference and recover the existing provider link. GET on the same path without `/checkout` reads local payment status. The optional POST `/refresh` performs authenticated provider verification when the customer asks to check.

Signed POST `/api/payments/online/PAYOS/webhook` maps the numeric code to one owner/checkout, validates the PayOS link, bank reference, amount and currency, and updates child payments in one transaction via the existing online capture/refund logic. Duplicate or concurrent callbacks cannot credit twice. A paid cancelled child follows existing refund-to-wallet rules. Partial money stays pending; excess money requires review without extra earnings. Shipping and settlement proceed through existing order logic, with GHN COD zero.

## Implementation plan and style
1. Add regression proving no session entity/column exists; remove the unshipped entity/configuration/migration and restore the existing DAL model.
2. Replace persisted session state with queries of existing orders/payments. Remove the dedicated reconciliation worker stage.
3. Keep QR display data only in query memory. Ordinary polling reads DB status updated by webhook; explicit checking can call PayOS. Never trust return/cancel URL flags.
4. Run backend regression, frontend tests/typecheck/lint/export, model consistency and browser checks. Update handoffs; no automatic commit/deployment.

Use current .NET 10/EF/PostgreSQL and Expo 58/React/TypeScript conventions. Example frontend call: `request<PayOsCheckout>('GET', '/payments/online/payos/orders/' + orderId)`.

## Validation commands
From backend: `& ../.local/run-workflow-tests.ps1 -Filter 'FullyQualifiedName~PayOs' -LogName payos-simple`. This forces PostgreSQL 127.0.0.1:55433 and disables environment-driven provider workers. HTTP is mocked. From frontend: `npm test`, `npm run typecheck`, `npm run lint`, `npm run build`.

Never use the configured hosted database or make real financial requests as implementation tests. Preserve unrelated frontend changes. PayOS keys stay backend-only.

## References
https://payos.vn/docs/api/
https://payos.vn/docs/tich-hop-webhook/kiem-tra-du-lieu-voi-signature/
https://docs.expo.dev/versions/v58.0.0/sdk/router.md
