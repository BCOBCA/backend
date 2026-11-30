# Complete on delivery

- Verified successful delivery of every active shipment moves SHIPPING directly to COMPLETED. CompletedAt uses the actual delivery timestamp, independently of COD collection confirmation or remittance.
- Buyer returns remain available for 168 hours from verified delivery. Completion does not end this window. ProtectionExpiresAt and dispute gates remain separate; platform cash receipt no longer gates settlement. See [current settlement rule](settlement-independent-of-remittance.md).
- COD collected from the buyer and COD remitted by GHN remain separate accounting events. A delayed collection confirmation may update payment/ledger after completion without changing delivery timestamps.
- Legacy DELIVERED inputs are accepted as COMPLETED with verified shipment checks. The protection worker normalizes existing DELIVERED orders without waiting for protection expiry; timestamps/deadlines remain intact.
- Buyer progress now has four steps, ending at completion. Buyer, seller and admin labels treat legacy DELIVERED as completed. Completed buyer filtering includes legacy rows.
- No schema migration is required for this change. Existing pending finance database migrations remain a separate deployment task.
- Validation: buyer/seller suites, admin tests, scoped lint/typechecks, carrier callback tests (collection confirmed/missing, duplicates, multiple shipments), completed-order return request, legacy normalization and settlement gates.
