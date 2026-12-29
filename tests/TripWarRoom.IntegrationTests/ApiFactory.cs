using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace TripWarRoom.IntegrationTests;

/// <summary>
/// Boots the real API against a throwaway SQLite file, so every integration test exercises the actual
/// pipeline: middleware, JWT, RBAC policies, EF Core, the seeded venue dataset and the socket gateway.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"twr-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Sqlite",
            ["ConnectionStrings:Sqlite"] = $"Data Source={_databasePath}",
            ["Jwt:SigningKey"] = "integration-test-signing-key-0123456789abcdef",
            ["Jwt:Issuer"] = "trip-war-room",
            ["Jwt:Audience"] = "trip-war-room-client"
        }));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (File.Exists(_databasePath)) File.Delete(_databasePath);
    }
}
