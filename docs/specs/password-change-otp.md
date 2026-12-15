# Password change with email OTP

## Objective and contract
Authenticated buyer changes a password only after proving the current password and entering the emailed OTP. The existing POST /api/auth/change-password becomes the request phase: {currentPassword,newPassword,confirmPassword} -> 202 {challengeId,expiresAt,maskedEmail} in the existing response envelope. POST /api/auth/change-password/confirm accepts those same credentials plus {challengeId,code}, and changes the password atomically only after verification. Both endpoints require authorization and existing auth rate limiting. There is no direct-change bypass.

Keep the existing 12–128 character upper/lower/digit password policy. Wrong current password, weak/mismatched passwords, unavailable account/email/configuration cause no email and no password change. Request success opens the FE OTP dialog; email failure leaves the form open. OTP expires after 10 minutes, allows 5 failed attempts, has a 60 second resend cooldown, and is single use. Changing the input credentials, account, email or current password hash invalidates the challenge. Success revokes refresh sessions and all outstanding recovery/change challenges, clears client credentials, and returns to login.

## Architecture and boundaries
Reuse AccountActionTokens with distinct CHANGE_PASSWORD_CODE action, existing xmin concurrency protection and serializable transactions; no schema migration or dependency. Store only an HMAC binding challenge/account/email/current password hash/new password digest/code. Credentials travel over the existing authenticated transport and stay in component memory during OTP confirmation; never persist or log passwords/OTP. No Google or mail provider changes, production DB edits, real email sends, deployment or automatic commit.

## Ordered slices / validation
1. Add backend DTO/interface contract and failing PostgreSQL tests: old password refusal, send-only request, OTP completion, attempts, expiry, resend, binding, failure, replay and concurrent completion. Implement request and confirmation in a partial AccountSecurityService; controller uses existing ApiResponse and Authorize conventions.
2. Add failing FE flow tests, implement isolated change-password state machine, then build responsive card and accessible OTP Modal. Match supplied split pink/white card, red actions, three visible-toggle fields, live strength indicator and policy checklist; reuse the established red lock illustration. Existing forgot/reset routes retain behavior.
3. Verify focused backend auth/recovery tests against isolated localhost PostgreSQL port 55433 only; run FE tests, typecheck, changed-file lint, and synthetic browser flow at 320/768/1024/1440. Review and record limits in handoff.

Commands: backend `../.tools/dotnet/dotnet.exe test BCOBCA.Tests --no-restore --filter "FullyQualifiedName~PasswordChange|FullyQualifiedName~PasswordRecovery|FullyQualifiedName~AuthCookie" -m:1 /nodeReuse:false`; frontend `node node_modules/vitest/vitest.mjs run`, `npm run typecheck`, `npx eslint src/components/auth/PasswordChangeForm.tsx src/features/password-change.ts src/screens/PasswordScreen.tsx`.

Code style: existing C# partial services/records, explicit BusinessException validation and async store transactions; TypeScript typed flow state and React Native components with StyleSheet. Tests use xUnit with synthetic IAccountEmailSender and Vitest with synthetic API responses. No unresolved product questions; reuse existing logout-after-change behavior.
