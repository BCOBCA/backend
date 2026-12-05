# Manual referral award approval

## Behavior
Policies store voucher definitions and frozen terms. Creating, editing or publishing a policy never creates recipient vouchers. Period closure freezes recipients/results and creates grants in AWAITING_APPROVAL. No Voucher or UserVoucher exists for these grants until an active Admin/SuperAdmin explicitly reviews and approves the closed period.

Approval records ApprovedByAccountId and ApprovedAt on existing grant rows and moves newly approved grants to PENDING. The worker can issue only PENDING rows with both fields populated. Failed approved grants can be retried; retry preserves original approval. Historical unapproved PENDING/FAILED grants cannot issue through the worker or retry endpoint until approval. Existing issued vouchers remain intact.

## API
All routes require active Admin/SuperAdmin under `/api/admin/referral-management`.

- `GET /award-periods?periodType=&month=`: newest 120 CLOSED periods, each `{id,month,periodType,status,revision,policyVersion}`. Includes zero-grant periods.
- `GET /award-preview?periodId=GUID`: `{periodId,month,periodType,revision,status,grantCount,recipientCount,totalValue,approvedGrantCount,awaitingApprovalCount,grants}`. Grants reuse ReferralGrantDto and include frozen reward lists, recipients, result position/rank and optional approval metadata.
- `POST /award-approvals`: `{periodId,expectedRevision,expectedGrantCount,expectedTotalValue}`; returns the preview after approval. Zero grants, open periods, mismatched counts/values/revisions and review-held rewards are rejected. No recipient/reward configuration is accepted in the approval request.

Approval uses a serializable transaction, checks each grant against its positive frozen result, increments the period revision and audits APPROVE_REFERRAL_AWARDS with actor/time, reviewed totals and exact grant IDs. Repeated confirmation is idempotent and does not retry failed grants or issue vouchers itself. Competing transactions preserve a single committed approval; a conflict requires refreshing/retrying confirmation.

## Migration and verification
`20261205110000_RequireReferralAwardApproval` follows `20261205100000_InlineReferralRewardDefinitions`. It adds nullable approval actor/time, an actor FK and paired-null constraint. Existing unapproved PENDING grants become AWAITING_APPROVAL; no approval is fabricated. A downgrade refuses to erase approval audit evidence. No detail tables were added; reward definitions remain JSONB.

Focused tests are in MarketplaceFinanceFlowTests.ReferralAwardApprovals.cs: inline annual/monthly preset closure creates no recipient vouchers, explicit approval gates issuance, repeated confirmation/issuance is idempotent, stale review inputs are rejected, legacy pending/failed grants cannot bypass approval, retries retain approval, competing approvals audit once, and migration preserves queue safety and approval evidence.

Focused manual approval verification: 4/4 passed in isolated output .local/referral-approval-tests-final. Applied inline and approval migrations only to isolated localhost:55433/admin_referral_ui_check after root stopped its older QA worker; EF reports no pending model changes. Existing issuance regression scenarios now explicitly preview and approve closed grants through the public service workflow before exercising delivery/retry behavior.

Full referral regression after explicit-approval adaptation: 55/55 passed (5.05 minutes), including historical annual/monthly delivery, retry rollback, private voucher histories, finance, inline definitions and all four manual approval tests.

Additional policy transition/catch-up/amount/snapshot/migration regression after approval adaptation: 13/13 passed (1.69 minutes), using the same final isolated build.

Held-only review correction: REVIEW_REQUIRED is checked before the already-approved replay shortcut. Focused held-only rejection and approved replay/issuance regression: 2/2 passed after the enrollment-removal model snapshot was generated; no approval/audit/voucher is created for held-only periods.
