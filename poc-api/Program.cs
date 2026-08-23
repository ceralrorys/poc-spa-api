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

app.MapGet("/breakfast-list", () => new[]
{
    new { id = 1, title = "Scrambled eggs" },
    new { id = 2, title = "Avocado toast" }
})
.RequireAuthorization()
.RequireScope("Breakfast.Read");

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