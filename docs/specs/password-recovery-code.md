# Password recovery by email code

## Objective / acceptance
Buyer FE and Seller use email -> six-digit email code -> new password plus confirmation -> login. Unregistered/inactive/deleted email cannot receive a challenge. Existing accounts receive the code by mail; errors never pretend mail succeeded. This intentionally exposes registration status as requested.

## Contract
- `POST /api/auth/forgot-password` accepts `{email,useCode:true}` and returns `{challengeId,expiresAt}`. Without useCode, retain the legacy email-link contract.
- `POST /api/auth/password-reset/verify-code` accepts `{email,challengeId,code}` and returns a random `{resetToken}` usable only for password recovery completion.
- `POST /api/auth/password-reset/complete` accepts `{token,newPassword,confirmPassword}`. Matching passwords must satisfy existing 12–128 character/upper/lower/digit policy. Revoke all refresh sessions and outstanding recovery tokens; no auto-login.
- Auth rate limiting applies. Codes expire after 10 minutes, allow five wrong attempts, and have a 60-second resend cooldown. Requesting a new code replaces prior codes/grants; verification and completion are single-use and concurrency protected.

## Structure / style
.NET 10 security service/DTO/controller + existing AccountActionToken table with additive FailedAttempts column and xmin concurrency. Example: `Task<PasswordResetCodeResult> RequestResetCodeAsync(ForgotPasswordRequest input, CancellationToken ct)`.
Expo 58 clients reuse existing auth styling, localized accessible fields and a small testable recovery flow. Secrets stay in memory and are cleared on completion/unmount; no reset token in URLs/storage.

## Email and boundaries
Render Free defaults to Resend over HTTPS; Gmail API and VPS SMTP remain optional. Inject an account email sender and use HttpClient with request loggers disabled. Never log email codes, grants, passwords, provider credentials or connection strings. Do not send real mail, migrate production, commit secrets, deploy or change unrelated work. Default delivery requires a configured Resend key and a verified sending domain.

## Ordered tasks / checks
1. Write focused failing backend tests; extend DTOs, email sender and recovery logic, generate additive migration. Validate expiry, attempt limits, resend, mismatch, replay, blocked accounts, provider failure and refresh revocation against isolated PostgreSQL.
2. Write client recovery flow tests, implement FE and Seller forms; retain legacy reset links and existing change-password behavior.
3. Run backend auth/security suites, both full client suites, typecheck/lint and web browser checks with synthetic mail/API responses. Review diffs and add handoffs.

Commands: from backend, `../.tools/dotnet/dotnet.exe test BCOBCA.Tests --filter "FullyQualifiedName~PasswordRecovery|FullyQualifiedName~GoogleAuth|FullyQualifiedName~AuthCookie" -m:1 /nodeReuse:false` using only isolated loopback PostgreSQL port 55433; from each client `npm.cmd test -- --maxWorkers=2`, `npm.cmd run typecheck`, `node_modules/.bin/eslint.cmd app src tests`.

References: https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html ; https://render.com/docs/free ; https://developers.google.com/workspace/gmail/api/guides/sending
