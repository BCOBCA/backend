-- Read-only investigation, never a backfill. No customer names, phones or bank details.
-- Run only against an explicitly selected database. Rows are review candidates, not
-- permission to fabricate collections, change balances or replay bank payments.
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '30s';

-- Paid COD without immutable collection rows or an authenticated delivered event/amount.
SELECT 'COD_EVIDENCE_REVIEW' AS "Finding", o."OrderCode", p."Amount", p."PaidAt"
FROM "Payments" p JOIN "Orders" o ON o."Id" = p."OrderId"
WHERE p."PaymentMethod" = 'COD'
  AND p."Status" IN ('PAID', 'PARTIALLY_REFUNDED', 'REFUNDED')
  AND p."Amount" > 0
  AND NOT EXISTS (
    SELECT 1 FROM "Shipments" s
    JOIN "CarrierCodCollections" c ON c."ShipmentId" = s."Id"
    WHERE s."OrderId" = o."Id")
  AND NOT EXISTS (
    SELECT 1 FROM "Shipments" s JOIN "ShipmentEvents" e ON e."ShipmentId" = s."Id"
    WHERE s."OrderId" = o."Id" AND s."Carrier" = 'GHN'
      AND s."CollectedCodAmount" > 0
      AND e."Status" IN ('delivered', 'DELIVERED')
      AND e."Type" IN ('create', 'switch_status', 'cod'));

-- Multiple shipments can produce collections beyond the expected original payment.
SELECT 'COD_AMOUNT_REVIEW' AS "Finding", o."OrderCode", p."Amount" AS "Expected",
       sum(c."Amount") AS "RecordedCollection"
FROM "Orders" o JOIN "Payments" p ON p."OrderId" = o."Id"
JOIN "Shipments" s ON s."OrderId" = o."Id"
JOIN "CarrierCodCollections" c ON c."ShipmentId" = s."Id"
WHERE p."PaymentMethod" = 'COD'
GROUP BY o."Id", o."OrderCode", p."Id", p."Amount"
HAVING sum(c."Amount") > p."Amount" OR sum(c."Amount") < 0;

-- Refund obligations and successful payouts must never exceed original customer payment.
SELECT 'REFUND_CAP_REVIEW' AS "Finding", o."OrderCode", p."Amount" AS "PaidObligation",
       sum(r."Amount") AS "CompletedRefunds"
FROM "Payments" p JOIN "Orders" o ON o."Id" = p."OrderId"
JOIN "Refunds" r ON r."PaymentId" = p."Id" AND r."Status" = 'COMPLETED'
GROUP BY o."Id", o."OrderCode", p."Id", p."Amount"
HAVING sum(r."Amount") > p."Amount";

-- These online refunds are NOT proof of a platform-bank debit. They may be valid
-- provider-funded refunds; reconcile their source with the actual provider statement.
SELECT 'REFUND_ACCOUNT_SOURCE_REVIEW' AS "Finding", o."OrderCode", r."Id" AS "RefundId",
       r."Amount", r."CompletedAt"
FROM "Refunds" r JOIN "Payments" p ON p."Id" = r."PaymentId"
JOIN "Orders" o ON o."Id" = p."OrderId"
WHERE r."Status" = 'COMPLETED' AND p."PaymentMethod" <> 'COD'
  AND NOT EXISTS (
    SELECT 1 FROM "MarketplaceTransfers" t
    WHERE t."SubjectType" = 'REFUND' AND t."SubjectId" = r."Id" AND t."Status" = 'SUCCEEDED');

-- Existing fee/rate review must not be resolved with the current configured fee.
SELECT 'ORIGINAL_FUNDING_REVIEW' AS "Finding", o."OrderCode", o."PlatformFeeRateSnapshot",
       o."FinanceReviewRequired", o."DeliveredAt", o."SettledAt"
FROM "Orders" o
WHERE o."FinanceReviewRequired" OR (o."DeliveredAt" IS NOT NULL AND o."PlatformFeeRateSnapshot" IS NULL);

