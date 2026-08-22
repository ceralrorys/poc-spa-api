# Entra ID + React SPA + .NET API — POC handoff context

Paste this whole file into a new AI session to continue. It captures the goal,
architecture, the values I need to fill in, what's done, the code written so far,
and exactly where I'm currently stuck.

---

## Goal

Learn Microsoft Entra ID (Azure AD) auth hands-on by building a proof of concept:
a React single-page app that signs a user in and calls a protected .NET web API.
The learning focus is **tenant ID, client IDs, and API scoping** — how the pieces
map to config and to token claims. Everything runs locally; no deployment yet.

## Architecture (two app registrations)

- **poc-spa** — the React app. A *public client* (browser, no secret, uses PKCE).
  This is the caller / "who is asking".
- **poc-api** — the .NET API. The *resource* that exposes a scope and validates
  tokens. Never signs anyone in, has no redirect URI.
- **Entra ID** — the only thing that mints and signs tokens. The SPA requests
  tokens; the API validates them. Neither app issues tokens.

Two separate token requests, because a token names exactly one audience:
- `loginRequest` (scope `User.Read`) → signs in, yields ID token + Microsoft Graph token.
- `apiRequest` (scope `api://<API_CLIENT_ID>/Tasks.Read`) → yields the access token
  for poc-api. Only THIS token goes to the .NET API.

Bundling both scopes into one request fails — Entra issues one token per audience.

## The four values (FILL THESE IN — copy from the Entra portal)

| Label            | Where it comes from                              | Where it's used                                        |
|------------------|--------------------------------------------------|--------------------------------------------------------|
| `TENANT_ID`      | Directory (tenant) ID, same on both registrations| SPA `authority`; API `iss` check                       |
| `API_CLIENT_ID`  | poc-api → Overview → Application (client) ID      | Inside the scope string; becomes token `aud`; API config|
| `SPA_CLIENT_ID`  | poc-spa → Overview → Application (client) ID      | SPA `clientId` (who is calling)                        |
| `API_SCOPE`      | `api://<API_CLIENT_ID>/Tasks.Read`               | SPA `apiRequest.scopes`                                |

MY ACTUAL VALUES (fill in before continuing):
- TENANT_ID = ____________________
- API_CLIENT_ID = ____________________
- SPA_CLIENT_ID = ____________________
- API_SCOPE = api://____________________/Tasks.Read

Note: "Application (client) ID", "app ID", MSAL's `clientId`, and the token's `aud`
are all the same guid — the thing that matters is WHICH registration it came from.
"Object ID" is a different, internal id — never used in auth flows, ignore it.

Every token claim the API checks is Entra echoing back a validated input:
- `iss` = TENANT_ID (which directory issued it)
- `aud` = API_CLIENT_ID (minted for this API specifically)
- `scp` = Tasks.Read (the granted permission)

---

## Progress

- [x] **Step 1 — Register poc-api.** Single tenant. No redirect URI (APIs are
      resources, not clients). Saved API_CLIENT_ID + TENANT_ID.
      - Detour: personal gmail Microsoft account had NO tenant/directory, so
        "New registration" was blocked. Fixed by signing up at
        azure.microsoft.com/free, which auto-creates a default directory and
        makes the account Global Admin. (The M365 Developer Program path no
        longer works for personal accounts — it now needs a Visual Studio
        Pro/Enterprise subscription or ISV/MAICPP partner status.)
- [x] **Step 2 — Expose the scope.** Set Application ID URI to `api://<API_CLIENT_ID>`
      (kept the guid version deliberately). Added scope `Tasks.Read`, consent
      "Admins and users", state Enabled. Also set `accessTokenAcceptedVersion`
      to `2` in the manifest so v2 tokens are issued (v1 tokens get rejected by
      modern validation libs with a confusing issuer mismatch).
- [x] **Step 3 — Register poc-spa + grant permission.** Single tenant. Redirect
      URI `http://localhost:5173` registered under **Single-page application (SPA)**
      platform (NOT Web — Web breaks CORS/PKCE with AADSTS9002326). Do NOT create a
      client secret for a SPA. Under API permissions → (used "APIs my organization
      uses" tab since poc-api didn't show under "My APIs" — that's just an ownership
      filter; either tab produces an identical grant) → poc-api → Delegated →
      Tasks.Read → then "Grant admin consent". Status shows green check.
