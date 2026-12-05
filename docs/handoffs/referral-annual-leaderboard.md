# Public annual referral standings

- `ReferralService.LeaderboardAsync` now accepts `ANNUAL_RANK` and delegates to the existing annual `LeaderboardPage` path. DTO, pagination, live unique-rank allocation and closed snapshot behavior are unchanged.
- Regression in `MarketplaceFinanceFlowTests.ReferralSingleRank.cs` compares public live/closed standings with admin results, checks pagination, anonymous access and off-page personal entries including an unranked member.
- Tested with workspace .NET 10 SDK and isolated PostgreSQL on 55433. Companion frontend displays positions, members, valid annual referrals and assigned Rank.
- Deploy alongside frontend; the currently hosted API retains the old annual rejection until updated. No schema or reward-allocation change.
