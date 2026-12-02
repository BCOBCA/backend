# COD delivery collection correction

Confirmed rule: successful COD delivery means the carrier collected customer payment; carrier remittance remains a separate bank receipt.

The authenticated GHN callback already records collection without requiring an extra flag. Finance reports must also recognize legacy paid COD orders with a delivered GHN shipment and delivery timestamp, even if the old collection field/ledger is absent. Derive the original payment amount only for a single-shipment order; preserve explicit collection amounts and dated ledger entries. Do not infer collection from payment status alone or admin completion alone.

Plan / acceptance:
1. Add regression cases for legacy delivered COD, missing delivery, duplicate/partial evidence and period boundaries. Demonstrate the delivered case fails first.
2. Extend the shared report collection query so overview, carrier debt, trends and payment details agree. Keep callback behavior, bank receipts and financial writes unchanged.
3. Run targeted tests and the backend suite/build; record any environment limitations.

Verification: `dotnet test BCOBCA.Tests/BCOBCA.Tests.csproj --filter FullyQualifiedName~MarketplaceFinanceFlowTests`, then `dotnet test BCOBCA.sln`. Tests use isolated local PostgreSQL on port 55433.
