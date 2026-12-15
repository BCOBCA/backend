# Gmail API email provider

Optional provider: the owner selected Resend as the active default again. This specification describes only explicitly selected Gmail delivery.

## Objective and acceptance
Use Google Gmail API over HTTPS for Render Free and a future VPS. Retain the IAccountEmailSender contract so buyer and seller email-code recovery and legacy verification/link delivery remain unchanged. The intended sender is `mxh@baochi.online`; the owner confirmed that this mailbox does not exist yet and asked to create it later. Actual delivery therefore remains pending mailbox creation and OAuth authorization.

## Contract and implementation
Set `Email__Provider=Gmail`, `Email__From` and backend-only `Email__Gmail__ClientId`, `Email__Gmail__ClientSecret`, `Email__Gmail__RefreshToken`. Require all settings before sending. Refresh an access token at Google's fixed HTTPS OAuth endpoint with standard form encoding, then send RFC MIME text as base64url in `raw` to `/gmail/v1/users/me/messages/send`. Check both responses before declaring mail accepted. Keep a single 10-second deadline, propagate caller cancellation, hide provider bodies/secrets and avoid automatic send retries.

Use the existing .NET 10 HttpClient integration and partial service convention; no new dependency, database migration, client change, public OAuth route or Google-login scope change. Encode Vietnamese subject/display name/body correctly and guard address/header injection. Do not silently fall back to another sender/provider. Explicit SMTP configuration remains supported for a future VPS.

## Ordered tasks and validation
1. Add focused failing Gmail provider tests for credential exchange, MIME, invalid/revoked credentials, API rejection/malformed responses, cancellation and header injection.
2. Implement Gmail support and change ignored local/example settings to the intended provider; preserve existing secrets without printing them.
3. Run focused sender/recovery/auth regression tests, review the diff and document mailbox/OAuth/deployment setup.

Commands (backend): `../.tools/dotnet/dotnet.exe test BCOBCA.Tests --filter "FullyQualifiedName~AccountEmailSender|FullyQualifiedName~GmailEmailSender|FullyQualifiedName~AuthCookie" --no-restore -m:1 /nodeReuse:false`. PostgreSQL recovery checks use only isolated localhost port 55433 if needed.

## Boundaries and operational limits
Do not create a paid Workspace account, change DNS, authorize a Google account, send real mail, deploy or commit automatically. A Gmail API sender must be an existing Gmail/Workspace mailbox or an already accepted send-as alias. Creating a custom-domain Workspace mailbox requires domain ownership/DNS verification; enabling Gmail API does not create a mailbox. Request only gmail.send. Owner-only authorization is separate from users' Google sign-in. OAuth Testing refresh tokens with Gmail scopes expire after seven days; production/internal setup must be addressed before relying on unattended delivery.

References: https://developers.google.com/workspace/gmail/api/guides/sending ; https://developers.google.com/identity/protocols/oauth2/web-server ; https://render.com/docs/free
