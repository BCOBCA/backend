# Shipping and return liability matrix ? confirmed 2 December 2026

This replaces the earlier draft. The user confirmed that successful delivery retains the existing voucher rule: customer pays shipping after vouchers, platform directly pays GHN. The platform funds exactly the applied shipping discount, not all successful deliveries automatically.

| Cause | Final liability | Required evidence / treatment |
|---|---|---|
| Successful delivery, no voucher | Customer pays full checkout shipping; platform pays GHN directly | No automatic subsidy |
| Successful delivery, partial/full shipping voucher | Customer pays remaining checkout shipping; platform funds applied voucher | Preserve original contribution and voucher allocation |
| Customer cancels before carrier handover | No charge when no service/actual fee occurred | Do not turn a quote into an invoice |
| Customer changes mind while shipping / refuses / unreachable | Platform bears actual outbound and actual return fees | Return service and charge must actually occur |
| Valid customer change-of-mind after delivery | Original shipping contribution unchanged; customer may bear actual return fee | Published applicable policy and advance disclosure required; refund deduction only within authorized customer amount |
| Shop wrong/missing/defective goods, wrong packaging or shop cancellation causing fees | Shop bears all related actual outbound/return fees | Finalized fault decision and evidence; recover eligible balance, shortage becomes debt against future settlement |
| Platform system/operational fault | Platform bears related actual costs | Finalized decision with traceable evidence |
| GHN loss/damage | Waiver/reduction/compensation under verified GHN contract result | Claim, approved compensation and actual bank receipt tracked separately; no automatic carrier waiver |
| Unknown fault | Unassigned pending responsibility | No automatic deduction; GHN actual invoice remains payable by platform |
| Actual weight/size surcharge or replacement shipment | According to verified cause and related responsibility | Preserve original and additional charges separately; no duplicate outbound fee |
| Later GHN fee reduction/refund | Linked adjustment to original charge | Keep original period; locked periods receive current-period adjustment |

## Money and time

Confirmed follow-up decisions: shop/platform fault reimburses all original customer-paid shipping once even for partial merchandise returns. Admin executes all refunds manually; approving an obligation is not cash out. Admin chooses the compensation beneficiary for each GHN case; no default platform ownership or advance payout is inferred.

Admin carrier monitoring has three groups: COD collected in the period; actual service/shipping fees and adjustments in the period; outstanding balances. Outstanding COD owed by GHN and service fees owed to GHN are separate, with their own opening and closing balances and drilldowns. Do not net them together. A quote awaiting an invoice is a monitoring item, never actual expense or bank cash.

The platform pays GHN independently of the final liable party. Keep actual outbound/return fees, platform/shop/customer responsibility, unassigned cost, shop recovery debt, GHN claims and paid GHN fees separate. Shipping, return and compensation never reduce platform fee revenue directly.

Occurrence, responsibility decision, carrier payment, shop recovery and compensation receipt have distinct effective timestamps. Replays must be idempotent. No settlement while customer complaints/returns remain unresolved. Do not invent return shipping without actual service. Closed-period figures are preserved with append-only linked adjustments.

Implementation follow-up (3 December): verified GHN failure reasons and structured admin case conclusions now drive automatic allocation of actual invoices. Admin classifies a case once; costs, shop debt and original-shipping refund entitlement are derived without re-entering amounts. Missing evidence and conflicting conclusions remain pending; money refunds are still manual. See `automatic-shipping-liability.md` and `../handoffs/automatic-shipping-liability.md` for source precedence, retries and reconciliation boundaries.

## Remaining evidence, not invented policy

The applicable published customer return policy/disclosure and GHN contract/evidence have not been supplied. The confirmed conditional rules can be implemented with evidence gates; they cannot be treated as proof that any particular customer already accepted a fee or that GHN approved compensation.
