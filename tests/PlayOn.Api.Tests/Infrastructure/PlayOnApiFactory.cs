using System.Security.Claims;
using DataLayer.EfCode;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;

namespace PlayOn.Api.Tests.Infrastructure;

public sealed class PlayOnApiFactory : WebApplicationFactory<Program>
{
    private static readonly InMemoryDatabaseRoot DatabaseRoot = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OIDC:Authority"] = "https://identity.example.test/realms/playon",
                ["OIDC:Audience"] = "playon-api-tests",
                ["YouTube:ApiKey"] = "test-api-key",
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=test;Password=test"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<EfCoreContext>>();
            services.RemoveAll<DbContextOptions<EfCoreContext>>();
            services.RemoveAll<EfCoreContext>();

            services.AddDbContext<EfCoreContext>(options =>
                options.UseInMemoryDatabase("PlayOnApiIntegrationTests", DatabaseRoot));

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultForbidScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultScheme = TestAuthenticationHandler.SchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                TestAuthenticationHandler.SchemeName,
                _ => { });
        });
    }
}

public sealed class TestAuthenticationHandler(
    Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    System.Text.Encodings.Web.UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "PlayOnTest";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Auth", out var authenticated) ||
            authenticated != "true")
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var role = Request.Headers.TryGetValue("X-Test-Role", out var suppliedRole)
            ? suppliedRole.ToString()
            : "user";

        var claims = new[]
        {
            new Claim("sub", "integration-test-user"),
            new Claim("realm_access_roles", role),
            new Claim("preferred_username", "integration-test-user")
        };

        var identity = new ClaimsIdentity(
            claims,
            Scheme.Name,
            "preferred_username",
            "realm_access_roles");

        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
