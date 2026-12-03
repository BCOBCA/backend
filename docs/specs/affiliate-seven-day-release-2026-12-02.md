# Affiliate waiting balance, original rates and automatic seven-day release

Approved by the user on 2 December 2026 during the lifecycle audit: freeze the Affiliate rate at placement; keep commission waiting during the seven-day protection period; only valid matured commission becomes withdrawable; proportional refunds recover commission and create debt when previously withdrawn. The user further explicitly requested a visible waiting balance.

## Contract

- Reuse AffiliateWallet.PendingBalance for waiting funds and AvailableBalance for withdrawable funds. Never include waiting funds in withdrawal spending power.
- At checkout, freeze per-line eligibility, rate, capped amount and rank identity from the attributed affiliate and original product settings. Later rank, product enablement, cap or budget edits cannot reprice an existing order.
- A paid successful delivery creates pending commission only, without platform bank cash and without officially earned Affiliate expense.
- At verified delivery +168 hours, automatically release valid remaining commission once, subject to unresolved return/dispute and financial-review checks. GHN bank remittance is not required. New income first offsets outstanding Affiliate debt.
- Preserve original pending/release/refund transactions. Refund before release reduces pending funds without reversing an expense that was never earned. Refund after release creates a separate expense reversal and recovers available funds/debt.
- Fee reversals remain proportional to original fee allocations and occur only when customer refund succeeds, per the user's newly confirmed choice.
- Existing earned commissions keep their stored original rates. Unaccrued legacy lines with no original Affiliate snapshot require evidence review; do not invent their original rate from current configuration.
- Preserve every existing bank transfer and historical wallet transaction. Migrations add nullable original snapshot fields only; no production backfill or wallet mutation.

## Implementation and validation sequence

1. Reproduce original-rate drift and premature approval/expense using isolated delivery fixtures.
2. Add nullable original rate/amount/rank fields to existing OrderItems, configure constraints and generate a reversible additive migration.
3. Freeze placement snapshots inside AffiliateSources capture; use snapshots during commission accrual.
4. Share seven-day eligibility between manual approval and the automatic worker; transfer pending to available atomically/idempotently and preserve debt recovery.
5. Report earned expense from released commission, not pending credits; display waiting/available explanations in Buyer Affiliate screens and approved policy content.
6. Validate rate changes during transit, before/after 168 hours, disputes, worker replay, no-remittance release, refund before/after release, insufficient available funds/debt, periods and migration rollback. Re-run backend/client checks on the final source.
