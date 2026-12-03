"""Build a source/test evidence report without connecting to any database or service."""
from __future__ import annotations

import argparse
import re
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "docs/specs/marketplace-finance-audit-2026-12-02.md"
OUTPUT = ROOT / "docs/handoffs/finance-case-matrix-2026-12-02.md"


def expand(text: str) -> list[str]:
    result = []
    for part in text.split():
        match = re.fullmatch(r"(ON|COD|RF)(\d+)(?:-(\d+))?", part)
        if not match:
            raise ValueError(part)
        prefix, first, last = match.groups()
        result.extend(f"{prefix}{n:02}" for n in range(int(first), int(last or first) + 1))
    return result


def source_tests() -> dict[str, tuple[str, int]]:
    found = {}
    for path in (ROOT / "BCOBCA.Tests").glob("*.cs"):
        for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
            match = re.search(r"public (?:async )?(?:Task(?:<[^>]+>)?|void) (\w+)\(", line)
            if match:
                found[match[1]] = (path.name, number)
    return found


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--results", type=Path, default=ROOT.parent / ".local/finance-audit-results")
    args = parser.parse_args()
    cases = dict(re.findall(r"^\| ((?:ON|COD|RF)\d{2}) \| ([^|]+) \|", SOURCE.read_text(encoding="utf-8-sig"), re.M))
    expected = {f"{prefix}{n:02}" for prefix, count in (("ON", 30), ("COD", 30), ("RF", 40)) for n in range(1, count + 1)}
    if set(cases) != expected:
        raise ValueError("Specification must contain exactly ON01–ON30, COD01–COD30, RF01–RF40")
    methods = source_tests()
    evidence: dict[str, list[tuple[str, str, str]]] = {}
    runs = []
    # Most recent run replaces prior outcomes for the same method, rather than hiding failures.
    for path in sorted(args.results.glob("*.trx"), key=lambda p: p.stat().st_mtime):
        root = ET.parse(path).getroot()
        ns = {"t": root.tag.split("}")[0][1:]}
        results = root.findall(".//t:UnitTestResult", ns)
        grouped: dict[str, list[tuple[str, str, str]]] = {}
        for result in results:
            name = result.get("testName", "")
            method = name.split("(")[0].split(".")[-1]
            grouped.setdefault(method, []).append((name, result.get("outcome", "Unknown"), result.get("duration", "")))
        evidence.update(grouped)
        runs.append((path.name, Counter(r.get("outcome", "Unknown") for r in results)))

    mapping: dict[str, list[str]] = {case: [] for case in cases}
    notes: dict[str, str] = {}

    def relate(codes: str, test: str, boundary: str = "") -> None:
        if test not in methods:
            raise ValueError(f"Missing test method: {test}")
        for code in expand(codes):
            mapping[code].append(test)
            if boundary:
                notes[code] = boundary

    relate("ON01-06 ON07 ON08 ON09 ON10 ON12", "OnlinePaymentLogicVerifiesBeforePostingAndNeverInventsBankReceipts", "Fake verified gateway only; no actual PayOS/MoMo integration")
    relate("ON01 ON04 ON05 ON10", "DisabledOnlineProvidersAreFailClosedAndBadAmountsNeverChangePayment")
    relate("ON04 ON05 ON06 ON07", "OnlineNonSuccessCannotCreateMoneyAndLateNonSuccessCannotDowngradeCapture")
    relate("ON09", "SecondVerifiedChargeRequiresReviewAndNeverCreditsTheShopTwice", "Only review hold is supported; excess-payment liability and its independent refund are not closed")
    relate("ON11 ON26", "VerifiedLateCaptureAfterCancellationCreatesOneRefundAndNeverRevivesOrder")
    relate("ON14-19", "PaidCancellationRequiresCarrierConfirmationAndCreatesOnlyRefundObligation", "Exact cancellation phase/actor permutations not all exercised")
    relate("ON20-22 COD07-13", "OnlineShipmentNeverCollectsMerchandiseAgainAndFailedCodReturnReleasesHeldInventory", "Related refusal/return flow; not every reason and retry sequence")
    relate("ON23 COD14", "CarrierIncidentRequiresAuthenticatedStateAndCreatesOneReviewWithoutInventingMoney")
    relate("ON24 ON25 ON26", "OnlineCustomerPaymentUsesPaidDateBeforeDeliveryAndPreservesGrossAfterRefund")
    relate("ON28", "CheckoutSplitsByStoreKeepsVoucherScopeAndReleasesOnlyAfterBeneficiariesCancel", "Child checkout/cancellation does not prove one grouped gateway charge")
    relate("COD01-06", "PaidCancellationRequiresCarrierConfirmationAndCreatesOnlyRefundObligation", "Paid cancellation guard is related evidence, not a complete unpaid COD actor matrix")
    relate("COD09 COD15 COD18", "VerifiedCodDeliveryMarksCustomerPaidWithoutWaitingForCollectionFlag")
    relate("COD15 COD18", "DeliveredWithoutCollectionFlagRecordsOnlyCodAndNeverInventsBankCash")
    relate("COD16 COD17", "InternalDeliveryCannotCreateCustomerPaymentAndRecordedPartialCollectionSurvivesReturn")
    relate("COD16", "LegacyEditedCollectedTotalWithoutAuthenticatedDeliveryIsNotEvidence")
    relate("COD19", "CustomerCodPaymentIncludesNetShippingAndStaysInCollectionPeriodDespiteLateSettlement")
    relate("COD19", "CustomerPaymentPeriodsUseVietnamMidnight")
    relate("COD16 COD19 COD21", "LaterVerifiedCodCollectionUsesItsActualDateInsteadOfEarlierDeliveryOrWebhookProcessingDate")
    relate("COD16", "UnverifiedPaidCodCannotAccrueSettleShowPendingOrExecuteARefund")
    relate("COD20 COD24 COD25", "MatureCodCreditsShopAndAllowsWithdrawalBeforeCarrierRemittance")
    relate("COD21 COD22", "DirectCodReceiptNeedsNoQrOrBankSetupAndAcceptsActualPastReceiptDate")
    relate("COD22 COD23", "ConcurrentCodRequestsCannotReserveTwiceAndConcurrentConfirmationPostsOnlyOnce", "Concurrency tested; exact multi-order single bank batch still needs a dedicated case")
    relate("COD26-28 RF30 RF31", "CompletedRefundDoesNotEraseCarrierReceivableOrBlockLaterRemittance")
    relate("COD30", "CarrierDifferenceDoesNotPostAndFullFeeRemainsPayableRegardlessOfCod", "Rejects netting; unsupported external netted statement needs reconciliation, not invented cash")
    relate("RF01", "PaidCancellationRequiresCarrierConfirmationAndCreatesOnlyRefundObligation")
    relate("RF03 RF04 RF05 RF06 RF18 RF24 RF25 RF26", "PartialReturnsUseOriginalMoneyAndHoldUntilActualRefundEvenPastDaySeven")
    relate("RF07 RF20 RF24 RF25", "ThreePartialRefundsPreserveBookCentsAndReturnExactlyTheOriginalBankAmount")
    relate("RF10 RF11 RF12 RF17", "ShopTimeoutAndComplaintNeverReleaseDisputedFunds", "Related dispute/hold coverage; buyer withdrawal and return-transit exceptions not fully covered")
    relate("RF16", "WalletAndReturnsAreScopedIdempotentAndKeepDisputedMoneyHeld")
    relate("RF08 RF09", "UnsupportedExchangeCannotSilentlyBecomeARefundOrWalletDebit", "Exchange remains unsupported and fails closed; no invented refund or price difference")
    relate("RF18 RF19 RF20 RF21 RF22 RF23", "OnlineRefundUnknownOrFailedKeepsObligationUntilVerifiedProviderSuccess", "Provider domain adapter only; no actual refund webhook endpoint proved")
    relate("RF21 RF22", "VerifiedRefundFailureKeepsItsObligationAndAllowsANewAttempt")
    relate("RF27 RF28", "PreparedWithdrawalRecordsVerifiedCashDespiteLaterDebtOrReleasesOnlyVerifiedFailure", "Later debt/withdrawal ordering covered; every refund recovery actor not separately tested")
    relate("RF29", "RefundBeforeWalletSettlementKeepsOriginalFeeAndSeparateLaterReversal")
    relate("RF32 RF33 RF34", "PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy")
    relate("RF35 RF36", "ProductLinksFreezeSingleSourceAndRespectDiscountsCapsBudgetPayoutAndRefund", "Product-link attribution and payout/refund regression; original-rate and recovery rules now approved and covered by the additional tests below")
    relate("RF35 RF36", "AffiliateAutomaticallyReleasesOnlyNetValidMoneyAfterProtectionAndNeverWaitsForRemittance", "Approved seven-day policy; verifies refunds before/after release and no remittance prerequisite")
    relate("RF35 RF36", "PartialAffiliateRefundLimitsPaidAllocationAndLaterFullRefundCreatesRecoverableDebt", "Partial refund, actual payout allocation, later clawback debt and recovery from new earned income")
    relate("RF35", "AffiliatePlacementSnapshotSurvivesRankProductCapBudgetAndEnablementChanges")
    relate("RF35", "LegacyAffiliateEvidenceCanBeRestoredAfterPartialRefundWithoutRepeatingRewardsOrShopAccrual")
    relate("RF37-39", "ShippingPassThroughIsNotAPlatformExpense", "Confirmed voucher contribution retained; admin executes refunds manually")
    relate("RF37", "PublishedCustomerReturnFeeReducesActualRefundOnceWithoutChangingOriginalMerchandiseReversals", "Conditional published-policy and advance-disclosure evidence; no automatic refund execution")
    relate("RF38 RF39", "FaultRefundsFullOriginalShippingOnceEvenForPartialGoodsWithoutChargingAnUnconfirmedQuote", "Confirmed full original customer shipping once; admin confirms manual reimbursement; not every carrier fault permutation")
    relate("RF38", "VerifiedShopFaultCreatesOneDebtAndFutureSettlementRecoversItWithoutReducingFeeRevenue")
    relate("RF38", "CorrectingLegacyShopLiabilityNeverInventsARefundWithoutAnOriginalWalletDebit")
    relate("RF40", "ClosedShippingMonthKeepsOriginalCostAndReceivesOnlyLinkedOpenPeriodInvoiceAdjustment", "Shipping correction proven; general late refund/bank result in a locked period remains unsupported")
    relate("ON13 ON26", "ProviderHeldRefundPreservesGrossAndSuccessfulRefundWithoutInventingBankCash", "No provider remittance/fee account workflow; only prevents fabricated bank cash")

    unsupported = set(expand("ON09 ON13 ON27 ON28 ON29 ON30 COD29 RF02 RF08 RF09 RF13 RF14 RF15 RF40"))
    policy: set[str] = set()
    exact = set(expand("ON08 ON11 COD15 COD18 COD24 COD25 RF21 RF22 RF35 RF36"))
    rows = ["# Evidence matrix — all 100 requested cases", "", "Generated from the complete user specification and real TRX outputs by `scripts/finance_audit_report.py`. This script performs no database or network operations.", "", "PASS_DOMAIN means the listed domain behavior was executed successfully, not that a disabled payment provider was tested live. PARTIAL means related passing tests do not prove the entire numbered case. UNSUPPORTED and POLICY_PENDING must never be counted as passing.", "", "See [ownership, event dates, amounts, states and limitations](finance-lifecycle-2026-12-02.md). Amounts below use original test fixtures, not production balances.", "", "## Executed runs", "", "| Result file | Passed | Failed | Other |", "|---|---:|---:|---:|"]
    for name, counts in runs:
        rows.append(f"| {name} | {counts['Passed']} | {counts['Failed']} | {sum(counts.values())-counts['Passed']-counts['Failed']} |")
    rows.extend(["", "## Numbered cases", "", "| Case | Requested scenario | Status | Exact related test evidence | Boundary |", "|---|---|---|---|---|"])
    status_counts = Counter()
    for code, description in cases.items():
        tests = mapping[code]
        outcomes = [outcome for test in tests for _, outcome, _ in evidence.get(test, [])]
        status = "UNSUPPORTED" if code in unsupported else "POLICY_PENDING" if code in policy else "NOT_EXECUTED" if not outcomes else "FAILED_EVIDENCE" if "Failed" in outcomes else "PASS_DOMAIN" if code in exact else "PARTIAL"
        status_counts[status] += 1
        links = []
        for method in tests:
            filename, line = methods[method]
            counts = Counter(outcome for _, outcome, _ in evidence.get(method, []))
            result = ", ".join(f"{key}:{value}" for key, value in sorted(counts.items())) or "not executed"
            links.append(f"[{method}](../../BCOBCA.Tests/{filename}#L{line}) ({result})")
        boundary = notes.get(code, "Full numbered scenario still needs explicit end-to-end acceptance evidence" if code not in exact else "Verified domain behavior; isolated PostgreSQL and fake external adapters")
        rows.append(f"| {code} | {description.strip()} | {status} | {'<br>'.join(links) or 'No dedicated supported workflow/test found'} | {boundary} |")
    rows.extend(["", "Case totals: " + "; ".join(f"{key}={value}" for key, value in sorted(status_counts.items())) + ".", "", "## Monetary acceptance evidence", "", "These named tests contain actual input setup, executed service calls, period queries and exact monetary assertions. A passed TRX result proves those assertions; it does not supply evidence for cases marked partial. Test code links above are the reproducible steps.", "", "| Test family | Inputs and steps | Expected and asserted actual on pass | Period |", "|---|---|---|---|"])
    rows.extend([
        "| CollectionHistory/internal delivery | P=100000; internally delivered, no collection; then record collection 30000; return/add replacement shipment | Gross 0 then 30000; receivable 30000; bank incoming 0; original collection ID/date unchanged | Original CollectedAt |",
        "| PaymentPeriods/shipping | Goods 95000; fee 42900; shipping voucher 0/30000/42900; record authenticated collection, then later settle | Customer COD 137900/107900/95000; online 0; bank incoming 0; no repeated collection | Original collection period, not wallet period |",
        "| PaymentPeriods/online | Capture 142900 before delivery; transition PAID → PARTIALLY_REFUNDED → REFUNDED | Gross 142900 stays; COD 0; no receipt and no bank incoming invented | PaidAt, with Vietnam midnight boundary cases |",
        "| EconomicPeriods/earned | Gross 100000; original fee 5000; platform subsidy 10000; deliver previous month, settle this month or not yet | Previous fee 5000, subsidy 10000; current fee/subsidy 0; no additional economic event on settlement | Earned paid delivery, independent 168h release |",
        "| EconomicPeriods/partial collection | Prior collected 30000, later 70000, payment 100000 | Prior fee 0 before and after later collection; later fee 5000 | First date total actual collection reaches obligation |",
        "| EconomicPeriods/excess collection | Prior fully collected 100000; later replacement collects 50000 | Prior fee remains 5000; later fee 0 and actual additional collection 50000 remains visible | First threshold crossing is immutable |",
        "| EconomicPeriods/refund adjustment | Original fee 5000 and subsidy 10000; next-period original-linked refund allocation fee 2500, subsidy 5000 | Original period retains 5000/10000; later period -2500/-5000; settlement still pending | Separate original and adjustment periods |",
        "| CollectionHistory/provider refund | Online paid 100000; provider successfully refunds 100000; no platform receipt or proven bank transfer | Gross 100000, successful refund 100000, platform bank outgoing 0 | Capture and refund execution dates independently |",
        "| Vouchers/original funding | Goods 1000000; combined discount 150000; platform subsidy 50000; customer 850000; fee rate 10% | Shop gross 900000; fee 90000; shop net 810000; platform voucher cost 50000, not fee reduction | Original paid-delivery period; refund adjustments separately |",
        "| Transfers/unknown or failed | Reserved withdrawal/refund; external unknown, then proven failure/success; repeat confirmation | Unknown retains obligation/reserve; verified success posts cash once; failure releases only eligible reserve; no overspend | Actual execution timestamp, not request creation |",
        "", "## Remaining acceptance work", "", "The matrix is intentionally not all green. Dedicated tests and approved business rules are still required for unsupported/partial cases, excess-payment closing obligations, true grouped online payment, provider remittance/fees/chargebacks, exchange economics, closed periods, signed COD corrections and the complete cancellation-fault matrix. The user has approved proportional fee reversal at successful refund and placement-snapshot Affiliate commission with seven-day waiting/automatic release/clawback; these are implemented, not pending policy decisions. No real gateway, GHN bank remittance, refund or transfer was executed by this audit.",
    ])
    OUTPUT.write_text("\n".join(rows) + "\n", encoding="utf-8")
    print(f"Wrote {OUTPUT.relative_to(ROOT)}: {len(cases)} cases; {dict(status_counts)}")


if __name__ == "__main__":
    main()