- [~] **Step 4 — React app (IN PROGRESS, STUCK — see below).** Scaffolded, files
      written, but sign-in is not completing so the token has not been inspected yet.
- [ ] **Step 5 — .NET API that validates the token.** Code is drafted (below) but
      not yet built/run. Blocked on finishing step 4.
- [ ] **Step 6 — Wire the SPA to actually call GET /tasks and render the result**
      (small step: swap the token-display button for a fetch with Bearer header).

---

## CURRENT BLOCKER (this is where I am)

The SPA only shows a "Sign in" button; clicking it never flips the page to
"Signed in as…", so the "Get API token" button (which only renders after sign-in)
never appears, so I can't inspect the token.

**Next diagnostic step I was told to do:** open the browser **Console** tab (not
Network), click Sign in, and read the red error. Likely causes:
- `AADSTS700016` (app not found) → authConfig.js still has literal `<SPA_CLIENT_ID>`
  / `<TENANT_ID>` placeholders, or wrong guids. MOST LIKELY.
- `AADSTS50011` / redirect URI mismatch → portal URI doesn't exactly match
  `http://localhost:5173`, or it's under "Web" not "Single-page application".
- `uninitialized_public_client_application` → missing `await msalInstance.initialize()`.
- Popup blocked → allow popups for localhost.

I still need to paste the console error into the next session. Also sanity-check
that authConfig.js contains real guids, not the angle-bracket placeholders.

