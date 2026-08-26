# Connecting poc-api to Azure DevOps (On-Behalf-Of flow)

> **⚠️ Retired.** poc-api no longer uses this OBO flow. It now reaches Azure DevOps
> via managed identity — see
> [azure-devops-managed-identity-setup.md](azure-devops-managed-identity-setup.md).
> This document is kept for reference only.

This adds a `/ado/projects` endpoint to **poc-api** that lists the projects in your
Azure DevOps organization **as the signed-in user**, using the OAuth 2.0
On-Behalf-Of (OBO) flow.

## How the flow works

```
poc-spa  --(1) token for poc-api (scope AzureDevOps.Read)-->  poc-api
                                                                 |
poc-api  --(2) OBO exchange: user's token + client secret --> Entra ID
poc-api  <----- (3) token for Azure DevOps (as the user) ------ Entra ID
                                                                 |
poc-api  --(4) Bearer token --> https://dev.azure.com/{org}/_apis/projects
```

- The SPA never talks to Azure DevOps. It only gets a token for **our API**.
- The API "trades" that token for an Azure DevOps token (step 2/3). This is the
  only new capability: the API is now a **confidential client**, which requires a
  **client secret**.
- `499b84ac-1321-427f-aa17-267ca6975798` is the fixed, well-known app ID of
  Azure DevOps. Requesting `<that-id>/.default` means "give me a token for ADO
  using whatever delegated permissions this app has already been granted."

## Code that was added (already done)

- `poc-api/Program.cs`
  - `.EnableTokenAcquisitionToCallDownstreamApi().AddInMemoryTokenCaches()` — turns
    on OBO + a token cache.
  - `builder.Services.AddHttpClient();` — to call the ADO REST API.
  - `GET /ado/projects` — does the OBO exchange and calls ADO. Requires scope
    `AzureDevOps.Read`.
- `poc-api/appsettings.json` — added `AzureDevOps:Organization`.
- `poc-spa/src/authConfig.js` — added `adoRequest` (scope `AzureDevOps.Read`).
- `poc-spa/src/App.jsx` — added a **Load ADO projects** button.

## What you still need to do

### 1. Set your Azure DevOps organization name

In `poc-api/appsettings.json`, replace `REPLACE_WITH_YOUR_ADO_ORG_NAME` with your
org (the `{org}` in `https://dev.azure.com/{org}`).

### 2. Create a client secret for the API app registration

The API app registration is `221f1109-dea1-43f4-b15f-338a9248d7be`.

Entra portal → App registrations → **poc-api** → **Certificates & secrets** →
**New client secret** → copy the **Value** (shown only once).

Store it in user-secrets (kept OUTSIDE the repo, never committed). From `poc-api/`:

```bash
dotnet user-secrets init
dotnet user-secrets set "AzureAd:ClientCredentials:0:SourceType" "ClientSecret"
dotnet user-secrets set "AzureAd:ClientCredentials:0:ClientSecret" "PASTE_THE_SECRET_VALUE"
```

### 3. Expose the new API scope: AzureDevOps.Read

Entra portal → App registrations → **poc-api** → **Expose an API** → **Add a scope**:
- Scope name: `AzureDevOps.Read`
- Who can consent: Admins and users
- Save.

### 4. Give the API delegated permission to Azure DevOps

Entra portal → App registrations → **poc-api** → **API permissions** →
**Add a permission** → **APIs my organization uses** → search **Azure DevOps** →
**Delegated permissions** → check **user_impersonation** → Add.

Then click **Grant admin consent** for your tenant.

> If "Azure DevOps" doesn't appear in the picker, use **Add a permission →
> the ID** `499b84ac-1321-427f-aa17-267ca6975798`.

### 5. Let the SPA request the new scope (pre-authorize, optional but smooth)

The SPA (`ad977a34-7d7d-44c2-8960-1eff6658d4c2`) already calls the API. To avoid an
extra consent prompt: **poc-api → Expose an API → Add a client application** →
enter the SPA client ID → check the `AzureDevOps.Read` scope.

### 6. Connect the ADO org to this Entra tenant

Azure DevOps → Organization settings → **Microsoft Entra** → the org must be
connected to tenant `4b8844ad-0e93-499e-b407-906a087b9b71`. OBO tokens are only
accepted for orgs backed by the same tenant.

Also: Organization settings → **Policies** → ensure **"Third-party application
access via OAuth"** is enabled (this governs Entra-token access to ADO).

## Run and test

```bash
# terminal 1
cd poc-api && dotnet run
# terminal 2
cd poc-spa && npm run dev
```

Open http://localhost:5173 → Sign in → **Load ADO projects**. You should see your
project names. The API passes the raw ADO JSON through, so any error (403, etc.)
shows the real ADO message — useful while wiring up permissions.

## Common first-run errors

| Symptom | Likely cause |
|---|---|
| `Could not get an Azure DevOps token (OBO)` | Client secret missing/expired (step 2), or ADO permission not consented (step 4). |
| ADO returns **401/203 (sign-in page HTML)** | Org not connected to this tenant (step 6), or OAuth access disabled. |
| ADO returns **403** | Token is fine, but the user lacks access to that org/project. |
| SPA consent prompt loops | Scope `AzureDevOps.Read` not exposed (step 3) or SPA not pre-authorized (step 5). |
