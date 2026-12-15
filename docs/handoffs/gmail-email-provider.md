# Gmail API sender

Optional provider only. The owner subsequently selected Resend as the default again. No Google mailbox/subscription or authorization is required for the active Resend provider.

## Intent and owner prerequisite
The owner selected Google delivery and intends to send as `mxh@baochi.online`. They confirmed this mailbox does not exist yet and requested mailbox creation guidance later. This change prepares the backend; it cannot create an inbox or grant Google access automatically.

To use that exact address, create its Gmail mailbox in Google Workspace for the domain and complete Google's domain/mail setup. A regular Google sign-in account using a non-Google email is not automatically a Gmail mailbox. An alternative is an existing Gmail account or an already accepted Gmail send-as alias. Custom-domain Workspace setup requires DNS/domain ownership even though the backend may keep its onrender.com URL. No Workspace subscription, DNS edit or mailbox creation is performed here.

## Backend settings
```dotenv
Email__Provider=Gmail
Email__From=BCOBCA <mxh@baochi.online>
Email__Gmail__ClientId=
Email__Gmail__ClientSecret=
Email__Gmail__RefreshToken=
```

Fill the last three values only after the actual sender mailbox exists and the owner grants `https://www.googleapis.com/auth/gmail.send`. Keep every credential server-side in ignored `backend/.env` and Render Environment. Do not put them into EXPO_PUBLIC variables, URLs, logs or commits. A Google login client ID/ID token or normal Gmail password is not a sending authorization.

## Authorization, when the mailbox is ready
1. Enable Gmail API in Google Cloud. Create a dedicated OAuth web application client for server email; do not change buyer/seller sign-in scopes or client credentials.
2. Configure its consent audience and the `gmail.send` scope. If testing, add only the owner mailbox as a test user.
3. To obtain a refresh token manually, use Google's OAuth 2.0 Playground with **Use your own OAuth credentials** and the dedicated mail client. Register `https://developers.google.com/oauthplayground` as that client's redirect URI. Authorize only `gmail.send` while signed into the sender mailbox, and exchange the authorization code. Keep the resulting refresh token in the backend settings above. Do not use Playground's shared client credentials for an unattended application.
4. Apps in OAuth **Testing** with Gmail scopes receive refresh tokens that expire after seven days. Plan the proper Production/Internal audience and any Google verification or Workspace admin approval needed before relying on unattended delivery. Refresh tokens can also be revoked; reauthorization may be necessary.
5. Copy the same backend settings into Render Environment, deploy the backend, then test one real recovery email and confirm delivery. Local .env edits do not update Render. Switching provider requires no additional database migration; the existing recovery migrations remain required.

## Implementation contract
The sender exchanges the owner's refresh credential at `https://oauth2.googleapis.com/token`, then sends UTF-8 MIME encoded as base64url to `https://gmail.googleapis.com/gmail/v1/users/me/messages/send`. A mail send has one ten-second overall deadline and no automatic retry that could duplicate delivery. Responses must contain valid credentials and an accepted message ID. Provider error bodies are not exposed; caller cancellation propagates. The existing IAccountEmailSender, buyer/seller recovery endpoints, limits and single-use tokens are unchanged. Explicit SMTP configuration remains available for a future VPS, with no automatic fallback.

## Validation and limits
After restoring Resend as the selected provider, all 42 focused Resend/Gmail sender, configuration and auth-cookie tests pass, including 19 Gmail cases. Gmail tests exercise Google token exchange, the production Vietnamese subject with RFC 2047 folding, MIME/body encoding, rejection, malformed replies, header injection, missing settings and cancellation. Build and diff checks pass. The local environment selects Resend with an empty API key awaiting secure entry. Gmail remains optional; no real OAuth credentials or mailbox exist yet. No email was sent, production state changed, or commit created.

## Sources
- https://developers.google.com/workspace/gmail/api/guides/sending
- https://developers.google.com/workspace/gmail/api/reference/rest/v1/users.messages/send
- https://developers.google.com/workspace/gmail/api/auth/scopes
- https://developers.google.com/identity/protocols/oauth2/web-server
- https://developers.google.com/identity/protocols/oauth2#expiration
- https://developers.google.com/oauthplayground/
- https://render.com/docs/free
