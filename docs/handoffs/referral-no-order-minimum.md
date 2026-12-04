# No minimum order value for referral qualification

User clarification: referrals originate from a new registration with a link/code and qualify on a valid delivered order regardless of the configured order-value threshold. Seven-day protection, verified-account evidence, payment, unresolved dispute/refund and lifetime uniqueness checks remain. Rank count thresholds and owner-only voucher redemption minimum spend are separate and unchanged.

Removed MinOrderAmount comparisons from both QualifyOneAsync and closure backlog checks, including persisted old configurations. Modern program/configuration reads expose zero; ConfigureAsync normalizes the compatibility request field to zero. Retained the field/schema for API compatibility and historical legacy terms. No data migration or closed-result rewrite.

Product Affiliate source capture, amount calculation and settlement were audited: no configured minimum order value exists. No commission/wallet logic change required. Added a one-dong commission calculation regression and explicit policy wording; seven-day settlement remains.

Admin no longer allows setting referral order minimum or displays an inherited threshold. User policy removes both misleading unpublished-minimum placeholders and states the rule directly, independently of campaign publication. Voucher redemption conditions remain intact.

Regression first failed at qualification for a one-dong order against a persisted999999 threshold. The final regression also checks a six-day delivery stays pending, an eight-day delivery qualifies once, the actual order is selected and modern program minimum is zero. The legacy-lineage fixture now declares its historical qualification instead of relying on the removed annual threshold to force new qualification into a legacy period.

Verification: .NET10 build and93 backend referral/Affiliate regression tests passed, including the one-dong order and retained seven-day wait. FE601/Admin90 tests, TypeScript and changed-file ESLint passed; final policy clarification passed9 focused tests. Real isolated API/browser policy checks confirmed no order-minimum placeholders, the no-minimum rule and retained7-day protection; referral at320/1440px and Affiliate at1440px had no document overflow. Logs/TRX: .local/referral-no-min-tests.log and .local/referral-annual-results/referral-no-min.trx. Owned QA API/Metro stopped. No production migration/deployment or commit performed.
