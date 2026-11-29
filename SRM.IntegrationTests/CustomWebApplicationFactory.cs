using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SRM.Api.Data;
using Testcontainers.PostgreSql;

namespace SRM.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _dbContainer = new PostgreSqlBuilder("postgres:15-alpine")
        .WithDatabase("srm")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public CustomWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("MP_ACCESS_TOKEN", "TEST-MP-TOKEN");
        Environment.SetEnvironmentVariable("MP_KEY", "TEST-MP-KEY");
        Environment.SetEnvironmentVariable("ADMIN_MAIL", "admin@example.com");
        Environment.SetEnvironmentVariable("SITE_URL", "https://localhost");
        Environment.SetEnvironmentVariable("GMAIL_PASSWORD", "TEST-GMAIL-PASSWORD");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DatabaseConnectionString"] = _dbContainer.GetConnectionString(),
                ["Jwt:Key"] = "SuperSecretKeyForIntegrationTests1234567890",
                ["ApiSettings:Issuer"] = "SRM-Test-Issuer",
                ["ApiSettings:Audience"] = "SRM-Test-Audience"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            services.AddDbContext<AppDbContext>(options =>
            {
                options.UseNpgsql(_dbContainer.GetConnectionString());
            });
        });
    }

    public async Task InitializeAsync()
    {
        await _dbContainer.StartAsync();

        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await _dbContainer.DisposeAsync();
        await base.DisposeAsync();
    }
}
