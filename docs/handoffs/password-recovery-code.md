# Email-code password recovery

Current default email provider: Resend HTTPS API. Gmail API remains an optional provider; see `gmail-email-provider.md` only if selecting it explicitly.

## Delivered
Buyer FE and Seller now use email -> six-digit email code -> new password plus confirmation -> login. Unknown/inactive/deleted email is rejected explicitly as requested. No session is issued by recovery.

`POST /api/auth/forgot-password` with `{email,useCode:true}` returns `{challengeId,expiresAt}` after the sender accepts the mail. `POST /api/auth/password-reset/verify-code` accepts `{email,challengeId,code}` and returns `{resetToken}`. `POST /api/auth/password-reset/complete` accepts `{token,newPassword,confirmPassword}`.

Codes are random, HMAC hashed with the existing JWT signing key and bound to a challenge ID. Codes expire in 10 minutes, lock after five wrong attempts and allow resend after 60 seconds. Requesting a new code invalidates previous codes/reset grants. Serializable transactions/xmin protect concurrent verification and consumption. Grants are random 256-bit secrets stored only as hashes, expire after 10 minutes and cannot be used by the legacy reset endpoint. Completion enforces confirmation and existing password policy, revokes refresh families and consumes all outstanding recovery actions. Legacy reset links and email verification still work with the injected email sender.

## Deployment prerequisites
1. Back up the target database. Apply additive migration `20261215021425_AddPasswordRecoveryAttempts` before deploying the new API. It adds only `AccountActionTokens.FailedAttempts` with default 0. The preceding Google identity migration must also be applied if pending. No production migrations were applied by this implementation.
2. Verify the sending domain in Resend, then add these settings locally and in Render Environment:

   ```dotenv
   Email__Provider=Resend
   Email__From=BCOBCA <mxh@baochi.online>
   Email__ResendApiKey=
   ```

   Resend sending requires domain verification, not a paid Google Workspace mailbox. Add the exact records shown in Resend Domains. The old local key was deleted at the owner's request and cannot be restored from source control; re-enter it securely in backend/.env and Render Environment. Do not commit credentials or put them in EXPO_PUBLIC variables. Missing configuration or rejected delivery produces an error and no usable challenge. Until domain verification is complete, onboarding@resend.dev can send test mail only to the account owner's registered address.
3. Restart/deploy the API and both clients together. Local `.env` edits do not update Render.
4. For a future VPS, retain Resend or select the optional Gmail API/SMTP provider. SMTP uses the `Smtp__*` settings in `email.env.example`. Render Free blocks ports 25/465/587, so Gmail SMTP is unsuitable there. Existing `App__PublicUrl` remains required only for legacy email links/verification, not OTP recovery.
5. Migration command from `backend`, after verifying the connection points to the intended target: `dotnet tool restore`, then `dotnet ef database update --project BCOBCA.DAL --startup-project BCOBCA.API`.

## Validation
- Resend restoration: all 42 focused sender/configuration/auth-cookie tests pass, including successful Resend requests and rejection of failed or malformed provider responses. No live delivery or Render configuration changes were performed.
- Backend: 78 auth/security/registration/Postgres-flow tests pass on isolated localhost PostgreSQL port 55433, including 14 new recovery/email sender tests, failed sends, cooldown, expiry, wrong attempts, confirmation mismatch, replay, concurrent verification and legacy reset support.
- Buyer FE: all 779 tests pass; Seller: all 363 tests pass. Both TypeScript checks and ESLint pass.
- Browser with synthetic API/mail: full flow for both apps, Seller unknown email/wrong code/mismatched passwords, zero completion requests on mismatch, one completion on success, return to login, and no overflow on inspected mobile/desktop layouts. Buyer browser console has no errors/warnings.
- The first database attempt hit sandbox process/signal restrictions; restarting only the isolated test server outside the sandbox resolved it. No test database uses backend/.env credentials.
- Actual delivery is pending Resend key configuration and sending-domain verification; deployment and native device acceptance remain to be performed. No real mail sent or production database modified. Existing Google login/logout changes were preserved.

## References
- https://resend.com/docs/api-reference/emails/send-email
- https://resend.com/docs/dashboard/domains/introduction
- https://developers.google.com/workspace/gmail/api/guides/sending
- https://render.com/docs/free
- https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html
