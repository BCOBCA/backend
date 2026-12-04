# Annual referral ranks: one winner per rank

User clarification 2026-12-04 supersedes the unlimited annual recipient rule in earlier reward-bundle documents. Monthly Top50, qualification, bundle contents, private voucher warehouse and notifications retain their behavior.

Order annual standings by valid count descending, achieved-at ascending, stable user ID ascending. For each person choose the highest unoccupied rank whose minimum is met. Each rank has at most one person; each person one rank. Unreachable ranks remain empty. 800/700/650 => Diamond/Platinum/Gold. If the best count is599, Diamond remains empty and that person can get Platinum. A sixth person receives no annual bundle even above600 if all ranks are occupied.

ReferralProgramRules.AnnualPlacements is shared by annual Entries. Personal Me, paged Admin results, forecast and closure use those assignments. Personal awards are no longer derived solely from count thresholds. Closed snapshots are preserved. There is no new schema migration. Annual program MaximumParticipants=0 still means no registration admission gate; it does not describe the number of rank prizes.

FE/Admin copy and full referral policy now describe scarcity, descending assignment, minimum thresholds and provisional standings. Personal FE displays annual standing position and describes thresholds as necessary conditions, without promising promotion solely by reaching the count.

Validation: .NET10 build;22 annual/monthly/bundle/review tests passed, including four pure cases for599/600, fallback, sixth exclusion and single Bronze; integration covers tied seven-count owners, six candidates, live versus closed rank equality, exactly five grants and ten private warehouse units. FE full run had598 passed with3 obsolete-copy expectations; after updating those expectations and the policy regression, all16 affected tests passed. FE/Admin TypeScript and changed-file lint passed; Admin90 tests passed. Browser policy at1440px and320px has no horizontal document overflow, contains599 and the descending800/700/650 example, and contains no unlimited-rank claim.

No production publication, migration, deployment or commit. Isolated QA used existing bcobca_referral_preview:55467; owned API/Metro were stopped after verification. Test artifacts: .local/referral-single-rank-*, .local/referral-annual-results/referral-single-rank.trx.
