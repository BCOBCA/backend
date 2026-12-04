# Annual vouchers: minimum spend twice face value

User confirmed annual voucher redemption minimum2x face value (100k voucher /200k order). Monthly Top minimum remains0. Reward face values/quantities, annual count thresholds, qualification protection and one-winner rules remain unchanged.

Defaults now use2x; separate REFERRAL-RANK2-* private templates avoid mutating original template terms. Annual program configuration reads and hydrated reward snapshots expose2x. New ANNUAL_RANK voucher issuance enforces2x of the saved reward face value, including pending grants created under the former condition. Already-issued voucher records and historic results remain untouched. Legacy RANK grants retain their saved terms. Admin bundle selection/preview uses the same2x policy; monthly previews remain0.

Frontend also compacts both tables, restores original AffiliateRankIcon artwork and replaces inline annual voucher conditions with ReferralRankVoucherDialog. Popup shows complete voucher conditions, scrolls on mobile, closes by button/backdrop/Escape, restores focus and leaves row heights unchanged.

Verification: pure default regression failed against prior5x, then .NET10 build and8 focused backend default/delivery/template/annual cases passed. Tests distinguish monthly0 / annual2x, preserve template snapshot amount/scope/level, verify independent warehouse issuance and retries. Frontend117 files/603 tests passed; Admin90 tests passed; TypeScript/lint passed for both. Real isolated browser confirmed520px desktop dialog,358px inner dialog at390px viewport, no page overflow, unchanged93px annual rows, original filled rank art, and Bronze voucher20k/40k plus30k/60k conditions. Source only; no commit, production migration/deployment/publication, or historical-voucher rewrite.

Artifacts: .local/referral-rank2-*, .local/referral-rank-popup-*, .local/referral-annual-results/referral-rank2.trx. Owned QA services stopped after verification.
