# Automatic GHN delivered service fees

## Contract

On authenticated GHN delivery, record actual carrier service fees automatically for COD and online orders. Use the authenticated shipping-order/soc current charge breakdown, never the checkout estimate, COD amount or bank receipt. Existing voucher-only shipping contributions remain unchanged. Total GHN obligation is distinct from platform subsidy and carrier payment.

Preserve existing immutable ShippingChargeEvents and invoice/manual liability flows. Successful delivery sync targets the existing outbound estimate only, never overwrites an existing invoice or manual allocation, and must not create return fees from absent return transport. All callbacks/retries are idempotent and serializable. Provider failure must not roll back valid delivery/customer COD recognition. Retry delivered shipments with pending estimates in the existing delivery worker; reverify provider delivered status before fee recording, including historical internal completions. Never infer authentic delivery from local status alone.

Use delivery time for initial recognition when its financial month is open; if closed, post a traced adjustment now without rewriting that month. System journal entries have null actor rather than impersonating an admin: make the existing ShippingChargeEvents.ActorAccountId nullable, no new table. Shipment.NextAttemptAt schedules retry of provider operations after shipment creation, including delivered fee sync. Existing manual invoices remain authoritative and are excluded from automated processing.

## Plan and verification

1. Regression test pending checkout quote after verified delivery, duplicate callbacks and independent COD/bank balances.
2. Add authenticated fee API parser with exact tracking identity, strict monetary validation, supported components and total reconciliation. Reject ambiguous/unknown amounts; no quote fallback.
3. Add delivered fee sync using existing journal, guard closed periods and reuse allocation rules; integrate callback plus retry worker.
4. Focused PostgreSQL tests: COD/online, voucher contribution, zero/changed fees, failures/retry, duplicate/concurrent callbacks, manual invoice preservation, closed months and internally delivered/provider-pending rejection. Review before completion.

Backend C#/EF/PostgreSQL conventions apply. Tests use bundled ../.tools/dotnet/dotnet.exe test BCOBCA.Tests/BCOBCA.Tests.csproj, with ConnectionStrings__Default explicitly set to isolated localhost:55433 PostgreSQL. No production migration, real fee adjustment or carrier bank receipt is authorized by implementation/testing.
