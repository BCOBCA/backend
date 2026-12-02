# Admin store month defaults

2026-12-02: admin reporting defaults to the current calendar month in Vietnam.

Store detail accepts `days=0` for current calendar month, alongside existing `7`/`30` rolling windows. The HTTP default becomes 0; explicit older clients keep existing behavior. Month begins at 00:00 Asia/Ho_Chi_Minh on day 1 and ends at tomorrow's midnight for actual statistics. Explicit order date filters still override only the order listing period.

Store summary growth compares current total against stores created before this month's Vietnam midnight; frontend label is “so với đầu tháng”. Current total/status counts remain snapshots.

Dashboard HTTP requests without `from` start on the first day of the month containing `to` (today in Vietnam when omitted). Explicit caller dates retain their meaning.

Validation: isolated PostgreSQL tests for monthly summary growth, first-day boundary, previous-month exclusion, and retained rolling 7/30 behavior. No database changes or financial writes.
