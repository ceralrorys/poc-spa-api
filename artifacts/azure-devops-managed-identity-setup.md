# Connecting poc-api to Azure DevOps (managed identity)

This is the current approach. It replaces the earlier On-Behalf-Of (OBO) flow —
see [azure-devops-obo-setup.md](azure-devops-obo-setup.md) for the retired version.

The `/ado/projects` endpoint on **poc-api** lists the projects in your Azure DevOps
organization. Instead of acting *as the signed-in user* (OBO), the API now reaches
Azure DevOps **as its own identity**, using a token from `DefaultAzureCredential`.
No client secret is involved.

![OBO vs managed identity](obo-vs-managed-identity.svg)

## How the flow works

```
poc-spa  --(1) token for poc-api (scope AzureDevOps.Read)-->  poc-api
                                                                 |
poc-api  --(2) ask Azure for an app-only token --------------> Entra ID
poc-api  <----- (3) token for Azure DevOps (as the app) ------ Entra ID
                                                                 |
poc-api  --(4) Bearer token --> https://dev.azure.com/{org}/_apis/projects
```

- The SPA never talks to Azure DevOps. It only gets a token for **our API**.
- Step 2/3 is no longer an OBO exchange. `DefaultAzureCredential` obtains an
  **app-only** token for this service's own identity — the managed identity in
  Azure, or your `az login` / Visual Studio sign-in when running locally.
- `499b84ac-1321-427f-aa17-267ca6975798` is the fixed, well-known app ID of
  Azure DevOps. Requesting `<that-id>/.default` means "give me a token for ADO."

## What OBO used vs. what managed identity uses

| | OBO (retired) | Managed identity (current) |
|---|---|---|
| Who ADO sees | the signed-in user | the API's own identity |
| Per-user results | yes | no — one service identity for everyone |
| Client secret | required | **none** |
| Entra: ADO delegated permission (`user_impersonation`) | required + admin consent | not used |
| Works locally | any machine | via `az login` / Visual Studio |

## Code (already done)

- `poc-api/poc-api.csproj` — added the `Azure.Identity` package.
- `poc-api/Program.cs`
  - Startup validates incoming SPA tokens only:
    `.AddMicrosoftIdentityWebApi(...)` — the `.EnableTokenAcquisitionToCallDownstreamApi()`
    / token-cache / confidential-client plumbing was removed.
  - `GET /ado/projects` gets its ADO token from
    `new DefaultAzureCredential().GetTokenAsync(...)` instead of the OBO exchange.
    It still requires the incoming scope `AzureDevOps.Read`.
- Client secret removed from user-secrets.

The API scope `AzureDevOps.Read` (and the SPA's `adoRequest`) are kept purely as
our own authorization gate — they decide *who may trigger* the ADO call. They are
independent of how the API authenticates outbound to ADO.

## Setup

### Local development

`DefaultAzureCredential` has no managed identity to use on your machine, so it
falls back to your Azure CLI sign-in.

```bash
az login --tenant 4b8844ad-0e93-499e-b407-906a087b9b71
```

- The `--tenant` is the Entra directory that backs the ADO org; ADO only accepts
  tokens issued by it.
- Because the API calls ADO *as whoever is signed in*, **your** account must be a
  member of the `Organization-001-A` org with project read access.

### When deployed to Azure (code is identical)

1. Enable a **system-assigned managed identity** on the host (App Service,
   Container Apps, Functions, VM, etc.).
2. Add that identity to Azure DevOps: **Organization settings → Users** → add the
   managed identity (its enterprise app / service principal) → give it a license
   and project access.

That's the payoff: in Azure the app authenticates with **no secret**, and ADO sees
the app's identity rather than a person's.

### Org / tenant requirement (unchanged from OBO)

Azure DevOps → Organization settings → **Microsoft Entra** → the org must be
connected to tenant `4b8844ad-0e93-499e-b407-906a087b9b71`.

## Run and test

```bash
# terminal 1
cd poc-api && dotnet run
# terminal 2
cd poc-spa && npm run dev
```

Open http://localhost:5173 → Sign in → **Load ADO projects**. You should see your
project names. The API passes the raw ADO JSON through, so any error shows the real
ADO message.

## Common errors

| Symptom | Likely cause |
|---|---|
| `Could not get an Azure DevOps token (managed identity)` | Not signed in locally (`az login`), or (in Azure) no managed identity enabled on the host. |
| ADO returns **401/203 (sign-in page HTML)** | Org not connected to this tenant, or the token's identity isn't a member of the org. |
| ADO returns **403** | Token is fine, but the identity lacks access to that org/project. |

## Cleanup after migrating from OBO

- Delete the now-unused **client secret** on the `poc-api` app registration
  (Entra → App registrations → poc-api → Certificates & secrets).
- The Azure DevOps **delegated permission** (`user_impersonation`) on the API app
  registration is no longer used and can be removed.
