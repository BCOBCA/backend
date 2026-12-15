# Google login: FE and Seller

## Implemented behavior

- Both apps have Google entry points for web, Android and iOS. Password login remains available. Google is unavailable until client IDs and the backend allowlist are configured.
- Google ID tokens are verified by `Google.Apis.Auth` on the backend: signature, issuer, audience, expiry and verified email. Only the provider subject is persisted, never the Google token.
- A new buyer gets the existing Customer registration path (profile, cart, membership, affiliate and user wallets). A new seller gets the existing seller registration/provisioning path. Referral/device metadata is retained where supplied.
- Existing email requires the existing account password once. The response `{requiresPassword:true}` issues no application session/cookie. A successful link is audited. Google subject remains unique and cannot replace another account's link.
- Returning login uses Google subject, even if the Google email changed; existing account email, roles, shop ownership and blocked/deleted status remain authoritative. An existing Customer opening Seller still uses the existing onboarding flow.
- `POST /api/auth/google` reuses the existing auth rate limit, Origin check and session transport: HttpOnly refresh cookie on web, native refresh response on mobile.

## Google Cloud setup (owner action)

1. Create a Google Cloud project (or use one project for both applications) and configure Google Auth Platform branding/audience. Configure only basic sign-in scopes. Add test users while the consent screen is in testing.
2. Create a **Web application** OAuth client for FE and another for Seller. Register the exact JavaScript origins, including scheme and development port: FE typically `http://localhost:8082`, Seller `http://localhost:8083`; also register `http://127.0.0.1:PORT` separately if used. Add the real production HTTPS origins. This implementation uses the Google Identity Services credential callback, so no backend OAuth code callback or client secret is needed.
3. Create Android OAuth clients for `com.bcobca.app` and `com.bcobca.seller`. Register the SHA-1 fingerprints for each relevant signing certificate (development, EAS/release and Play App Signing). Package + certificate configuration is required even though the native code supplies the **Web client ID** as the backend audience.
4. Create iOS OAuth clients for `com.bcobca.app` and `com.bcobca.seller`. Keep the bundle IDs in sync with each app's `app.json`.
5. Merge the entries in each app's `google-auth.env.example` into its local `.env` or deployment/EAS environment:

   ```dotenv
   EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID=YOUR_APP_WEB_CLIENT_ID.apps.googleusercontent.com
   EXPO_PUBLIC_GOOGLE_IOS_CLIENT_ID=YOUR_APP_IOS_CLIENT_ID.apps.googleusercontent.com
   ```

   FE and Seller should each use their own IDs. These are public identifiers; never put a client secret in a client environment. `app.config.js` preserves `app.json` and adds the native plugin + reversed iOS client URL scheme when the iOS ID is supplied. The local `plugins/with-google-signin-ios.cjs` inserts the Google URL callback into the Swift AppDelegate without replacing existing React Native deep links; Expo SDK 58's scene delegate forwards cold/warm URLs into that override. Android uses the explicit Web ID, so Firebase config files are not required for this integration.

6. Merge backend `google-auth.env.example` into the backend environment:

   ```dotenv
   Auth__Google__Enabled=true
   Auth__Google__ClientIds__0=FE_WEB_CLIENT_ID.apps.googleusercontent.com
   Auth__Google__ClientIds__1=SELLER_WEB_CLIENT_ID.apps.googleusercontent.com
   ```

   Keep the allowlist exact. Maintain the existing `Cors__Origins__N` entries for the real FE/Seller origins; Google origins do not belong in that application's CORS allowlist. Do not disable Origin checks.
7. Back up and apply `20261214085616_AddGoogleAccountIdentity` to the application database as a deployment step. It adds only nullable `Accounts.GoogleSubject` and its unique filtered index. This session only exercises migrations in an isolated test database.
8. Restart/rebuild clients after changing public environment variables. Build native applications with the included Nitro SDK and Expo development client; Expo Go cannot run this SDK. On macOS/iOS or an Android development environment, run `npx expo prebuild` after configuration changes, review generated native changes, then `npx expo run:ios` / `npx expo run:android`, or use your EAS development build workflow. Verify both cold-start and warm-start Google callbacks on devices.

## Manual acceptance after configuring real IDs

- Web: Google chooser, cancel, first signup, returning login, existing-email password link, wrong password, sign out/reload and multiple tabs.
- FE: login originating from product/affiliate/chat returns to the same intended destination; a new referral is recorded once.
- Seller: new account gets exactly one store; existing Customer uses onboarding; existing Seller retains store permissions; disabled account/store stays blocked.
- Android/iOS: signed development and release clients, Play Services absence on Android, cancellation, callback to the app, background/foreground, application session restore and logout.
- Check production HTTPS, correct CORS origins, cookies and CSP permits for Google Identity Services if a host-level CSP is present (`accounts.google.com/gsi/` script/frame/connect).

## Verification and practical limits

Focused backend auth/registration suite: **53 tests pass**, including the account-lock race regression. Google login reloads the tracked account inside its session transaction before checking blocked/link state. Full buyer FE: **773 tests pass**. Full Seller: **350 tests pass**. Both typechecks and ESLint pass. Web, Android and iOS JS/Hermes bundles export successfully for both applications. iOS config tests cover URL forwarding, preserving React Native deep links, idempotent generation and the reversed client scheme.

Isolated browser checks use a synthetic Google provider: duplicate credential callbacks submit once; existing-email linking, wrong password, successful linking, cancel and keyboard focus work for both applications. No page overflow at 320/768/1024/1440px; no console errors/warnings. Evidence: `.local/google-login-browser-results.json`, `.local/google-login-*-final-full.log`, `.local/google-auth-backend-final.log` and `.local/google-login-*-export`.

Provider tests mock Google; no real Google credentials were available. Native export is a bundle check, not Swift/Kotlin compilation or device acceptance.

No actual Google Cloud project was created, no production migration was applied and no native binary was signed/published. Passing JS bundles or mocked SDK tests is not a real Google/device acceptance test.

## Sources

- https://developers.google.com/identity/sign-in/web/backend-auth
- https://developers.google.com/identity/gsi/web/guides/overview
- https://docs.expo.dev/guides/google-authentication/
- https://react-native-nitro-google-sign-in.github.io/docs/setup/expo/