**How to inspect the token once sign-in works:** click "Get API token", copy the
string from the textarea, paste into https://jwt.ms (Microsoft's decoder, runs in
browser). Confirm on the ACCESS token (not the ID token — the ID token's aud is the
SPA's client id):
- `aud` = API_CLIENT_ID (if it's 00000003-0000-0000-c000-000000000000 that's Graph
  = wrong scope requested)
- `iss` = https://login.microsoftonline.com/<TENANT_ID>/v2.0
- `scp` contains Tasks.Read
- `ver` = 2.0  (if 1.0, fix accessTokenAcceptedVersion in poc-api manifest)

---

## Code written so far (React SPA — Vite + JS)

Scaffold: `npm create vite@latest poc-spa -- --template react` (chose ESLint +
JavaScript at the prompts), then
`npm install @azure/msal-browser @azure/msal-react`. Dev server on port 5173.

### src/authConfig.js
```js
export const msalConfig = {
  auth: {
    clientId: "<SPA_CLIENT_ID>",
    authority: "https://login.microsoftonline.com/<TENANT_ID>",
    redirectUri: "http://localhost:5173",
  },
  cache: {
    cacheLocation: "sessionStorage",
  },
};

export const loginRequest = {
  scopes: ["User.Read"],
};

export const apiRequest = {
  scopes: ["api://<API_CLIENT_ID>/Tasks.Read"],
};
```

### src/main.jsx
```jsx
import React from "react";
import ReactDOM from "react-dom/client";
import { PublicClientApplication, EventType } from "@azure/msal-browser";
import { MsalProvider } from "@azure/msal-react";
import { msalConfig } from "./authConfig";
import App from "./App";

const msalInstance = new PublicClientApplication(msalConfig);
await msalInstance.initialize();

const accounts = msalInstance.getAllAccounts();
if (accounts.length > 0) {
  msalInstance.setActiveAccount(accounts[0]);
}

msalInstance.addEventCallback((event) => {
  if (event.eventType === EventType.LOGIN_SUCCESS && event.payload.account) {
    msalInstance.setActiveAccount(event.payload.account);
  }
});

ReactDOM.createRoot(document.getElementById("root")).render(
  <MsalProvider instance={msalInstance}>
    <App />
  </MsalProvider>
);
```

### src/App.jsx
```jsx
import { useState } from "react";
import { useMsal, AuthenticatedTemplate, UnauthenticatedTemplate } from "@azure/msal-react";
import { InteractionRequiredAuthError } from "@azure/msal-browser";
import { loginRequest, apiRequest } from "./authConfig";

export default function App() {
  const { instance } = useMsal();
  const [token, setToken] = useState("");

  const getToken = async () => {
    try {
      const result = await instance.acquireTokenSilent(apiRequest);
      setToken(result.accessToken);
    } catch (error) {
      if (error instanceof InteractionRequiredAuthError) {
        const result = await instance.acquireTokenPopup(apiRequest);
        setToken(result.accessToken);
      } else {
        console.error(error);
      }
    }
  };

  return (
    <div style={{ padding: 24, fontFamily: "system-ui" }}>
      <UnauthenticatedTemplate>
        <button onClick={() => instance.loginPopup(loginRequest)}>Sign in</button>
      </UnauthenticatedTemplate>

      <AuthenticatedTemplate>
        <p>Signed in as {instance.getActiveAccount()?.username}</p>
        <button onClick={() => instance.logoutPopup()}>Sign out</button>
        <button onClick={getToken} style={{ marginLeft: 8 }}>Get API token</button>
        {token && (
          <textarea
            readOnly
            value={token}
            style={{ width: "100%", height: 160, marginTop: 16 }}
          />
        )}
      </AuthenticatedTemplate>
    </div>
  );
}
```

---

## Code drafted for Step 5 (.NET minimal API — NOT yet built/run)

Scaffold (in a folder NEXT TO poc-spa): `dotnet new webapi -minimal -n poc-api`
then `dotnet add package Microsoft.Identity.Web`. Requires .NET SDK 8.x or 9.x.

### appsettings.json (add AzureAd section)
```json
{
  "AzureAd": {
    "Instance": "https://login.microsoftonline.com/",
    "TenantId": "<TENANT_ID>",
    "ClientId": "<API_CLIENT_ID>",
    "Scopes": "Tasks.Read"
  },
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" }
  },
  "AllowedHosts": "*"
}
```
ClientId here MUST be the API's guid, not the SPA's — this is the aud check and the
#1 misconfiguration.

### Program.cs
```csharp
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"));

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/tasks", () => new[]
{
    new { id = 1, title = "Learn app registrations" },
    new { id = 2, title = "Validate a token" }
})
.RequireAuthorization()
.RequireScope("Tasks.Read");

app.Run();

static class ScopeExtensions
{
    public static RouteHandlerBuilder RequireScope(this RouteHandlerBuilder builder, string scope) =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var scopeClaim = ctx.HttpContext.User.FindFirst("http://schemas.microsoft.com/identity/claims/scope")
                          ?? ctx.HttpContext.User.FindFirst("scp");
            if (scopeClaim is null || !scopeClaim.Value.Split(' ').Contains(scope))
                return Results.Forbid();
            return await next(ctx);
        });
}
```

Why: `AddMicrosoftIdentityWebApi` does signature + iss + aud validation automatically
from config (fetches Entra's JWKS public keys, cached). `.RequireAuthorization()`
enforces 401 for anonymous. `RequireScope` filter does the scp check (403 if missing).
It's a custom filter because the clean `[RequiredScope]` attribute is for
controller-based APIs, not minimal APIs. CORS + AllowAnyHeader is required or the
browser blocks the Authorization header before auth even runs; UseCors must precede
the auth middleware.

Semantics: no token = 401 (who are you?), valid token wrong scope = 403 (not allowed).

### Test 3 ways (after `dotnet run`, note the https port)
1. No token: open https://localhost:<port>/tasks → expect 401.
2. Valid token: `curl -k -H "Authorization: Bearer <token>" https://localhost:<port>/tasks`
   → expect the JSON task list. (-k skips dev-cert warning; tokens expire ~1hr,
   re-grab from SPA if needed.)
3. Wrong scope → 403.

If step 2 gives 401 with a valid-looking token, read the WWW-Authenticate header.
Usual causes: aud mismatch (ClientId is the SPA guid not API guid) / issuer mismatch
(token is v1, fix accessTokenAcceptedVersion) / TenantId typo.

---

## Step 6 (not started)
In App.jsx, replace the token-display button with a call to GET /tasks that sends
the token as `Authorization: Bearer <accessToken>` and renders the returned list.
CORS is already handled on the API side in the Program.cs above.

---

## Key gotchas learned (so they aren't re-hit)
- Personal Microsoft account ≠ a tenant. Need a directory to create app registrations.
- API registration has NO redirect URI. Only the SPA does.
- SPA redirect URI must be under the "Single-page application" platform, not "Web".
- Never put a client secret in a SPA (browser code is public → PKCE instead).
- The scope string embeds the API's client id, not the SPA's.
- Set accessTokenAcceptedVersion = 2 in the API manifest (v2 tokens).
- The access token (aud = API) goes to the API; the ID token (aud = SPA) does not.
- The API validates the token, never the caller — trusts iss + aud + scp + signature.
- Entra is not contacted per API request; the API validates offline via cached JWKS.