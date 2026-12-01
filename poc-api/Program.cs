using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Identity.Web;

// Loads .env (git-ignored) into process environment variables, using the same
// "__" nesting that Azure App Settings use, so appsettings.json's blanks get
// overridden the same way locally as they will be in Azure. No-ops if .env
// doesn't exist (e.g. in Azure, where App Settings are already env vars).
DotNetEnv.Env.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    // Validate incoming tokens from the SPA. That's all this API needs from
    // Microsoft.Identity.Web now — outbound calls to Azure DevOps use the
    // service's managed identity (see the /ado/projects endpoint), so no
    // confidential-client / OBO / client-secret plumbing is required.
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"));

builder.Services.AddAuthorization();

// Used to call the Azure DevOps REST API once we have a managed-identity token.
builder.Services.AddHttpClient();

// --- Optional feature: Application Insights ---------------------------------
// "Setting present = feature on," same as Phase 2 — but unlike Azure DevOps,
// there's no managed identity here at all. The connection string itself is the
// whole credential, so there's no token request and no role for infra to
// grant poc-api-spa. Missing is a valid config, not a Phase 3 fail-fast error
// — logs just stay on the console, same as before this phase existed.
var appInsightsConnectionString = builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
if (!string.IsNullOrWhiteSpace(appInsightsConnectionString))
{
    builder.Services.AddApplicationInsightsTelemetry(options =>
    {
        options.ConnectionString = appInsightsConnectionString;
    });
}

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

// --- Fail fast + safe logging ------------------------------------------------
// Checked once, right after configuration is fully merged and before the app
// starts listening. Settings the app truly can't run without must be present;
// if one isn't, we throw naming the exact key, and the app refuses to start —
// instead of starting fine and failing later, confusingly, on whichever
// request happens to need it first. This does NOT apply to optional settings
// (e.g. a future BlobStore:ContainerUrl toggle) — missing is valid for those.
string RequireSetting(string key)
{
    var value = app.Configuration[key];
    if (string.IsNullOrWhiteSpace(value))
        throw new InvalidOperationException($"Missing required setting: {key}");
    return value;
}

var tenantId = RequireSetting("AzureAd:TenantId");
var clientId = RequireSetting("AzureAd:ClientId");
var adoOrganization = RequireSetting("AzureDevOps:Organization");

// Safe to log: identifiers, not secrets (see Phase 0). Never log a secret here.
app.Logger.LogInformation("Configured AzureAd tenant: {TenantId}", tenantId);
app.Logger.LogInformation("Configured AzureAd client: {ClientId}", clientId);
app.Logger.LogInformation("Configured Azure DevOps organization: {Organization}", adoOrganization);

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

app.MapGet("/breakfast-list", () => new[]
{
    new { id = 1, title = "Scrambled eggs" },
    new { id = 2, title = "Avocado toast" }
})
.RequireAuthorization()
.RequireScope("Breakfast.Read");

// --- Azure DevOps via managed identity --------------------------------------
// The caller must still present a token for THIS API carrying the
// AzureDevOps.Read scope (our own authorization gate). To reach Azure DevOps we
// ask Azure for an app-only token belonging to THIS service's own identity
// (its managed identity), and call ADO as that identity.
app.MapGet("/ado/projects", async (IHttpClientFactory httpClientFactory) =>
{
    // No presence check needed here — startup's fail-fast check (above)
    // already guarantees AzureDevOps:Organization is set before any request
    // can arrive.
    var organization = adoOrganization;

    // 499b84ac-1321-427f-aa17-267ca6975798 is the fixed app ID of Azure DevOps.
    // ".default" asks for an app-only token for that resource.
    var adoScopes = new[] { "499b84ac-1321-427f-aa17-267ca6975798/.default" };

    string adoToken;
    try
    {
        // DefaultAzureCredential uses the managed identity when running in Azure,
        // and your `az login` / Visual Studio sign-in when running locally — no
        // client secret in either case.
        var credential = new DefaultAzureCredential();
        var token = await credential.GetTokenAsync(new TokenRequestContext(adoScopes));
        adoToken = token.Token;
    }
    catch (Exception ex)
    {
        // Most failures land here: no managed identity available (e.g. not signed
        // in locally), or the identity hasn't been added to the ADO organization.
        return Results.Problem($"Could not get an Azure DevOps token (managed identity): {ex.Message}");
    }

    var http = httpClientFactory.CreateClient();
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adoToken);

    var url = $"https://dev.azure.com/{organization}/_apis/projects?api-version=7.1";
    var response = await http.GetAsync(url);
    var body = await response.Content.ReadAsStringAsync();

    // Pass the ADO response straight through so you can see exactly what it returns.
    return Results.Content(body, "application/json", statusCode: (int)response.StatusCode);
})
.RequireAuthorization()
.RequireScope("AzureDevOps.Read");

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