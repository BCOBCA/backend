# Google login for FE and Seller

## Objective and confirmed scope

Add Google sign-in to both buyer FE and seller on web, Android and iOS. The user has no Google OAuth Client IDs yet: implement the integration, example settings and setup instructions; keep it unavailable until configured. Preserve existing password login, session cookies/token storage, authorization and commerce logic.

## Account behavior (confirmed by user)

- A first Google login may create an account using the existing registration/provisioning path. Buyer gets Customer; a new seller signup uses existing seller provisioning. No Admin/BrandOwner role is assigned.
- Identify returning users by Google's stable `sub`, never by an unverified client-supplied email.
- When an unlinked Google identity uses an existing account email, require that account's password once before binding it. Never silently merge accounts. Password recovery remains available.
- Previously blocked/deleted accounts remain blocked. Existing account roles and shop restrictions remain authoritative. Existing customers enter seller onboarding through its existing flow.
- Referral/device metadata is preserved when creating a new account, and is never rewritten on later login.

## API and persistence

- Backend verifies Google signature, issuer, audience, expiry and verified email with Google's .NET authentication library.
- Add one nullable unique Google subject on Account through an additive migration; no historical backfill or application database migration during implementation.
- A rate-limited, origin-checked Google endpoint accepts only the Google ID token, application context, optional password for explicit linking and existing registration/device metadata. It returns either a link-password requirement or the existing session envelope.
- Reuse web HttpOnly refresh cookies and native token transport. Never persist/log Google tokens or accept client-supplied roles.

## Client approach

- Web uses Google Identity Services and a Google-rendered button, with no client secret.
- Android/iOS use a native Google sign-in SDK compatible with current Expo, with a separate web implementation so native modules are excluded from web bundles.
- Keep busy/cancel/error handling, prevent duplicate submission, preserve post-login navigation (product, affiliate and chat) and seller initialization.
- Document Google Cloud web/iOS/Android clients for both apps, Android SHA fingerprints, bundle IDs, origins and native development builds. Expo Go is not the native test target.

## Structure and conventions

- Backend: Auth DTOs/service/controller, Google verifier interface/implementation, Account configuration and migration, focused tests.
- Each client: auth Google components/platform adapter, existing API/session integration, app config and environment examples, focused tests.
- Follow current small service/DTO conventions, e.g. `Task<AuthResult> LoginAsync(LoginRequest input, CancellationToken ct)`; add localized Vietnamese UI messages.

## Ordered implementation and checks

1. Test token validation, account creation/linking, blocked accounts and session response, then implement Backend and migration.
2. Implement buyer Google UI + API/session integration with mocked provider tests and existing navigation coverage.
3. Implement seller provider UI + existing session/store loading with role/onboarding checks.
4. Verify web builds, native platform/config/type paths, tests, TypeScript, lint and isolated browser behavior; add setup/handoff documentation.

Commands (workspace root unless stated):

- `.\.tools\dotnet\dotnet.exe test backend/BCOBCA.Tests/BCOBCA.Tests.csproj --filter "FullyQualifiedName~GoogleAuth" -m:1 /nodeReuse:false` with the isolated test database environment.
- In each client: `npm.cmd test -- --pool=threads --maxWorkers=2 tests/google-auth.test.tsx` (adjust exact test filenames when split).
- In each client: `npm.cmd run typecheck`; `node_modules/.bin/eslint.cmd app src`.
- In each client: `node node_modules/expo/bin/cli export --platform web --max-workers 2` to a local verification directory.

## Boundaries and acceptance

- Add only necessary authentication dependencies/configuration and additive persistence. Do not modify orders, money, role policies or admin login.
- Do not create a Google Cloud project, publish builds, apply app migrations or commit credentials automatically.
- Invalid/expired/wrong-audience/unverified identities cannot obtain a session. Repeated login does not duplicate accounts, wallets, membership or stores.
- Both apps compile on web with native code isolated. Native integration includes actual SDK/config paths and tests, but real Google sign-in and native device validation require configured client IDs and platform builds.
- Before concluding, record exactly what was tested and what still requires Google credentials/device setup.

## References

- https://developers.google.com/identity/sign-in/web/backend-auth
- https://developers.google.com/identity/gsi/web/guides/overview
- https://docs.expo.dev/guides/google-authentication/