-- Pre-marker operational reviews cannot prove whether original voucher funding
-- was captured by modern checkout or was migration-held legacy data. Reconcile
-- documentary provenance before changing any original allocation or removing holds.
SELECT 'AMBIGUOUS_FUNDING_PROVENANCE' AS "Finding", o."OrderCode", o."DeliveredAt"
FROM "Orders" o
WHERE o."FinanceReviewRequired" AND o."DiscountAmount" > 0 AND o."SettledAt" IS NULL
  AND o."Status" NOT IN ('CANCELLED','REFUNDED')
  AND NOT EXISTS (SELECT 1 FROM "AuditLogs" a WHERE a."EntityType"='Order' AND a."EntityId"=o."Id" AND a."Action"='ORIGINAL_FUNDING_CAPTURED')
  AND NOT EXISTS (SELECT 1 FROM "AfterSalesEvents" e WHERE e."OrderId"=o."Id" AND e."Action"='LEGACY_VOUCHER_FUNDING_REVIEW')
  AND EXISTS (SELECT 1 FROM "AuditLogs" a WHERE
      (a."EntityType"='Order' AND a."EntityId"=o."Id" AND a."Action" IN ('FINANCE_REVIEW_INCOMPLETE_ACCRUAL','FINANCE_REVIEW_COD_COLLECTION','FINANCE_REVIEW_PAYMENT_EVIDENCE'))
      OR (a."EntityType"='Payment' AND a."Action"='ONLINE_DUPLICATE_CAPTURE_REVIEW' AND EXISTS (SELECT 1 FROM "Payments" p WHERE p."Id"=a."EntityId" AND p."OrderId"=o."Id")));

-- Legacy unaccrued Affiliate lines require original evidence, never today's rate.
SELECT 'AFFILIATE_ORIGINAL_SNAPSHOT_REVIEW' AS "Finding", o."OrderCode", i."Id" AS "OrderItemId",
       i."AffiliateCommissionRateSnapshot", i."AffiliateCommissionAmountSnapshot"
FROM "OrderItems" i JOIN "Orders" o ON o."Id" = i."OrderId"
JOIN "Users" u ON u."Id" = o."UserId"
WHERE (i."AffiliateCommissionRateSnapshot" IS NULL OR i."AffiliateCommissionAmountSnapshot" IS NULL)
  AND (u."ReferredByUserId" IS NOT NULL OR EXISTS(SELECT 1 FROM "AffiliateAttributions" a WHERE a."OrderId" = o."Id"))
  AND NOT EXISTS(SELECT 1 FROM "AffiliateCommissions" c WHERE c."OrderItemId" = i."Id");

-- Wallet release before 168 hours is a separate error from whether GHN remitted.
SELECT 'EARLY_SETTLEMENT_REVIEW' AS "Finding", o."OrderCode", o."DeliveredAt", s."SettledAt"
FROM "SellerSettlements" s JOIN "SellerOrders" so ON so."Id" = s."SellerOrderId"
JOIN "Orders" o ON o."Id" = so."OrderId"
WHERE s."SettledAt" IS NOT NULL AND o."DeliveredAt" IS NOT NULL
  AND s."SettledAt" < o."DeliveredAt" + INTERVAL '168 hours';

-- Existing unique keys should prevent this; retaining the check detects legacy imports.
SELECT 'DUPLICATE_LEDGER_REFERENCE_REVIEW' AS "Finding", e."StoreId", e."Type", e."Reference", count(*) AS "Rows"
FROM "ShopLedgerEntries" e
GROUP BY e."StoreId", e."Type", e."Reference"
HAVING count(*) > 1;

-- Quotes may remain pending after delivery; only confirmed invoices are payable.
SELECT 'QUOTE_WITH_CASH_PAYMENT_REVIEW' AS "Finding", c."Id", c."ShipmentId", c."EstimatedAmount"
FROM "ShippingCharges" c
WHERE c."ActualAmount" IS NULL AND c."Reference" LIKE 'estimate:%'
  AND EXISTS(SELECT 1 FROM "ShopLedgerEntries" e WHERE e."SourceId"=c."Id" AND e."Type"='CARRIER_CASH');

-- Do not manufacture a wallet credit when correcting an unproven legacy shop charge.
SELECT 'LEGACY_SHOP_SHIPPING_DEBIT_EVIDENCE_REVIEW' AS "Finding", c."Id", c."StoreId", c."ActualAmount"
FROM "ShippingCharges" c
WHERE c."Payer"='SHOP'
  AND NOT EXISTS(SELECT 1 FROM "ShopLedgerEntries" e WHERE e."Type"='SHIPPING_DEBIT'
      AND (e."SourceId"=c."Id" OR e."Reference"='charge:'||c."Id"::text));

SELECT 'SHIPPING_RESPONSIBILITY_PENDING' AS "Finding", e."ShippingChargeId", sum(e."UnassignedLiability") AS "UnassignedAmount"
FROM "ShippingChargeEvents" e
GROUP BY e."ShippingChargeId"
HAVING sum(e."UnassignedLiability")>0;

ROLLBACK;
