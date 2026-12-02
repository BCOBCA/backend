# COD successful delivery and collection

2026-12-02: successful COD delivery means customer payment was collected by the carrier. GHN bank remittance remains independent.

Authenticated GHN callbacks already record collection without `is_cod_collected`. The remaining false alert came from legacy paid/delivered shipments without `CollectedCodAmount` or `CarrierCodCollection`.

`AdminFinanceService.CarrierCollections` now includes that legacy case using the original payment amount and shipment delivery timestamp. Requires GHN, COD, paid/refunded payment status, a delivery status/timestamp, zero collection field, no collection ledger, and exactly one shipment. Explicit full/partial collection entries retain precedence. Multiple shipments without amounts remain unresolved to prevent duplication.

The shared query feeds overview, payment details, carrier receivables and analytics. Reports stay read-only; no bank receipts, payment/ledger writes, backfill or migration. Admin completion of an unpaid order is still insufficient.

Regression coverage: lowercase/uppercase delivery status; unpaid/undelivered/missing-date orders; explicit partial/full collection; existing ledger precedence; multiple shipments; online payments; historical delivery period and carryover; no fabricated bank cash. The two delivered legacy cases failed before the fix; the initial 11 targeted cases passed afterward.

Final validation: backend compiled successfully; all 16 focused cases passed against isolated local PostgreSQL (port 55433). `git diff --check` passed. The broad suite was stopped after failures outside this change: `LoyaltyFlowTests.LevelsRanksAndAdminConfigurationStayIndependentAndMigrationsCanRollBack` (also reproduced alone: expected 160 points, actual 150 at line 75) and `SellerReadTests.EveryReadIsScopedToTheOwnerAndExcludesMixedStoreOrders`. Full-suite completion is not claimed. Local logs: `.local/cod-delivery-collection-focused.log`, `.local/cod-delivery-collection-tests-local.log`, `.local/cod-loyalty-diagnose.log`. Set `ConnectionStrings__Default` explicitly to the local test server when running the broader suite; some fixtures otherwise load backend environment defaults.
