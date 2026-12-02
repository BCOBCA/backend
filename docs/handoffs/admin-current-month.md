# Admin month reporting defaults

2026-12-02. See `docs/specs/admin-current-month.md` for contract details.

- `AdminDashboardController`: omitted start date means the first day of the end date's month; explicit dates unchanged.
- `AdminStoresController`: default `days=0` selects the current Vietnam calendar month. Service accepts 0/7/30; explicit rolling windows remain compatible. Overview statistics stop at tomorrow's Vietnam midnight; the month starts at day 1. Explicit order dates continue to affect only the listing.
- `AdminStoreService.SummaryAsync`: growth compares current store count to count before Vietnam month start. Admin label now says “so với đầu tháng”.

No schema or financial mutations. Regression coverage includes month-start precision, previous-month/future exclusions, retained rolling windows, growth baseline and controller dates. Both new store cases and the controller default case failed before fixing; 18 existing/new dashboard/store tests plus the controller regression passed afterward. Compiled through tests with repo .NET SDK, isolated PostgreSQL on :55433. Logs in workspace `.local/admin-current-month-green.log` and `.local/admin-dashboard-default-green.log`.

Deploy/run updated backend together with admin UI changes for `days=0`. No deployment performed.
