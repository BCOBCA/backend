# Verified COD delivery confirms customer payment

User correction: successful COD delivery means the customer paid the courier. Do not require a separate collection flag/callback. Verify the delivered state and shipment identity through the existing authenticated GHN detail API; use its COD amount for that shipment, restricted to COD payments. Record the collection at the verified delivery instant once. Keep multi-shipment amount validation and the original protection deadline. Do not infer a platform bank receipt or perform another merchant credit on later COD callbacks/remittance.

Plan and acceptance:
1. Update the existing delivery regression to expect PAID on the first verified delivery even when is_cod_collected is false; prove it fails before the fix.
2. Remove that flag prerequisite in the GHN callback, guard by the actual payment method, and use the first verified delivery instant for new collection records. Cover missing flags, online/zero-value orders and replay.
3. Run scratch finance/GHN tests with the workspace SDK and explicit localhost55433 connection. No schema change, historical backfill or shared database writes. Update the audit handoff with validation.

Build/test: `.tools/dotnet/dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --no-restore -m:1 -nr:false -p:UseSharedCompilation=false --filter FullyQualifiedName~MarketplaceFinanceFlowTests`.
