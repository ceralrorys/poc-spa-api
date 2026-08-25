using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    // Validate incoming tokens (as before) AND become a confidential client that
    // can exchange the caller's token for downstream tokens via the OBO flow.
    // This needs a client secret/certificate (see AzureAd:ClientCredentials in config).
    .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("AzureAd"))
        .EnableTokenAcquisitionToCallDownstreamApi()
        .AddInMemoryTokenCaches();

builder.Services.AddAuthorization();

// Used to call the Azure DevOps REST API once we have an OBO token.
builder.Services.AddHttpClient();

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
// no longer act as the user (OBO): instead we ask Azure for an app-only token
// belonging to THIS service's own identity, and call ADO as that identity.
app.MapGet("/ado/projects", async (
    IHttpClientFactory httpClientFactory,
    IConfiguration config) =>
{
    var organization = config["AzureDevOps:Organization"];
    if (string.IsNullOrWhiteSpace(organization))
        return Results.Problem("AzureDevOps:Organization is not configured.");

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