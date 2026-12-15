# Refresh sessions across the three web applications

## Cause and change
All three applications send credentials to one API host. A single bcobca_refresh name/path is shared across their browser origins; Partitioned cookies are partitioned by site, and navigator.locks only coordinates one origin. Signing in/rotating/logging out from one application could overwrite or delete another application's refresh cookie.

AuthController now derives bcobca_refresh_<24 hex chars of SHA256(Origin)> after existing origin validation. Login, Google, refresh, restore and logout consistently use the derived name. Native body transport, no-Origin compatibility, HttpOnly/Secure/SameSite/Partitioned/path/TTL, rotation/replay protections, role checks and JSON responses are unchanged. No automatic fallback from scoped browser cookies to the legacy shared cookie, which could silently adopt another account.

Buyer client avoids immediate repeated renewal of short-lived tokens and permits requests with still-valid access tokens after temporary proactive-refresh failure. Admin adds proactive renewal, retry backoff honoring Retry-After, valid-token fallback and active periodic maintenance retries instead of clearing the session on temporary network/server failures. Definitive rejection/malformed sessions continue expiring. Seller already had single-flight, proactive renewal, valid-token fallback and transient backoff; its client required no code change.

## Verification
- Cookie collision/legacy-adoption regressions failed before the controller fix. Cookie isolation, origin validation, native transport, Google cookie behavior, logout scoping and proxy/controller suite: 23 passed.
- Buyer full suite: 841 tests passed; Seller full suite: 372 passed; Admin full suite: 159 passed. Focused buyer refresh/lifecycle: 38; seller refresh/API/lifecycle: 40. New Admin tests cover offline recovery, valid-token fallback, Retry-After and preventing protected calls with expired tokens. Existing parallel refresh, identity-generation, logout and idempotency tests remain green.
- Buyer/Admin typecheck, scoped lint and web exports passed; whitespace checks passed. Seller source unchanged. No production browser credentials were used and no live session was created/revoked.
- Broader Google/rotation/account-role integration test run could not connect to its PostgreSQL dependency and was stopped; only the independent controller/proxy suite is confirmed. Full database integration acceptance remains pending.

## Deploy
Deploy backend and rebuild buyer/Admin with existing VPS environments. Seller receives isolation from the backend change without a new client build. All three browser origins must remain in Cors__Origins. Existing browser sessions need one sign-in after the cookie-name change; origins cannot safely inherit the shared legacy session. Refresh-token expiry, revocation, disabled accounts and removed permissions still require reauthentication. No DB migration, dependency change, commit/push or deployment was performed.

Unrelated pending complaint-detail (Admin), Affiliate popup/store-grid (buyer), and the existing untracked VPS handoff are preserved.
